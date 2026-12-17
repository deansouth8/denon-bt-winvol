using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace DenonBTWinVol
{
    public class AudioHealthReport
    {
        public bool DeviceFound { get; set; }
        public string DeviceName { get; set; } = "";
        public string DeviceId { get; set; } = "";
        public bool IsDefaultEndpoint { get; set; }
        public int Channels { get; set; }
        public int ValidBits { get; set; }
        public uint SampleRate { get; set; }
        public uint ChannelMask { get; set; }
        public uint FormFactor { get; set; }
        public uint PhysicalSpeakers { get; set; }
        public uint FullRangeSpeakers { get; set; }
        public bool IsPcmSubFormat { get; set; }
        public bool Supports51Exclusive { get; set; }
        public bool SharedInitOk { get; set; }

        public bool IsGolden51 =>
            DeviceFound &&
            Channels == 6 &&
            ValidBits == 24 &&
            SampleRate == 48000 &&
            ChannelMask == NativeAudioSwitcher.SPEAKER_5POINT1_SURROUND &&
            IsPcmSubFormat &&
            FormFactor == NativeAudioSwitcher.FORMFACTOR_HDMI &&
            PhysicalSpeakers == NativeAudioSwitcher.SPEAKER_5POINT1_SURROUND &&
            FullRangeSpeakers == NativeAudioSwitcher.SPEAKER_5POINT1_SURROUND &&
            SharedInitOk;
    }

    /// <summary>
    /// 100% Native C# Windows Core Audio endpoint switcher &amp; 5.1 24-bit 48 kHz LPCM health engine.
    /// Zero external PowerShell or script dependencies.
    /// </summary>
    public static class NativeAudioSwitcher
    {
        // Standard Windows 11 HDMI 5.1 Surround (FL, FR, FC, LFE, SL, SR) -> clean "6 channel, 24 bit, 48000 Hz (Studio Quality)"
        public const uint SPEAKER_5POINT1_SURROUND = 0x60F;
        // DigitalAudioDisplayDevice (HDMI) — keeps the Windows Sound "Configure" button enabled
        public const uint FORMFACTOR_HDMI = 9;

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject { }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
        }

        [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            int GetCount(out uint pcDevices);
            int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            int OpenPropertyStore(int stgmAccess, out IPropertyStore ppProperties);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        }

        [Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            int GetCount(out uint cProps);
            int GetAt(uint iProp, out PROPERTYKEY pkey);
            int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
        }

        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
        private class PolicyConfigClientComObject { }

        [Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, out IntPtr ppFormat);
            [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bDefault, out IntPtr ppFormat);
            [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName);
            [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, ref WAVEFORMATEXTENSIBLE pEndpointFormat, IntPtr MixFormat);
            [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
            [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pmftPeriod);
            [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pMode);
            [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr mode);
            [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bFxStore, ref PROPERTYKEY key, out PROPVARIANT pv);
            [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bFxStore, ref PROPERTYKEY key, ref PROPVARIANT pv);
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int role);
        }

        [Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            [PreserveSig] int Initialize(int ShareMode, uint StreamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr AudioSessionGuid);
            [PreserveSig] int GetBufferSize(out uint pNumBufferFrames);
            [PreserveSig] int GetStreamLatency(out long phnsLatency);
            [PreserveSig] int GetCurrentPadding(out uint pNumPaddingFrames);
            [PreserveSig] int IsFormatSupported(int ShareMode, ref WAVEFORMATEXTENSIBLE pFormat, out IntPtr ppClosestMatch);
            [PreserveSig] int GetMixFormat(out IntPtr ppDeviceFormat);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPVARIANT
        {
            public ushort vt;
            public ushort r1, r2, r3;
            public IntPtr p;
            public IntPtr p2;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct WAVEFORMATEXTENSIBLE
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
            public ushort wValidBitsPerSample;
            public uint dwChannelMask;
            public Guid SubFormat;
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PROPVARIANT pvar);

        private static readonly PROPERTYKEY PKEY_Device_FriendlyName = new PROPERTYKEY
        {
            fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
            pid = 14
        };

        private static readonly PROPERTYKEY PKEY_AudioEndpoint_FormFactor = new PROPERTYKEY
        {
            fmtid = new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"),
            pid = 0
        };

        private static readonly PROPERTYKEY PKEY_AudioEndpoint_PhysicalSpeakers = new PROPERTYKEY
        {
            fmtid = new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"),
            pid = 3
        };

        private static readonly PROPERTYKEY PKEY_AudioEndpoint_FullRangeSpeakers = new PROPERTYKEY
        {
            fmtid = new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"),
            pid = 6
        };

        private static readonly Guid KSDATAFORMAT_SUBTYPE_PCM = new Guid("00000001-0000-0010-8000-00aa00389b71");
        private static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");

        private static WAVEFORMATEXTENSIBLE BuildGolden51Format()
        {
            return new WAVEFORMATEXTENSIBLE
            {
                wFormatTag = 0xFFFE,
                nChannels = 6,
                nSamplesPerSec = 48000,
                wBitsPerSample = 32,
                nBlockAlign = 24,
                nAvgBytesPerSec = 48000 * 24,
                cbSize = 22,
                wValidBitsPerSample = 24,
                dwChannelMask = SPEAKER_5POINT1_SURROUND,
                SubFormat = KSDATAFORMAT_SUBTYPE_PCM
            };
        }

        public static List<string> ListActivePlaybackDevices()
        {
            var names = new List<string>();
            try
            {
                var enumObj = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                enumObj.EnumAudioEndpoints(0, 1, out IMMDeviceCollection col);
                col.GetCount(out uint count);

                var pkName = PKEY_Device_FriendlyName;
                for (uint i = 0; i < count; i++)
                {
                    col.Item(i, out IMMDevice dev);
                    dev.OpenPropertyStore(0, out IPropertyStore props);
                    props.GetValue(ref pkName, out PROPVARIANT pv);
                    string name = pv.vt == 31 && pv.p != IntPtr.Zero ? Marshal.PtrToStringUni(pv.p) : null;
                    PropVariantClear(ref pv);
                    if (!string.IsNullOrWhiteSpace(name)) names.Add(name);
                }
            }
            catch { }
            return names;
        }

        public static AudioHealthReport InspectDeviceHealth(string match)
        {
            var report = new AudioHealthReport();
            if (string.IsNullOrWhiteSpace(match)) return report;

            try
            {
                var enumObj = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                var policy = (IPolicyConfig)new PolicyConfigClientComObject();

                string defId = "";
                try
                {
                    enumObj.GetDefaultAudioEndpoint(0, 0, out IMMDevice defDev);
                    if (defDev != null) defDev.GetId(out defId);
                }
                catch { }

                enumObj.EnumAudioEndpoints(0, 1, out IMMDeviceCollection col);
                col.GetCount(out uint count);

                var pkName = PKEY_Device_FriendlyName;
                for (uint i = 0; i < count; i++)
                {
                    col.Item(i, out IMMDevice dev);
                    dev.GetId(out string id);
                    dev.OpenPropertyStore(0, out IPropertyStore props);
                    props.GetValue(ref pkName, out PROPVARIANT pv);
                    string name = pv.vt == 31 && pv.p != IntPtr.Zero ? Marshal.PtrToStringUni(pv.p) : "?";
                    PropVariantClear(ref pv);

                    if (name.IndexOf(match, StringComparison.OrdinalIgnoreCase) < 0) continue;

                    report.DeviceFound = true;
                    report.DeviceName = name;
                    report.DeviceId = id;
                    report.IsDefaultEndpoint = string.Equals(id, defId, StringComparison.OrdinalIgnoreCase);

                    if (policy.GetDeviceFormat(id, 0, out IntPtr pFmt) == 0 && pFmt != IntPtr.Zero)
                    {
                        var w = Marshal.PtrToStructure<WAVEFORMATEXTENSIBLE>(pFmt);
                        report.Channels = w.nChannels;
                        report.ValidBits = w.wValidBitsPerSample;
                        report.SampleRate = w.nSamplesPerSec;
                        report.ChannelMask = w.dwChannelMask;
                        report.IsPcmSubFormat = w.SubFormat == KSDATAFORMAT_SUBTYPE_PCM;
                        Marshal.FreeCoTaskMem(pFmt);
                    }

                    var pkForm = PKEY_AudioEndpoint_FormFactor;
                    var pkPhys = PKEY_AudioEndpoint_PhysicalSpeakers;
                    var pkFull = PKEY_AudioEndpoint_FullRangeSpeakers;
                    policy.GetPropertyValue(id, 0, ref pkForm, out PROPVARIANT pvForm);
                    policy.GetPropertyValue(id, 0, ref pkPhys, out PROPVARIANT pvPhys);
                    policy.GetPropertyValue(id, 0, ref pkFull, out PROPVARIANT pvFull);
                    report.FormFactor = (uint)(pvForm.p.ToInt64() & 0xFFFFFFFF);
                    report.PhysicalSpeakers = (uint)(pvPhys.p.ToInt64() & 0xFFFFFFFF);
                    report.FullRangeSpeakers = (uint)(pvFull.p.ToInt64() & 0xFFFFFFFF);

                    Guid iid = IID_IAudioClient;
                    dev.Activate(ref iid, 23, IntPtr.Zero, out object acObj);
                    if (acObj is IAudioClient ac)
                    {
                        var fmt51 = BuildGolden51Format();
                        int hrEx = ac.IsFormatSupported(1, ref fmt51, out IntPtr closest);
                        if (closest != IntPtr.Zero) Marshal.FreeCoTaskMem(closest);
                        report.Supports51Exclusive = (hrEx == 0);

                        if (ac.GetMixFormat(out IntPtr pMix) == 0 && pMix != IntPtr.Zero)
                        {
                            int hrInit = ac.Initialize(0, 0, 1000000, 0, pMix, IntPtr.Zero);
                            report.SharedInitOk = (hrInit == 0);
                            Marshal.FreeCoTaskMem(pMix);
                        }
                    }

                    break;
                }
            }
            catch { }

            return report;
        }

        private static int ApplyGolden51PropertiesAndFormat(IPolicyConfig policy, string deviceId)
        {
            var pkForm = PKEY_AudioEndpoint_FormFactor;
            var pkPhys = PKEY_AudioEndpoint_PhysicalSpeakers;
            var pkFull = PKEY_AudioEndpoint_FullRangeSpeakers;

            // Keep FormFactor = 9 (HDMI) so Windows Sound "Configure" button always stays enabled
            var pvForm = new PROPVARIANT { vt = 19, p = (IntPtr)FORMFACTOR_HDMI };
            var pvMask = new PROPVARIANT { vt = 19, p = (IntPtr)SPEAKER_5POINT1_SURROUND };

            policy.SetPropertyValue(deviceId, 0, ref pkForm, ref pvForm);
            policy.SetPropertyValue(deviceId, 0, ref pkPhys, ref pvMask);
            policy.SetPropertyValue(deviceId, 0, ref pkFull, ref pvMask);

            var fmt = BuildGolden51Format();
            return policy.SetDeviceFormat(deviceId, ref fmt, IntPtr.Zero);
        }

        /// <summary>
        /// Silently re-applies the golden 5.1 24-bit 48 kHz (0x60F) format + FormFactor=9 without changing default endpoint.
        /// </summary>
        public static bool EnsureGolden51Format(string match, out int hrFormat, out string message)
        {
            hrFormat = -1;
            message = "Device not found";
            try
            {
                var enumObj = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                var policy = (IPolicyConfig)new PolicyConfigClientComObject();
                enumObj.EnumAudioEndpoints(0, 1, out IMMDeviceCollection col);
                col.GetCount(out uint count);

                var pkName = PKEY_Device_FriendlyName;
                for (uint i = 0; i < count; i++)
                {
                    col.Item(i, out IMMDevice dev);
                    dev.GetId(out string id);
                    dev.OpenPropertyStore(0, out IPropertyStore props);
                    props.GetValue(ref pkName, out PROPVARIANT pv);
                    string name = pv.vt == 31 && pv.p != IntPtr.Zero ? Marshal.PtrToStringUni(pv.p) : "?";
                    PropVariantClear(ref pv);

                    if (name.IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        hrFormat = ApplyGolden51PropertiesAndFormat(policy, id);
                        message = string.Format("Healed {0} -> 5.1 (0x60F) 24-bit 48kHz Studio Quality (hr=0x{1:X})", name, hrFormat);
                        return hrFormat == 0;
                    }
                }
            }
            catch (Exception ex)
            {
                message = "Heal error: " + ex.Message;
            }
            return false;
        }

        public static string SwitchTo(string match, bool configure51, bool quickFlipResync = true)
        {
            if (string.IsNullOrWhiteSpace(match))
            {
                return "No Windows audio target specified";
            }

            try
            {
                var enumObj = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                var policy = (IPolicyConfig)new PolicyConfigClientComObject();
                enumObj.EnumAudioEndpoints(0, 1, out IMMDeviceCollection col);
                col.GetCount(out uint count);

                string targetId = null;
                string targetName = null;
                string alternateId = null;

                var pkName = PKEY_Device_FriendlyName;
                for (uint i = 0; i < count; i++)
                {
                    col.Item(i, out IMMDevice dev);
                    dev.GetId(out string id);
                    dev.OpenPropertyStore(0, out IPropertyStore props);
                    props.GetValue(ref pkName, out PROPVARIANT pv);
                    string name = pv.vt == 31 && pv.p != IntPtr.Zero ? Marshal.PtrToStringUni(pv.p) : "?";
                    PropVariantClear(ref pv);

                    if (targetId == null && name.IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        targetId = id;
                        targetName = name;
                    }
                    else if (alternateId == null)
                    {
                        alternateId = id;
                    }
                }

                if (targetId == null)
                {
                    return string.Format("Audio device matching '{0}' not found/active", match);
                }

                // 1. Pre-format 5.1 24-bit 48kHz (0x60F Studio Quality) + FormFactor=9 BEFORE switching
                int hrFormat = 0;
                if (configure51)
                {
                    hrFormat = ApplyGolden51PropertiesAndFormat(policy, targetId);
                }

                // 2. Quick-Flip Re-Sync Pulse (40ms): forces active streams (browsers/media players) to re-latch cleanly
                if (quickFlipResync && alternateId != null)
                {
                    policy.SetDefaultEndpoint(alternateId, 0);
                    policy.SetDefaultEndpoint(alternateId, 1);
                    policy.SetDefaultEndpoint(alternateId, 2);
                    Thread.Sleep(40);
                }

                // 3. Lock target endpoint across Console (0), Multimedia (1), and Communications (2)
                policy.SetDefaultEndpoint(targetId, 0);
                policy.SetDefaultEndpoint(targetId, 1);
                policy.SetDefaultEndpoint(targetId, 2);

                if (configure51)
                {
                    return string.Format("Default Audio -> {0} (5.1 24-bit 48kHz Studio Quality, hr=0x{1:X})", targetName, hrFormat);
                }
                return string.Format("Default Audio -> {0}", targetName);
            }
            catch (Exception ex)
            {
                return "Audio switch error: " + ex.Message;
            }
        }
    }
}
