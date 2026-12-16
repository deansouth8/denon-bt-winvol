using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace DenonBTWinVol
{
    /// <summary>
    /// 100% Native C# Windows Core Audio endpoint switcher.
    /// Zero external PowerShell or script dependencies.
    /// Supports 5.1 24-bit 48 kHz LPCM format locking and Quick-Flip audio stream resync.
    /// </summary>
    public static class NativeAudioSwitcher
    {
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

        private static readonly PROPERTYKEY PKEY_AudioEndpoint_PhysicalSpeakers = new PROPERTYKEY
        {
            fmtid = new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"),
            pid = 3
        };

        private static readonly PROPERTYKEY PKEY_AudioEndpoint_FullRangeSpeakers = new PROPERTYKEY
        {
            fmtid = new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"),
            pid = 0
        };

        private static readonly Guid KSDATAFORMAT_SUBTYPE_PCM = new Guid("00000001-0000-0010-8000-00aa00389b71");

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
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        names.Add(name);
                    }
                }
            }
            catch { }
            return names;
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

                // 1. Pre-format 5.1 24-bit 48kHz LPCM BEFORE switching default endpoint
                int hrFormat = 0;
                if (configure51)
                {
                    var pkPhys = PKEY_AudioEndpoint_PhysicalSpeakers;
                    var pkFull = PKEY_AudioEndpoint_FullRangeSpeakers;
                    var pvMask = new PROPVARIANT { vt = 19, p = (IntPtr)0x3F };
                    policy.SetPropertyValue(targetId, 0, ref pkPhys, ref pvMask);
                    policy.SetPropertyValue(targetId, 0, ref pkFull, ref pvMask);

                    var fmt = new WAVEFORMATEXTENSIBLE
                    {
                        wFormatTag = 0xFFFE,
                        nChannels = 6,
                        nSamplesPerSec = 48000,
                        wBitsPerSample = 32,
                        nBlockAlign = 24,
                        nAvgBytesPerSec = 48000 * 24,
                        cbSize = 22,
                        wValidBitsPerSample = 24,
                        dwChannelMask = 0x3F,
                        SubFormat = KSDATAFORMAT_SUBTYPE_PCM
                    };
                    hrFormat = policy.SetDeviceFormat(targetId, ref fmt, IntPtr.Zero);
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
                    return string.Format("Default Audio -> {0} (5.1 24-bit 48kHz LPCM, hr=0x{1:X})", targetName, hrFormat);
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
