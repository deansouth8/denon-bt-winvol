using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

namespace DenonBTWinVol
{
    public enum AudioGuardStatus
    {
        Healthy,
        SoftHealed,
        EdidRepairRequired,
        DeviceUnavailable
    }

    public class AudioGuardResult
    {
        public AudioGuardStatus Status { get; set; }
        public string Summary { get; set; } = "";
        public List<string> PortsMissingEdid { get; set; } = new List<string>();
    }

    /// <summary>
    /// Self-Validating Denon 5.1 Audio &amp; EDID Guardian.
    /// Detects whenever a GPU port swap, Windows reboot, or NVIDIA driver reinstall strips 5.1 LPCM support
    /// or drifts the Windows format away from 6-channel 24-bit 48 kHz (0x60F Studio Quality).
    /// </summary>
    public static class AudioGuardian
    {
        private const string DenonMonitorEnumSubKey = @"SYSTEM\CurrentControlSet\Enum\DISPLAY\DON005B";
        private const string EmbeddedEdidResourceName = "DenonBTWinVol.Assets.Denon_AVR-S540BT_FullAudio.bin";

        public static byte[] LoadEmbeddedDenonEdid()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(EmbeddedEdidResourceName))
            {
                if (s == null) return null;
                byte[] buf = new byte[s.Length];
                int read = 0;
                while (read < buf.Length)
                {
                    int n = s.Read(buf, read, buf.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                return buf.Length >= 256 ? buf : null;
            }
        }

        private static int GetMaxLpcmChannelsFromEdid(byte[] edid)
        {
            if (edid == null || edid.Length < 256 || edid[128] != 0x02) return 0;
            int dtdOffset = edid[130];
            int end = Math.Min(edid.Length, 128 + dtdOffset);
            int i = 132;
            int maxLpcm = 0;
            while (i < end)
            {
                int tag = (edid[i] >> 5) & 0x07;
                int len = edid[i] & 0x1F;
                if (i + 1 + len > end) break;
                if (tag == 1) // CEA-861 Audio Data Block
                {
                    for (int j = 0; j + 2 < len; j += 3)
                    {
                        byte b0 = edid[i + 1 + j];
                        int fmtCode = (b0 >> 3) & 0x0F;
                        int ch = (b0 & 0x07) + 1;
                        if (fmtCode == 1 && ch > maxLpcm) maxLpcm = ch;
                    }
                }
                i += 1 + len;
            }
            return maxLpcm;
        }

        private static bool BytesEqual(byte[] a, byte[] b, int offsetB, int length)
        {
            if (a == null || b == null || a.Length != length || b.Length < offsetB + length) return false;
            for (int i = 0; i < length; i++)
            {
                if (a[i] != b[offsetB + i]) return false;
            }
            return true;
        }

        /// <summary>
        /// Checks all HKLM\...\Enum\DISPLAY\DON005B\* ports and linked Monitor Class keys (read-only, no admin required).
        /// Returns any port instances whose EDID_OVERRIDE is missing OR tampered (does not match our embedded master 128-byte blocks)
        /// when the raw EDID does not natively advertise >= 6ch LPCM.
        /// </summary>
        public static List<string> FindDenonPortsNeedingEdidOverride()
        {
            var missing = new List<string>();
            byte[] master = LoadEmbeddedDenonEdid();
            try
            {
                using (RegistryKey enumRoot = Registry.LocalMachine.OpenSubKey(DenonMonitorEnumSubKey, false))
                {
                    if (enumRoot == null) return missing;

                    foreach (string instName in enumRoot.GetSubKeyNames())
                    {
                        using (RegistryKey instKey = enumRoot.OpenSubKey(instName, false))
                        {
                            if (instKey == null) continue;
                            using (RegistryKey devParams = instKey.OpenSubKey("Device Parameters", false))
                            {
                                if (devParams == null) continue;

                                bool enumValid = false;
                                using (RegistryKey ov = devParams.OpenSubKey("EDID_OVERRIDE", false))
                                {
                                    if (ov != null)
                                    {
                                        byte[] b0 = ov.GetValue("0") as byte[];
                                        byte[] b1 = ov.GetValue("1") as byte[];
                                        if (master != null)
                                        {
                                            enumValid = BytesEqual(b0, master, 0, 128) && BytesEqual(b1, master, 128, 128);
                                        }
                                        else
                                        {
                                            enumValid = b0 != null && b0.Length == 128 && b1 != null && b1.Length == 128;
                                        }
                                    }
                                }

                                bool classValid = true;
                                string drv = instKey.GetValue("Driver") as string;
                                if (!string.IsNullOrWhiteSpace(drv))
                                {
                                    using (RegistryKey clsOv = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + drv + @"\EDID_OVERRIDE", false))
                                    {
                                        if (clsOv == null)
                                        {
                                            classValid = false;
                                        }
                                        else if (master != null)
                                        {
                                            byte[] c0 = clsOv.GetValue("0") as byte[];
                                            byte[] c1 = clsOv.GetValue("1") as byte[];
                                            classValid = BytesEqual(c0, master, 0, 128) && BytesEqual(c1, master, 128, 128);
                                        }
                                    }
                                }

                                if (enumValid && classValid) continue;

                                // Check if raw EDID already natively supports >= 6ch LPCM
                                byte[] rawEdid = devParams.GetValue("EDID") as byte[];
                                if (GetMaxLpcmChannelsFromEdid(rawEdid) >= 6) continue;

                                missing.Add(instName);
                            }
                        }
                    }
                }
            }
            catch { }
            return missing;
        }

