using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace DenonBTWinVol
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct SOCKADDR_BTH
    {
        public ushort addressFamily;
        public ulong btAddr;
        public Guid serviceClassId;
        public uint port;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POWERBROADCAST_SETTING
    {
        public Guid PowerSetting;
        public uint DataLength;
        public byte Data;
    }

    public static class NativeMethods
    {
        [DllImport("shcore.dll")]
        public static extern int SetProcessDpiAwareness(int value);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid PowerSettingGuid, int Flags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterPowerSettingNotification(IntPtr Handle);

        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_BORDER_COLOR = 34;
        public const int DWMWA_CAPTION_COLOR = 35;
        public const int DWMWCP_ROUND = 2;

        public const int WM_POWERBROADCAST = 0x0218;
        public const int PBT_POWERSETTINGCHANGE = 0x8013;
        public const int DEVICE_NOTIFY_WINDOW_HANDLE = 0x00000000;

        // Windows 10/11 Console Display State: 0 = Off, 1 = On, 2 = Dimmed
        public static readonly Guid GUID_CONSOLE_DISPLAY_STATE = new Guid("6FE69556-704A-47A0-8F24-C28D936FDA47");

        public static void ApplyWin11WindowStyle(IntPtr hwnd, bool isFlyout)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

                int corner = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

                if (isFlyout)
                {
                    int borderCol = 0x003A3A3A;
                    DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderCol, sizeof(int));
                }
                else
                {
                    int capCol = 0x001C1C1C;
                    DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref capCol, sizeof(int));
                }
            }
            catch { }
        }

        public static Icon LoadAppIcon(int preferredSize = 0)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("DenonBTWinVol.Assets.denon-bt-winvol.ico"))
                {
                    if (s != null)
                    {
                        if (preferredSize > 0)
                        {
                            return new Icon(s, new Size(preferredSize, preferredSize));
                        }
                        return new Icon(s);
                    }
                }
            }
            catch { }

            try
            {
                return Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? AppContext.BaseDirectory);
            }
            catch
            {
                return SystemIcons.Application;
            }
        }
    }

    public static class WinSock
    {
        public const int AF_BTH = 32;
        public const int SOCK_STREAM = 1;
        public const int BTHPROTO_RFCOMM = 3;
        public const int SOL_SOCKET = 0xFFFF;
        public const int SO_RCVTIMEO = 0x1006;
        public const int SO_SNDTIMEO = 0x1005;

        [DllImport("ws2_32.dll", SetLastError = true)]
        public static extern int WSAStartup(short wVersionRequested, byte[] lpWSAData);

        [DllImport("ws2_32.dll", SetLastError = true)]
        public static extern IntPtr socket(int af, int type, int protocol);

        [DllImport("ws2_32.dll", SetLastError = true)]
        public static extern int connect(IntPtr s, ref SOCKADDR_BTH name, int namelen);

        [DllImport("ws2_32.dll", SetLastError = true)]
        public static extern int send(IntPtr s, byte[] buf, int len, int flags);

        [DllImport("ws2_32.dll", SetLastError = true)]
        public static extern int recv(IntPtr s, byte[] buf, int len, int flags);

        [DllImport("ws2_32.dll", SetLastError = true)]
        public static extern int closesocket(IntPtr s);

        [DllImport("ws2_32.dll", SetLastError = true)]
        public static extern int setsockopt(IntPtr s, int level, int optname, ref int optval, int optlen);

        [DllImport("ws2_32.dll")]
        public static extern int WSAGetLastError();
    }
}
