using System;
using Microsoft.Win32;

namespace DenonBTWinVol
{
    public static class StartupManager
    {
        private const string RunSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "DenonBTWinVol";

        public static bool IsMachineStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(RunSubKey, false))
                {
                    return key?.GetValue(ValueName) != null;
                }
            }
            catch { return false; }
        }

        public static bool IsUserStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunSubKey, false))
                {
                    return key?.GetValue(ValueName) != null;
                }
            }
            catch { return false; }
        }

        public static bool IsStartupEnabled() => IsMachineStartupEnabled() || IsUserStartupEnabled();

        public static bool SetStartupEnabled(bool enable, out string scopeMessage)
        {
            string exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
            {
                scopeMessage = "Could not determine executable path.";
                return false;
            }

            string quoted = "\"" + exePath + "\"";

            // Try machine-wide HKLM first (succeeds when elevated); otherwise use HKCU cleanly
            try
            {
                using (RegistryKey hklm = Registry.LocalMachine.OpenSubKey(RunSubKey, true))
                {
                    if (hklm != null)
                    {
                        if (enable) hklm.SetValue(ValueName, quoted, RegistryValueKind.String);
                        else hklm.DeleteValue(ValueName, false);
                        // Avoid duplicate user entry when machine-wide entry manages startup
                        TryClearUserStartup();
                        scopeMessage = enable ? "Enabled for all users (HKLM)." : "Disabled for all users (HKLM).";
                        return true;
                    }
                }
            }
            catch { }

            try
            {
                using (RegistryKey hkcu = Registry.CurrentUser.OpenSubKey(RunSubKey, true))
                {
                    if (hkcu != null)
                    {
                        if (enable) hkcu.SetValue(ValueName, quoted, RegistryValueKind.String);
                        else hkcu.DeleteValue(ValueName, false);
                        scopeMessage = enable ? "Enabled for current user (HKCU)." : "Disabled for current user (HKCU).";
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                scopeMessage = "Could not update startup setting: " + ex.Message;
                return false;
            }

            scopeMessage = "Startup registry key unavailable.";
            return false;
        }

        private static void TryClearUserStartup()
        {
            try
            {
                using (RegistryKey hkcu = Registry.CurrentUser.OpenSubKey(RunSubKey, true))
                {
                    hkcu?.DeleteValue(ValueName, false);
                }
            }
            catch { }
        }
    }
}