        /// <summary>
        /// Ultra-fast check-then-repair entrypoint for the silent SYSTEM Scheduled Task (`--check-and-repair-edid --silent`).
        /// Exits immediately in milliseconds with zero screen flicker if all Denon GPU ports already match byte-for-byte.
        /// Repairs automatically if any port is newly added, missing, or tampered.
        /// </summary>
        public static int RunElevatedCheckAndRepairIfNeeded(bool silent, out string reportText)
        {
            var needsRepair = FindDenonPortsNeedingEdidOverride();
            if (needsRepair.Count == 0)
            {
                reportText = "All Denon (DON005B) GPU ports verified intact — no EDID repair needed.";
                return 0;
            }
            return RunElevatedEdidRepair(silent, out reportText);
        }

        /// <summary>
        /// Validates the Denon audio endpoint and EDID override health.
        /// Soft format drift is auto-healed silently without UAC.
        /// Hard EDID loss (new GPU port or NVIDIA driver reinstall) is flagged for 1-click elevated repair.
        /// </summary>
        public static AudioGuardResult ValidateAndAutoHeal(string audioMatch = "DENON")
        {
            var result = new AudioGuardResult();
            var missingPorts = FindDenonPortsNeedingEdidOverride();
            result.PortsMissingEdid = missingPorts;

            var health = NativeAudioSwitcher.InspectDeviceHealth(audioMatch);
            if (!health.DeviceFound)
            {
                result.Status = missingPorts.Count > 0 ? AudioGuardStatus.EdidRepairRequired : AudioGuardStatus.DeviceUnavailable;
                result.Summary = missingPorts.Count > 0
                    ? "Denon EDID override missing on GPU port(s): " + string.Join(", ", missingPorts)
                    : "Denon HDMI audio endpoint not currently active";
                return result;
            }

            // If 5.1 Exclusive isn't supported at all OR a DON005B port is missing EDID override -> hard EDID repair needed
            if (!health.Supports51Exclusive)
            {
                result.Status = AudioGuardStatus.EdidRepairRequired;
                result.Summary = string.Format("Windows driver only allows {0}ch on {1} — 5.1 EDID Repair needed", health.Channels, health.DeviceName);
                return result;
            }

            if (health.IsGolden51)
            {
                if (missingPorts.Count > 0)
                {
                    result.Status = AudioGuardStatus.EdidRepairRequired;
                    result.Summary = "Active port is 5.1, but unused Denon GPU port(s) lack EDID override: " + string.Join(", ", missingPorts);
                    return result;
                }
                result.Status = AudioGuardStatus.Healthy;
                result.Summary = "Verified 5.1 (0x60F) 24-bit 48 kHz Studio Quality + EDID OK";
                return result;
            }

            // Soft drift detected (EDID supports 5.1, Windows just drifted to 2.0/16-bit/wrong mask/wrong FormFactor) -> heal silently!
            if (NativeAudioSwitcher.EnsureGolden51Format(audioMatch, out int hr, out string msg))
            {
                result.Status = missingPorts.Count > 0 ? AudioGuardStatus.EdidRepairRequired : AudioGuardStatus.SoftHealed;
                result.Summary = msg;
                return result;
            }

            result.Status = AudioGuardStatus.EdidRepairRequired;
            result.Summary = string.Format("5.1 heal returned 0x{0:X} — EDID Repair recommended", hr);
            return result;
        }

        /// <summary>
        /// Launches this executable elevated with --repair-edid so the repair runs natively in C# with zero external scripts.
        /// </summary>
        public static bool LaunchElevatedEdidRepair()
        {
            try
            {
                string exe = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exe)) return false;

