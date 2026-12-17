using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace DenonBTWinVol
{
    public class AudioProfileConfig
    {
        public string Name { get; set; } = "";
        public string WindowsAudioMatch { get; set; } = "";
        public int? DenonInputCode { get; set; }
        public bool Configure51Lpcm { get; set; }
        public bool ShowInTray { get; set; } = true;
    }

    public class AppConfig
    {
        public string ReceiverName { get; set; } = "Denon AVR-S540BT";
        public string ReceiverMac { get; set; } = "";
        public uint RfcommChannel { get; set; } = 2;
        public bool RestoreInputAfterDisplayWake { get; set; } = true;
        public bool QuickFlipAudioResync { get; set; } = true;
        public bool MaintainDenon51Audio { get; set; } = true;
        public bool AutoCheckUpdates { get; set; } = true;
        public List<AudioProfileConfig> AudioProfiles { get; set; } = new List<AudioProfileConfig>();

        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        /// <summary>
        /// Hardware config lives machine-wide in %PROGRAMDATA%\Denon BT WinVol\config.json
        /// so all Windows user accounts on the PC share the same connected Denon receiver.
        /// Falls back to %LOCALAPPDATA%\Denon BT WinVol\config.json if running portable without ProgramData write permission.
        /// </summary>
        public static string MachineConfigPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Denon BT WinVol", "config.json");

        public static string UserConfigPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Denon BT WinVol", "config.json");

        public static string ActiveConfigPath { get; private set; } = MachineConfigPath;

        public static AppConfig LoadOrCreateDefault()
        {
            AppConfig cfg = TryLoad(MachineConfigPath);
            if (cfg != null)
            {
                ActiveConfigPath = MachineConfigPath;
                EnsureValidDefaults(cfg);
                return cfg;
            }

            cfg = TryLoad(UserConfigPath);
            if (cfg != null)
            {
                ActiveConfigPath = UserConfigPath;
                EnsureValidDefaults(cfg);
                return cfg;
            }

            cfg = BuildAutoDetectedConfig();
            cfg.Save();
            return cfg;
        }

        private static AppConfig TryLoad(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<AppConfig>(json, JsonOpts);
            }
            catch
            {
                return null;
            }
        }

        private static void EnsureValidDefaults(AppConfig cfg)
        {
            if (cfg.RfcommChannel == 0) cfg.RfcommChannel = 2;
            if (cfg.AudioProfiles == null || cfg.AudioProfiles.Count == 0)
            {
                cfg.AudioProfiles = DetectDefaultAudioProfiles();
            }
            if (string.IsNullOrWhiteSpace(cfg.ReceiverMac))
            {
                var found = BluetoothDiscovery.FindDefaultDenonReceiver();
                if (found != null)
                {
                    cfg.ReceiverName = string.IsNullOrWhiteSpace(found.Name) ? "Denon AVR" : found.Name;
                    cfg.ReceiverMac = found.MacString;
                }
            }
        }

        private static AppConfig BuildAutoDetectedConfig()
        {
            var cfg = new AppConfig
            {
                RfcommChannel = 2,
                RestoreInputAfterDisplayWake = true,
                QuickFlipAudioResync = true,
                AudioProfiles = DetectDefaultAudioProfiles()
            };

            var found = BluetoothDiscovery.FindDefaultDenonReceiver();
            if (found != null)
            {
                cfg.ReceiverName = string.IsNullOrWhiteSpace(found.Name) ? "Denon AVR-S540BT" : found.Name;
                cfg.ReceiverMac = found.MacString;
            }
            return cfg;
        }

        public static List<AudioProfileConfig> DetectDefaultAudioProfiles()
        {
            var list = new List<AudioProfileConfig>();
            var activeDevices = NativeAudioSwitcher.ListActivePlaybackDevices();

            bool hasDenon = activeDevices.Exists(d => d.IndexOf("DENON", StringComparison.OrdinalIgnoreCase) >= 0);
            bool hasLgTv = activeDevices.Exists(d => d.IndexOf("LG TV", StringComparison.OrdinalIgnoreCase) >= 0);
            bool hasCorsair = activeDevices.Exists(d => d.IndexOf("CORSAIR", StringComparison.OrdinalIgnoreCase) >= 0);
            bool hasPsVr2 = activeDevices.Exists(d => d.IndexOf("PS VR2", StringComparison.OrdinalIgnoreCase) >= 0);

            list.Add(new AudioProfileConfig
            {
                Name = "Denon 5.1 (GAME)",
                WindowsAudioMatch = "DENON",
                DenonInputCode = 0x56,
                Configure51Lpcm = true,
                ShowInTray = true
            });

            if (hasLgTv)
            {
                list.Add(new AudioProfileConfig
                {
                    Name = "LG TV (TV AUDIO)",
                    WindowsAudioMatch = "LG TV",
                    DenonInputCode = 0x57,
                    Configure51Lpcm = false,
                    ShowInTray = true
                });
            }
            else
            {
                list.Add(new AudioProfileConfig
                {
                    Name = "TV Audio (ARC)",
                    WindowsAudioMatch = "",
                    DenonInputCode = 0x57,
                    Configure51Lpcm = false,
                    ShowInTray = true
                });
            }

            if (hasCorsair)
            {
                list.Add(new AudioProfileConfig
                {
                    Name = "Corsair Headset",
                    WindowsAudioMatch = "CORSAIR",
                    DenonInputCode = null,
                    Configure51Lpcm = false,
                    ShowInTray = true
                });
            }

            if (hasPsVr2)
            {
                list.Add(new AudioProfileConfig
                {
                    Name = "PS VR2 Audio",
                    WindowsAudioMatch = "PS VR2",
                    DenonInputCode = null,
                    Configure51Lpcm = false,
                    ShowInTray = false
                });
            }

            if (!hasDenon && !hasLgTv && !hasCorsair)
            {
                // Add up to 2 other discovered playback devices so fresh installs get useful defaults
                int added = 0;
                foreach (var dev in activeDevices)
                {
                    if (dev.IndexOf("DENON", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    string shortName = dev.Length > 26 ? dev.Substring(0, 26).Trim() : dev;
                    list.Add(new AudioProfileConfig
                    {
                        Name = shortName,
                        WindowsAudioMatch = dev,
                        DenonInputCode = null,
                        Configure51Lpcm = false,
                        ShowInTray = true
                    });
                    if (++added >= 2) break;
                }
            }

            return list;
        }

        public bool Save()
        {
            string json = JsonSerializer.Serialize(this, JsonOpts);

            // Prefer machine-wide %PROGRAMDATA% so every Windows user shares the connected Denon hardware config
            if (TryWrite(MachineConfigPath, json))
            {
                ActiveConfigPath = MachineConfigPath;
                return true;
            }

            if (TryWrite(UserConfigPath, json))
            {
                ActiveConfigPath = UserConfigPath;
                return true;
            }

            return false;
        }

        private static bool TryWrite(string path, string content)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, content);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
