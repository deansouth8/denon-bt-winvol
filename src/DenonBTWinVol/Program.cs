using System;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;

namespace DenonBTWinVol
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Silent background guard mode (invoked by SYSTEM Scheduled Task on boot/logon/interval):
            // Fast <5ms byte-level verification; only repairs & reloads if an EDID override is missing or tampered.
            if (args != null && args.Any(a => string.Equals(a, "--check-and-repair-edid", StringComparison.OrdinalIgnoreCase)))
            {
                bool silent = args.Any(a => string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase));
                int code = AudioGuardian.RunElevatedCheckAndRepairIfNeeded(silent, out string report);
                if (!silent)
                {
                    MessageBox.Show(report, "Denon BT WinVol — EDID Guard", MessageBoxButtons.OK,
                        code == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
                return code;
            }

            // Elevated 1-shot forced repair mode: patches ALL DON005B GPU ports with 5.1/7.1 24-bit LPCM EDID and reloads driver
            if (args != null && args.Any(a => string.Equals(a, "--repair-edid", StringComparison.OrdinalIgnoreCase)))
            {
                bool silent = args.Any(a => string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase));
                int code = AudioGuardian.RunElevatedEdidRepair(silent, out string report);
                if (!silent)
                {
                    MessageBox.Show(
                        report,
                        code == 0 ? "Denon BT WinVol — 5.1 Audio EDID Repaired" : "Denon BT WinVol — EDID Repair",
                        MessageBoxButtons.OK,
                        code == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
                return code;
            }

            // Replace any prior running instance cleanly
            try
            {
                int myPid = Process.GetCurrentProcess().Id;
                foreach (Process p in Process.GetProcessesByName("DenonBTWinVol"))
                {
                    if (p.Id != myPid)
                    {
                        try { p.Kill(); p.WaitForExit(1500); } catch { }
                    }
                }
            }
            catch { }

            Application.Run(new MainForm());
            return 0;
        }
    }
}
