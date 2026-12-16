using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace DenonBTWinVol
{
    public class BluetoothDeviceItem
    {
        public string Name { get; set; } = "";
        public ulong Address { get; set; }
        public string MacString => BluetoothDiscovery.FormatMac(Address);
        public bool Connected { get; set; }
        public bool Authenticated { get; set; }

        public override string ToString()
        {
            string status = Connected ? " [Connected]" : "";
            return string.Format("{0}  ({1}){2}", string.IsNullOrWhiteSpace(Name) ? "Unknown Device" : Name, MacString, status);
        }
    }

    public static class BluetoothDiscovery
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEMTIME
        {
            public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BLUETOOTH_DEVICE_SEARCH_PARAMS
        {
            public uint dwSize;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnAuthenticated;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnRemembered;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnUnknown;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnConnected;
            [MarshalAs(UnmanagedType.Bool)] public bool fIssueInquiry;
            public byte cTimeoutMultiplier;
            public IntPtr hRadio;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BLUETOOTH_DEVICE_INFO
        {
            public uint dwSize;
            public ulong Address;
            public uint ulClassofDevice;
            [MarshalAs(UnmanagedType.Bool)] public bool fConnected;
            [MarshalAs(UnmanagedType.Bool)] public bool fRemembered;
            [MarshalAs(UnmanagedType.Bool)] public bool fAuthenticated;
            public SYSTEMTIME stLastSeen;
            public SYSTEMTIME stLastUsed;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)]
            public string szName;
        }

        [DllImport("BluetoothAPIs.dll", SetLastError = true)]
        private static extern IntPtr BluetoothFindFirstDevice(ref BLUETOOTH_DEVICE_SEARCH_PARAMS pbtsp, ref BLUETOOTH_DEVICE_INFO pbtdi);

        [DllImport("BluetoothAPIs.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BluetoothFindNextDevice(IntPtr hFind, ref BLUETOOTH_DEVICE_INFO pbtdi);

        [DllImport("BluetoothAPIs.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BluetoothFindDeviceClose(IntPtr hFind);

        public static List<BluetoothDeviceItem> GetPairedDevices()
        {
            var results = new List<BluetoothDeviceItem>();
            try
            {
                var search = new BLUETOOTH_DEVICE_SEARCH_PARAMS
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_SEARCH_PARAMS)),
                    fReturnAuthenticated = true,
                    fReturnRemembered = true,
                    fReturnUnknown = false,
                    fReturnConnected = true,
                    fIssueInquiry = false,
                    cTimeoutMultiplier = 1,
                    hRadio = IntPtr.Zero
                };

                var info = new BLUETOOTH_DEVICE_INFO
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO))
                };

                IntPtr hFind = BluetoothFindFirstDevice(ref search, ref info);
                if (hFind == IntPtr.Zero) return results;

                try
                {
                    do
                    {
                        if (info.Address != 0)
                        {
                            results.Add(new BluetoothDeviceItem
                            {
                                Name = (info.szName ?? "").Trim(),
                                Address = info.Address,
                                Connected = info.fConnected,
                                Authenticated = info.fAuthenticated
                            });
                        }
                    } while (BluetoothFindNextDevice(hFind, ref info));
                }
                finally
                {
                    BluetoothFindDeviceClose(hFind);
                }
            }
            catch { }

            results.Sort((a, b) =>
            {
                bool aDenon = a.Name.IndexOf("denon", StringComparison.OrdinalIgnoreCase) >= 0;
                bool bDenon = b.Name.IndexOf("denon", StringComparison.OrdinalIgnoreCase) >= 0;
                if (aDenon != bDenon) return aDenon ? -1 : 1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return results;
        }

        public static BluetoothDeviceItem FindDefaultDenonReceiver()
        {
            var devices = GetPairedDevices();
            foreach (var d in devices)
            {
                if (d.Name.IndexOf("denon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    d.Name.IndexOf("avr-s5", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return d;
                }
            }
            return null;
        }

        public static string FormatMac(ulong addr)
        {
            if (addr == 0) return "";
            return string.Format("{0:X2}:{1:X2}:{2:X2}:{3:X2}:{4:X2}:{5:X2}",
                (addr >> 40) & 0xFF,
                (addr >> 32) & 0xFF,
                (addr >> 24) & 0xFF,
                (addr >> 16) & 0xFF,
                (addr >> 8) & 0xFF,
                addr & 0xFF);
        }

        public static bool TryParseMac(string mac, out ulong addr)
        {
            addr = 0;
            if (string.IsNullOrWhiteSpace(mac)) return false;
            string hex = mac.Replace(":", "").Replace("-", "").Replace(" ", "").Trim();
            if (hex.Length != 12) return false;
            return ulong.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out addr);
        }
    }
}