                var psi = new ProcessStartInfo(exe, "--repair-edid")
                {
                    UseShellExecute = true,
                    Verb = "runas"
                };
                using (Process p = Process.Start(psi))
                {
                    p?.WaitForExit(30000);
                    return p != null && p.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Elevated worker invoked via `DenonBTWinVol.exe --repair-edid [--silent]`.
        /// Patches ALL DISPLAY\DON005B\* instances and linked Monitor Class keys with clean 128-byte Block 0 + Block 1,
        /// restarts DON005B monitor + NVIDIA HD Audio devices via inbox pnputil.exe, and locks golden 5.1 24-bit 48 kHz.
        /// </summary>
        public static int RunElevatedEdidRepair(bool silent, out string reportText)
        {
            var log = new List<string>();
            try
            {
                byte[] bin = LoadEmbeddedDenonEdid();
                if (bin == null || bin.Length < 256)
                {
                    reportText = "Embedded Denon EDID resource is missing or invalid.";
                    return 1;
                }

                byte[] block0 = new byte[128];
                byte[] block1 = new byte[128];
                Buffer.BlockCopy(bin, 0, block0, 0, 128);
                Buffer.BlockCopy(bin, 128, block1, 0, 128);

                var patchedInstances = new List<string>();
                using (RegistryKey enumRoot = Registry.LocalMachine.OpenSubKey(DenonMonitorEnumSubKey, true))
                {
                    if (enumRoot == null)
                    {
                        reportText = "No Denon (DON005B) HDMI display entries found in Windows yet. Connect the Denon HDMI cable and retry.";
                        return silent ? 0 : 2;
                    }

                    foreach (string instName in enumRoot.GetSubKeyNames())
                    {
                        using (RegistryKey instKey = enumRoot.OpenSubKey(instName, true))
                        {
                            if (instKey == null) continue;

                            using (RegistryKey ov = instKey.CreateSubKey(@"Device Parameters\EDID_OVERRIDE"))
                            {
                                ov.SetValue("0", block0, RegistryValueKind.Binary);
                                ov.SetValue("1", block1, RegistryValueKind.Binary);
                                ov.SetValue("AutoFlag", 1, RegistryValueKind.DWord);
                            }

                            patchedInstances.Add(@"DISPLAY\DON005B\" + instName);
                            log.Add("Patched Enum EDID_OVERRIDE: " + instName);

                            string drv = instKey.GetValue("Driver") as string;
                            if (!string.IsNullOrWhiteSpace(drv))
                            {
                                using (RegistryKey clsOv = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + drv + @"\EDID_OVERRIDE"))
                                {
                                    clsOv.SetValue("0", block0, RegistryValueKind.Binary);
                                    clsOv.SetValue("1", block1, RegistryValueKind.Binary);
                                    clsOv.SetValue("AutoFlag", 1, RegistryValueKind.DWord);
                                    log.Add("Patched Class EDID_OVERRIDE: " + drv);
                                }
                            }
                        }
                    }
                }

                // Restart patched DON005B monitor nodes natively via Windows inbox pnputil.exe
                foreach (string instId in patchedInstances)
                {
                    RunHidden("pnputil.exe", "/restart-device \"" + instId + "\"", 8000);
                }

                Thread.Sleep(1500);

                // Restart active NVIDIA High Definition Audio devices so the audio driver immediately reloads the new 5.1 EDID
                foreach (string nvAudioId in FindNvidiaHdAudioInstanceIds())
                {
                    RunHidden("pnputil.exe", "/restart-device \"" + nvAudioId + "\"", 8000);
                    log.Add("Reloaded NVIDIA HD Audio: " + nvAudioId);
                }

                Thread.Sleep(2200);

                // Lock golden 5.1 24-bit 48 kHz (0x60F) + FormFactor = 9
                if (NativeAudioSwitcher.EnsureGolden51Format("DENON", out int hr, out string msg))
                {
                    log.Add(msg);
                }
                else
                {
                    log.Add(string.Format("Post-reload 5.1 apply note: {0} (hr=0x{1:X})", msg, hr));
                }

                reportText = string.Join(Environment.NewLine, log);
                return 0;
            }
            catch (Exception ex)
            {
                reportText = "EDID repair failed: " + ex.Message;
                return 1;
            }
        }

        private static List<string> FindNvidiaHdAudioInstanceIds()
        {
            var ids = new List<string>();
            try
            {
                using (RegistryKey hda = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\HDAUDIO", false))
                {
                    if (hda == null) return ids;
                    foreach (string hwId in hda.GetSubKeyNames())
                    {
                        if (hwId.IndexOf("VEN_10DE", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        using (RegistryKey hwKey = hda.OpenSubKey(hwId, false))
                        {
                            if (hwKey == null) continue;
                            foreach (string inst in hwKey.GetSubKeyNames())
                            {
                                ids.Add(@"HDAUDIO\" + hwId + @"\" + inst);
                            }
                        }
                    }
                }
            }
            catch { }
            return ids;
        }

        private static void RunHidden(string fileName, string args, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo(fileName, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process p = Process.Start(psi))
                {
                    p?.WaitForExit(timeoutMs);
                }
            }
            catch { }
        }
    }
}
