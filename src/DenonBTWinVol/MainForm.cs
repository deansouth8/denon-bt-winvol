using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DenonBTWinVol
{
    public class MainForm : Form
    {
        private const int IDLE_POLL_INTERVAL_MS = 4000;
        private const int SOURCE_TV_AUDIO = 0x57;

        private AppConfig _config;

        private IntPtr _sock = new IntPtr(-1);
        private volatile bool _connected = false;
        private volatile bool _stopRequested = false;
        private readonly object _sendLock = new object();
        private readonly object _connectLock = new object();

        private readonly AutoResetEvent _volEvent = new AutoResetEvent(false);
        private readonly AutoResetEvent _modeEvent = new AutoResetEvent(false);
        private readonly AutoResetEvent _tunerEvent = new AutoResetEvent(false);
        private readonly AutoResetEvent _srcEvent = new AutoResetEvent(false);

        private volatile int _volTargetRaw = -1;
        private volatile int _volCurrentRaw = -1;
        private volatile int _activeSourceCode = -1;
        private volatile bool _muted = false;
        private volatile string _currentSoundMode = "";
        private volatile string _targetSoundMode = null;

        // Gentle Display-Wake ARC Restore state
        private IntPtr _powerNotifyHandle = IntPtr.Zero;
        private volatile bool _displayWasOff = false;
        private volatile int _sourceBeforeDisplaySleep = -1;
        private int _wakeRestoreToken = 0;

        // Self-Validating 5.1 Audio & EDID Guardian state
        private int _audioCheckToken = 0;
        private volatile bool _edidRepairNeeded = false;
        private long _lastEdidAlertTicks = 0;
        private ToolStripMenuItem _miAudioGuard;
        private System.Windows.Forms.Timer _audioGuardTimer;

        // GitHub Releases Auto-Updater state
        private UpdateInfo _pendingUpdate = null;
        private ToolStripMenuItem _miUpdate;
        private System.Windows.Forms.Timer _updateCheckTimer;
        private bool _lastBalloonWasUpdate = false;
        private volatile bool _updateDownloadBusy = false;

        // Receiver-reported Tuner & USB/BT metadata over Bluetooth
        private volatile int _fmPreset = 20;
        private volatile int _fmFreqKhz = 98700;
        private volatile int _amPreset = 1;
        private volatile int _amFreqKhz = 1300;
        private volatile bool _tunerStereo = true;
        private volatile string _usbBtTimer = "";
        private volatile string _usbBtMeta = "";

        private readonly Dictionary<int, string> _knownSources = new Dictionary<int, string>
        {
            { 0x52, "CBL/SAT" },
            { 0x53, "DVD" },
            { 0x55, "Blu-ray" },
            { 0x56, "GAME" },
            { 0x54, "MEDIA PLAYER" },
            { 0x57, "TV AUDIO" },
            { 0x07, "Bluetooth" },
            { 0x40, "USB" },
            { 0x81, "Tuner FM" },
            { 0x82, "Tuner AM" }
        };

        private readonly KeyValuePair<int, string>[] _sourceOrder = new KeyValuePair<int, string>[]
        {
            new KeyValuePair<int, string>(0x56, "GAME"),
            new KeyValuePair<int, string>(0x57, "TV AUDIO"),
            new KeyValuePair<int, string>(0x52, "CBL/SAT"),
            new KeyValuePair<int, string>(0x53, "DVD"),
            new KeyValuePair<int, string>(0x55, "Blu-ray"),
            new KeyValuePair<int, string>(0x54, "MEDIA PLAYER"),
            new KeyValuePair<int, string>(0x07, "Bluetooth"),
            new KeyValuePair<int, string>(0x40, "USB"),
            new KeyValuePair<int, string>(0x81, "Tuner FM"),
            new KeyValuePair<int, string>(0x82, "Tuner AM")
        };

        private readonly string[] _soundModes = new string[]
        {
            "Direct",
            "Stereo",
            "Multi Ch In",
            "Multi Ch Stereo",
            "Dolby PLII Movie",
            "Dolby PLII Music",
            "Dolby PLII Game",
            "DTS Neo:6 Cinema"
        };

        private float _dpiScale = 1.0f;
        private VfdDisplayPanel _vfd;
        private RotaryVolumeKnob _knob;
        private TableLayoutPanel _routeBar;
        private TextBox _txtTunerFreq;
        private readonly Dictionary<int, Button> _srcButtons = new Dictionary<int, Button>();
        private readonly Dictionary<string, Button> _modeButtons = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);

        // Pop-out Packet Shell Window
        private Form _logPopup;
        private RichTextBox _rtbLog;
        private TextBox _txtCli;

        // Native Windows 11 System Tray + Master Volume Knob Flyout
        private NotifyIcon _trayIcon;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _miWakeRestore;
        private Form _knobPopup;
        private RotaryVolumeKnob _miniKnob;
        private long _lastFlyoutDeactivateTicks = 0;
        private bool _allowMainFormVisible = false;
        private bool _realExitRequested = false;

        private int S(float logicalPx) => (int)Math.Round(logicalPx * _dpiScale);

        public MainForm()
        {
            byte[] wsa = new byte[512];
            WinSock.WSAStartup(0x0202, wsa);

            _config = AppConfig.LoadOrCreateDefault();

            using (Graphics g = this.CreateGraphics())
            {
                _dpiScale = g.DpiX / 96.0f;
                if (_dpiScale < 1.0f) _dpiScale = 1.0f;
            }

            this.Text = "Denon BT WinVol";
            this.Size = new Size(S(780), S(530));
            this.MinimumSize = new Size(S(720), S(480));
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(28, 28, 30);
            this.ForeColor = Color.FromArgb(242, 242, 245);
            this.Font = new Font("Segoe UI", 9.5F, FontStyle.Regular);
            this.Icon = NativeMethods.LoadAppIcon();
            this.ShowInTaskbar = false;

            BuildPopoutLogWindow();
            BuildUI();
            BuildMiniKnobFlyout();
            BuildSystemTray();

            this.FormClosing += (s, e) =>
            {
                if (!_realExitRequested && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    HideFullAppToTray();
                    return;
                }
                UnregisterDisplayPowerNotifications();
                SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
                if (_trayIcon != null) _trayIcon.Visible = false;
                Disconnect();
            };

            IntPtr h = this.Handle;
            NativeMethods.ApplyWin11WindowStyle(h, false);
            RegisterDisplayPowerNotifications();
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            _audioGuardTimer = new System.Windows.Forms.Timer { Interval = 5 * 60 * 1000 };
            _audioGuardTimer.Tick += (s, e) => RunAudioHealthCheckAsync(0, "Periodic Guard");
            _audioGuardTimer.Start();

            _updateCheckTimer = new System.Windows.Forms.Timer { Interval = 12 * 60 * 60 * 1000 };
            _updateCheckTimer.Tick += (s, e) => CheckForUpdatesInBackground(false);
            _updateCheckTimer.Start();

            ConnectAsync();
            RunAudioHealthCheckAsync(2500, "Startup");
            if (_config.AutoCheckUpdates)
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    Thread.Sleep(15000);
                    if (!_stopRequested && !this.IsDisposed) CheckForUpdatesInBackground(false);
                });
            }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!_allowMainFormVisible)
            {
                value = false;
                if (!this.IsHandleCreated) CreateHandle();
            }
            base.SetVisibleCore(value);
        }

        private void RegisterDisplayPowerNotifications()
        {
            try
            {
                if (_powerNotifyHandle != IntPtr.Zero || !this.IsHandleCreated) return;
                Guid g = NativeMethods.GUID_CONSOLE_DISPLAY_STATE;
                _powerNotifyHandle = NativeMethods.RegisterPowerSettingNotification(
                    this.Handle, ref g, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);
            }
            catch { }
        }

        private void UnregisterDisplayPowerNotifications()
        {
            try
            {
                if (_powerNotifyHandle != IntPtr.Zero)
                {
                    NativeMethods.UnregisterPowerSettingNotification(_powerNotifyHandle);
                    _powerNotifyHandle = IntPtr.Zero;
                }
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_POWERBROADCAST &&
                m.WParam.ToInt32() == NativeMethods.PBT_POWERSETTINGCHANGE &&
                m.LParam != IntPtr.Zero)
            {
                try
                {
                    var ps = (POWERBROADCAST_SETTING)Marshal.PtrToStructure(m.LParam, typeof(POWERBROADCAST_SETTING));
                    if (ps.PowerSetting == NativeMethods.GUID_CONSOLE_DISPLAY_STATE && ps.DataLength >= 1)
                    {
                        HandleConsoleDisplayStateChanged(ps.Data);
                    }
                }
                catch { }
            }
            base.WndProc(ref m);
        }

        private void HandleConsoleDisplayStateChanged(byte state)
        {
            // 0 = Display Off, 1 = Display On, 2 = Dimmed
            if (state == 0)
            {
                _displayWasOff = true;
                _sourceBeforeDisplaySleep = _activeSourceCode;
                string srcName = _sourceBeforeDisplaySleep >= 0 && _knownSources.ContainsKey(_sourceBeforeDisplaySleep)
                    ? _knownSources[_sourceBeforeDisplaySleep] : "Unknown";
                AddLog("POWER", null, "Display OFF — noted active Denon input: " + srcName);
            }
            else if (state == 1 && _displayWasOff)
            {
                _displayWasOff = false;
                int prevSrc = _sourceBeforeDisplaySleep;
                AddLog("POWER", null, "Display ON (wake detected)");

                if (_config.RestoreInputAfterDisplayWake && prevSrc >= 0 && prevSrc != SOURCE_TV_AUDIO)
                {
                    StartGentlePostWakeArcRestore(prevSrc);
                }

                RunAudioHealthCheckAsync(3000, "Display Wake");
            }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            AddLog("DISPLAY", null, "Display/HDMI configuration change detected — scheduling 5.1 audio validation");
            RunAudioHealthCheckAsync(2500, "Display/HDMI Change");
        }

        private void RunAudioHealthCheckAsync(int delayMs, string reason)
        {
            if (!_config.MaintainDenon51Audio) return;
            int token = Interlocked.Increment(ref _audioCheckToken);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                if (delayMs > 0) Thread.Sleep(delayMs);
                if (_stopRequested || Volatile.Read(ref _audioCheckToken) != token) return;

                string denonMatch = "DENON";
                foreach (var p in _config.AudioProfiles)
                {
                    if (p.Configure51Lpcm && !string.IsNullOrWhiteSpace(p.WindowsAudioMatch))
                    {
                        denonMatch = p.WindowsAudioMatch;
                        break;
                    }
                }

                var res = AudioGuardian.ValidateAndAutoHeal(denonMatch);
                AddLog("GUARD", null, string.Format("[{0}] {1}: {2}", reason, res.Status, res.Summary));

                bool needsEdid = (res.Status == AudioGuardStatus.EdidRepairRequired);
                _edidRepairNeeded = needsEdid;
                UpdateAudioGuardTrayState(needsEdid);

                if (needsEdid)
                {
                    long now = DateTime.UtcNow.Ticks;
                    long elapsedSec = (now - Interlocked.Read(ref _lastEdidAlertTicks)) / TimeSpan.TicksPerSecond;
                    if (elapsedSec > 1800) // At most once every 30 minutes
                    {
                        Interlocked.Exchange(ref _lastEdidAlertTicks, now);
                        ShowTrayEdidBalloon(res.Summary);
                    }
                }
            });
        }

        private void UpdateAudioGuardTrayState(bool needsRepair)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke(new Action(() => UpdateAudioGuardTrayState(needsRepair))); } catch { }
                return;
            }
            if (_miAudioGuard != null)
            {
                _miAudioGuard.Text = needsRepair
                    ? "⚠ Repair 5.1 Audio EDID Needed (Admin)"
                    : "Verify / Repair 5.1 Audio EDID (Admin)";
                _miAudioGuard.ForeColor = needsRepair
                    ? Color.FromArgb(255, 200, 80)
                    : Color.FromArgb(245, 245, 247);
            }
        }

        private void ShowTrayEdidBalloon(string detail)
        {
            if (this.IsDisposed || _trayIcon == null) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke(new Action(() => ShowTrayEdidBalloon(detail))); } catch { }
                return;
            }
            try
            {
                _lastBalloonWasUpdate = false;
                _trayIcon.ShowBalloonTip(
                    7000,
                    "Denon BT WinVol — 5.1 Audio EDID Check",
                    detail + "\nClick here to unlock 5.1 24-bit LPCM on all GPU ports.",
                    ToolTipIcon.Warning);
            }
            catch { }
        }

        private void CheckForUpdatesInBackground(bool userInitiated)
        {
            if (_updateDownloadBusy) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var info = AutoUpdater.CheckForUpdateAsync().GetAwaiter().GetResult();
                    if (info != null)
                    {
                        _pendingUpdate = info;
                        AddLog("UPDATE", null, "New release available: " + info.TagName);
                        UpdateTrayUpdateItem(info);

                        if (userInitiated)
                        {
                            this.BeginInvoke(new Action(() => PromptAndInstallUpdate(info)));
                        }
                        else
                        {
                            ShowTrayUpdateBalloon(info);
                        }
                    }
                    else if (userInitiated)
                    {
                        this.BeginInvoke(new Action(() =>
                            MessageBox.Show(
                                "You are already running the latest version of Denon BT WinVol (v" + AutoUpdater.GetCurrentVersion().ToString(3) + ").",
                                "Denon BT WinVol — Up to Date",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Information)));
                    }
                }
                catch (Exception ex)
                {
                    AddLog("UPDATE", null, "Update check error: " + ex.Message);
                }
            });
        }

        private void UpdateTrayUpdateItem(UpdateInfo info)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke(new Action(() => UpdateTrayUpdateItem(info))); } catch { }
                return;
            }
            if (_miUpdate != null && info != null)
            {
                _miUpdate.Text = "⬆ Install Update (" + info.TagName + ")";
                _miUpdate.ForeColor = Color.FromArgb(70, 230, 255);
            }
        }

        private void ShowTrayUpdateBalloon(UpdateInfo info)
        {
            if (this.IsDisposed || _trayIcon == null || info == null) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke(new Action(() => ShowTrayUpdateBalloon(info))); } catch { }
                return;
            }
            try
            {
                _lastBalloonWasUpdate = true;
                _trayIcon.ShowBalloonTip(
                    7000,
                    "Denon BT WinVol " + info.TagName + " Available",
                    "Click here to download, verify, and install the latest release.",
                    ToolTipIcon.Info);
            }
            catch { }
        }

        private void PromptAndInstallUpdate(UpdateInfo info)
        {
            if (info == null || _updateDownloadBusy) return;
            DialogResult ans = MessageBox.Show(
                string.Format(
                    "Denon BT WinVol {0} is available (current: v{1}).\n\nDownload, verify SHA-256 checksum, and install now?\nYour settings and receiver configuration will be preserved.",
                    info.TagName, AutoUpdater.GetCurrentVersion().ToString(3)),
                "Denon BT WinVol — Update Available",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);

            if (ans != DialogResult.Yes) return;

            _updateDownloadBusy = true;
            if (_miUpdate != null) _miUpdate.Text = "Downloading " + info.TagName + "...";

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var res = AutoUpdater.DownloadAndLaunchInstallerAsync(info).GetAwaiter().GetResult();
                    AddLog("UPDATE", null, res.message);
                    if (!res.ok)
                    {
                        this.BeginInvoke(new Action(() =>
                        {
                            if (_miUpdate != null) _miUpdate.Text = "⬆ Install Update (" + info.TagName + ")";
                            MessageBox.Show(res.message, "Denon BT WinVol — Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }));
                    }
                }
                finally
                {
                    _updateDownloadBusy = false;
                }
            });
        }

        private void TriggerElevatedEdidRepair()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                AddLog("GUARD", null, "Launching elevated 5.1 Audio EDID repair...");
                bool ok = AudioGuardian.LaunchElevatedEdidRepair();
                AddLog("GUARD", null, ok ? "Elevated EDID repair completed." : "Elevated EDID repair cancelled or failed.");
                RunAudioHealthCheckAsync(1200, "Post-Repair");
            });
        }

        private void CancelPendingWakeRestore()
        {
            Interlocked.Increment(ref _wakeRestoreToken);
        }

        /// <summary>
        /// Gentle, non-aggressive post-wake ARC recovery:
        /// Checks briefly after monitor wake (2.5s, 6s, 10.5s). ONLY if the TV's ARC signal pushed the Denon
        /// to TV AUDIO (0x57) while the user was previously on another input (e.g. GAME), it restores that input.
        /// Cancels immediately if the user manually selects any input or profile. Never touches Windows audio.
        /// </summary>
        private void StartGentlePostWakeArcRestore(int desiredSrc)
        {
            int token = Interlocked.Increment(ref _wakeRestoreToken);
            string desiredName = _knownSources.ContainsKey(desiredSrc) ? _knownSources[desiredSrc] : string.Format("0x{0:X2}", desiredSrc);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                int[] checkDelaysMs = new int[] { 2500, 3500, 4500 };
                foreach (int delay in checkDelaysMs)
                {
                    Thread.Sleep(delay);
                    if (_stopRequested || Volatile.Read(ref _wakeRestoreToken) != token) return;

                    if (!_connected || _sock == new IntPtr(-1))
                    {
                        if (!ConnectSync()) continue;
                    }

                    _srcEvent.Reset();
                    SendRawDirect(MakePkt(0x00, 0x0B, new byte[] { 0x00 }));
                    _srcEvent.WaitOne(500);

                    if (_stopRequested || Volatile.Read(ref _wakeRestoreToken) != token) return;

                    if (_activeSourceCode == SOURCE_TV_AUDIO)
                    {
                        AddLog("WAKE", null, "ARC switched receiver to TV AUDIO after display wake — restoring " + desiredName);
                        SendRawDirect(MakePkt(0x00, 0x01, new byte[] { (byte)desiredSrc }));
                        Thread.Sleep(350);
                        PollReceiverStatusNow();
                    }
                }
            });
        }

        private void PromoteTrayIconInWin11()
        {
            try
            {
                string exePath = Environment.ProcessPath ?? "";
                using (RegistryKey baseKey = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings", true))
                {
                    if (baseKey == null) return;
                    foreach (string subName in baseKey.GetSubKeyNames())
                    {
                        using (RegistryKey sub = baseKey.OpenSubKey(subName, true))
                        {
                            if (sub == null) continue;
                            string path = sub.GetValue("ExecutablePath") as string;
                            if (!string.IsNullOrEmpty(path) &&
                                (string.Equals(path, exePath, StringComparison.OrdinalIgnoreCase) ||
                                 path.IndexOf("DenonBTWinVol", StringComparison.OrdinalIgnoreCase) >= 0))
                            {
                                sub.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private class Win11MenuColorTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Color.FromArgb(36, 36, 38);
            public override Color MenuBorder => Color.FromArgb(62, 62, 66);
            public override Color MenuItemBorder => Color.FromArgb(55, 55, 60);
            public override Color MenuItemSelected => Color.FromArgb(55, 55, 60);
            public override Color ImageMarginGradientBegin => Color.FromArgb(36, 36, 38);
            public override Color ImageMarginGradientMiddle => Color.FromArgb(36, 36, 38);
            public override Color ImageMarginGradientEnd => Color.FromArgb(36, 36, 38);
            public override Color SeparatorDark => Color.FromArgb(60, 60, 64);
            public override Color SeparatorLight => Color.FromArgb(60, 60, 64);
        }

        private void BuildSystemTray()
        {
            _trayMenu = new ContextMenuStrip
            {
                Renderer = new ToolStripProfessionalRenderer(new Win11MenuColorTable()),
                BackColor = Color.FromArgb(36, 36, 38),
                ForeColor = Color.FromArgb(245, 245, 247),
                Font = new Font("Segoe UI", 10.5F, FontStyle.Regular),
                ShowImageMargin = true
            };

            RebuildTrayMenuItems();

            _trayIcon = new NotifyIcon
            {
                Icon = NativeMethods.LoadAppIcon(SystemInformation.SmallIconSize.Width),
                Text = "Denon BT WinVol",
                ContextMenuStrip = _trayMenu,
                Visible = true
            };

            _trayIcon.BalloonTipClicked += (s, e) =>
            {
                if (_lastBalloonWasUpdate && _pendingUpdate != null)
                {
                    PromptAndInstallUpdate(_pendingUpdate);
                }
                else if (_edidRepairNeeded)
                {
                    TriggerElevatedEdidRepair();
                }
            };

            _trayIcon.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    long elapsedMs = (DateTime.UtcNow.Ticks - _lastFlyoutDeactivateTicks) / TimeSpan.TicksPerMillisecond;
                    if (_knobPopup.Visible || elapsedMs < 220)
                    {
                        _knobPopup.Hide();
                    }
                    else
                    {
                        ShowMiniKnobFlyout();
                    }
                }
            };

            ThreadPool.QueueUserWorkItem(_ =>
            {
                Thread.Sleep(500);
                PromoteTrayIconInWin11();
            });
        }

        private void RebuildTrayMenuItems()
        {
            _trayMenu.Items.Clear();

            var miKnob = new ToolStripMenuItem("Master Volume Knob") { Font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold) };
            miKnob.Click += (s, e) => ShowMiniKnobFlyout();

            var miFull = new ToolStripMenuItem("Open Full Denon App") { Font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold) };
            miFull.Click += (s, e) => ShowFullApp();

            _trayMenu.Items.Add(miKnob);
            _trayMenu.Items.Add(miFull);
            _trayMenu.Items.Add(new ToolStripSeparator());

            bool addedProfile = false;
            foreach (var prof in _config.AudioProfiles)
            {
                if (!prof.ShowInTray) continue;
                var captured = prof;
                var mi = new ToolStripMenuItem("Audio: " + captured.Name);
                mi.Click += (s, e) => SwitchProfile(captured);
                _trayMenu.Items.Add(mi);
                addedProfile = true;
            }
            if (addedProfile) _trayMenu.Items.Add(new ToolStripSeparator());

            _miWakeRestore = new ToolStripMenuItem("Restore Input on Wake (ARC)")
            {
                Checked = _config.RestoreInputAfterDisplayWake,
                CheckOnClick = true
            };
            _miWakeRestore.CheckedChanged += (s, e) =>
            {
                _config.RestoreInputAfterDisplayWake = _miWakeRestore.Checked;
                _config.Save();
            };

            _miAudioGuard = new ToolStripMenuItem(_edidRepairNeeded
                ? "⚠ Repair 5.1 Audio EDID Needed (Admin)"
                : "Verify / Repair 5.1 Audio EDID (Admin)")
            {
                ForeColor = _edidRepairNeeded ? Color.FromArgb(255, 200, 80) : Color.FromArgb(245, 245, 247)
            };
            _miAudioGuard.Click += (s, e) => TriggerElevatedEdidRepair();

            _miUpdate = new ToolStripMenuItem(_pendingUpdate != null
                ? "⬆ Install Update (" + _pendingUpdate.TagName + ")"
                : "Check for Updates...")
            {
                ForeColor = _pendingUpdate != null ? Color.FromArgb(70, 230, 255) : Color.FromArgb(245, 245, 247)
            };
            _miUpdate.Click += (s, e) =>
            {
                if (_pendingUpdate != null) PromptAndInstallUpdate(_pendingUpdate);
                else CheckForUpdatesInBackground(true);
            };

            var miSettings = new ToolStripMenuItem("Settings...");
            miSettings.Click += (s, e) => OpenSettingsDialog();

            var miShell = new ToolStripMenuItem("Diagnostic Packet Shell");
            miShell.Click += (s, e) => ToggleLogPopup();

            var miExit = new ToolStripMenuItem("Exit");
            miExit.Click += (s, e) => ExitApplication();

            _trayMenu.Items.Add(_miWakeRestore);
            _trayMenu.Items.Add(_miAudioGuard);
            _trayMenu.Items.Add(_miUpdate);
            _trayMenu.Items.Add(miSettings);
            _trayMenu.Items.Add(miShell);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(miExit);
        }

        private void OpenSettingsDialog()
        {
            string oldMac = _config.ReceiverMac;
            uint oldCh = _config.RfcommChannel;

            using (var dlg = new SettingsForm(_config, _dpiScale))
            {
                DialogResult res = this.Visible ? dlg.ShowDialog(this) : dlg.ShowDialog();
                if (res == DialogResult.OK)
                {
                    RebuildTrayMenuItems();
                    RebuildAudioRouteBar();
                    if (!string.Equals(oldMac, _config.ReceiverMac, StringComparison.OrdinalIgnoreCase) || oldCh != _config.RfcommChannel)
                    {
                        Disconnect();
                        ConnectAsync();
                    }
                }
            }
        }

        private void BuildMiniKnobFlyout()
        {
            _knobPopup = new Form
            {
                Text = "",
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                Size = new Size(S(244), S(264)),
                BackColor = Color.FromArgb(32, 32, 34),
                ForeColor = Color.White,
                TopMost = true,
                ShowInTaskbar = false,
                KeyPreview = true
            };

            _knobPopup.HandleCreated += (s, e) => NativeMethods.ApplyWin11WindowStyle(_knobPopup.Handle, true);

            _knobPopup.Deactivate += (s, e) =>
            {
                _lastFlyoutDeactivateTicks = DateTime.UtcNow.Ticks;
                _knobPopup.Hide();
            };

            _knobPopup.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) _knobPopup.Hide();
            };

            _miniKnob = new RotaryVolumeKnob
            {
                Dock = DockStyle.Fill,
                TopCaption = "DENON  •  SYNCING",
                BottomCaption = "WAITING FOR AVR BT..."
            };
            _miniKnob.VolumeChangedByUser += OnUserVolumeKnobChanged;

            _knobPopup.Controls.Add(_miniKnob);
        }

        private void OnUserVolumeKnobChanged(double targetVal)
        {
            if (targetVal < 0)
            {
                ExecuteSmartAction("Sync Volume", () => PollReceiverStatusNow(), false);
            }
            else if (targetVal <= 0.05)
            {
                ExecuteSmartAction("Volume 0.0 (Mute)", () =>
                {
                    SendRawDirect(MakePkt(0x07, 0x1D, new byte[] { 0x01 }));
                    SetTargetVolumeDirect(0.0);
                }, true);
            }
            else
            {
                ExecuteSmartAction("Volume -> " + targetVal.ToString("F1"), () =>
                {
                    if (_muted) SendRawDirect(MakePkt(0x07, 0x1D, new byte[] { 0x00 }));
                    SetTargetVolumeDirect(targetVal);
                }, false);
            }
        }

        private void ShowMiniKnobFlyout()
        {
            if (_knobPopup == null || _knobPopup.IsDisposed) return;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = wa.Right - _knobPopup.Width - S(12);
            int y = wa.Bottom - _knobPopup.Height - S(10);
            _knobPopup.Location = new Point(x, y);
            if (!_knobPopup.Visible) _knobPopup.Show();
            NativeMethods.ApplyWin11WindowStyle(_knobPopup.Handle, true);
            _knobPopup.BringToFront();
            _knobPopup.Activate();
            ThreadPool.QueueUserWorkItem(_ => PollReceiverStatusNow());
        }

        private void ShowFullApp()
        {
            if (_knobPopup != null && _knobPopup.Visible) _knobPopup.Hide();
            _allowMainFormVisible = true;
            this.ShowInTaskbar = true;
            this.Show();
            if (this.WindowState == FormWindowState.Minimized) this.WindowState = FormWindowState.Normal;
            NativeMethods.ApplyWin11WindowStyle(this.Handle, false);
            this.BringToFront();
            this.Activate();
            ThreadPool.QueueUserWorkItem(_ => PollReceiverStatusNow());
        }

        private void HideFullAppToTray()
        {
            if (_logPopup != null && _logPopup.Visible) _logPopup.Hide();
            _allowMainFormVisible = false;
            this.Hide();
            this.ShowInTaskbar = false;
        }

        private void ExitApplication()
        {
            _realExitRequested = true;
            CancelPendingWakeRestore();
            UnregisterDisplayPowerNotifications();
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            if (_audioGuardTimer != null)
            {
                _audioGuardTimer.Stop();
                _audioGuardTimer.Dispose();
                _audioGuardTimer = null;
            }
            if (_updateCheckTimer != null)
            {
                _updateCheckTimer.Stop();
                _updateCheckTimer.Dispose();
                _updateCheckTimer = null;
            }
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            if (_knobPopup != null && !_knobPopup.IsDisposed) _knobPopup.Close();
            Disconnect();
            Application.Exit();
        }

        private void BuildUI()
        {
            Panel vfdWrap = new Panel
            {
                Dock = DockStyle.Top,
                Height = S(104),
                Padding = new Padding(S(12), S(10), S(12), S(4)),
                BackColor = Color.FromArgb(28, 28, 30)
            };
            _vfd = new VfdDisplayPanel { Dock = DockStyle.Fill };
            vfdWrap.Controls.Add(_vfd);

            _routeBar = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = S(42),
                RowCount = 1,
                Padding = new Padding(S(10), S(2), S(10), S(4)),
                BackColor = Color.FromArgb(28, 28, 30)
            };
            RebuildAudioRouteBar();

            TableLayoutPanel body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(S(10), S(2), S(10), S(10)),
                BackColor = Color.FromArgb(28, 28, 30)
            };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(256)));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            Panel cardKnob = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(35, 35, 38),
                Padding = new Padding(S(4)),
                Margin = new Padding(S(2), S(2), S(6), S(2))
            };
            _knob = new RotaryVolumeKnob
            {
                Dock = DockStyle.Fill,
                TopCaption = "MASTER VOLUME",
                BottomCaption = "SYNCING AVR..."
            };
            _knob.VolumeChangedByUser += OnUserVolumeKnobChanged;
            cardKnob.Controls.Add(_knob);

            TableLayoutPanel rightStack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Margin = new Padding(0)
            };
            rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 42F));
            rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 42F));
            rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 16F));

            // Row 0: Input Sources (5x2)
            Panel cardInputs = CreateWin11Card("INPUT SOURCE");
            TableLayoutPanel srcGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 2 };
            for (int c = 0; c < 5; c++) srcGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            srcGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            srcGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));

            for (int i = 0; i < _sourceOrder.Length; i++)
            {
                int code = _sourceOrder[i].Key;
                string label = _sourceOrder[i].Value;
                Button btn = CreateWin11Btn(label, Color.FromArgb(45, 45, 48), Color.FromArgb(235, 235, 240), null);
                int capturedCode = code;
                string capturedLabel = label;
                btn.Click += (s, e) =>
                {
                    CancelPendingWakeRestore();
                    ExecuteSmartAction("Input -> " + capturedLabel, () =>
                    {
                        _volTargetRaw = -1;
                        SendRawDirect(MakePkt(0x00, 0x01, new byte[] { (byte)capturedCode }));
                        Thread.Sleep(240);
                        PollReceiverStatusNow();
                    }, false);
                };
                srcGrid.Controls.Add(btn, i % 5, i / 5);
                _srcButtons[code] = btn;
            }
            cardInputs.Controls.Add(srcGrid);
            cardInputs.Controls.SetChildIndex(srcGrid, 0);

            // Row 1: Surround Modes & Power (5x2)
            Panel cardModes = CreateWin11Card("SOUND MODE & POWER");
            TableLayoutPanel modeGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 2 };
            for (int c = 0; c < 5; c++) modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            modeGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            modeGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));

            for (int i = 0; i < _soundModes.Length; i++)
            {
                string modeName = _soundModes[i];
                string shortLbl = modeName.Replace("Dolby ", "").Replace(" Cinema", "");
                Button bMode = CreateWin11Btn(shortLbl, Color.FromArgb(45, 45, 48), Color.FromArgb(235, 235, 240), null);
                string capturedMode = modeName;
                bMode.Click += (s, e) => SelectSoundModeByName(capturedMode);
                modeGrid.Controls.Add(bMode, i % 5, i / 5);
                _modeButtons[modeName] = bMode;
            }

            Button btnPwrOn = CreateWin11Btn("Power On", Color.FromArgb(28, 56, 44), Color.FromArgb(130, 245, 190), (s, e) =>
                ExecuteSmartAction("Power ON", () =>
                {
                    SendRawDirect(MakePkt(0x00, 0x0A, new byte[] { 1 }));
                    Thread.Sleep(600);
                    PollReceiverStatusNow();
                }, false));
            modeGrid.Controls.Add(btnPwrOn, 3, 1);

            Button btnStandby = CreateWin11Btn("Standby", Color.FromArgb(62, 30, 32), Color.FromArgb(255, 145, 145), (s, e) =>
                ExecuteSmartAction("Standby", () => SendRawDirect(MakePkt(0x00, 0x0A, new byte[] { 0 }))));
            modeGrid.Controls.Add(btnStandby, 4, 1);

            cardModes.Controls.Add(modeGrid);
            cardModes.Controls.SetChildIndex(modeGrid, 0);

            // Row 2: Slim Single-Line Tuner Bar
            Panel cardTuner = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(35, 35, 38),
                Margin = new Padding(S(2)),
                Padding = new Padding(S(6), S(4), S(6), S(4))
            };
            TableLayoutPanel tunerRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1 };
            tunerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 21F));
            tunerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 21F));
            tunerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16F));
            tunerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16F));
            tunerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 11F));
            tunerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15F));

            tunerRow.Controls.Add(CreateWin11Btn("◀ Preset", Color.FromArgb(45, 45, 48), Color.White, (s, e) => CycleTunerPreset(-1)), 0, 0);
            tunerRow.Controls.Add(CreateWin11Btn("Preset ▶", Color.FromArgb(45, 45, 48), Color.White, (s, e) => CycleTunerPreset(+1)), 1, 0);
            tunerRow.Controls.Add(CreateWin11Btn("Tune -", Color.FromArgb(45, 45, 48), Color.White, (s, e) => StepTunerFrequency(-1)), 2, 0);
            tunerRow.Controls.Add(CreateWin11Btn("Tune +", Color.FromArgb(45, 45, 48), Color.White, (s, e) => StepTunerFrequency(+1)), 3, 0);

            Label lblFreq = new Label
            {
                Text = "Freq:",
                Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(170, 175, 185),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight
            };
            tunerRow.Controls.Add(lblFreq, 4, 0);

            _txtTunerFreq = new TextBox
            {
                Text = "98.7",
                Font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold),
                BackColor = Color.FromArgb(24, 24, 26),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Dock = DockStyle.Fill,
                TextAlign = HorizontalAlignment.Center,
                Margin = new Padding(S(3), S(4), S(2), S(4))
            };
            _txtTunerFreq.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    string txt = _txtTunerFreq.Text.Trim();
                    if (int.TryParse(txt, out int ch) && ch >= 1 && ch <= 56)
                        JumpToTunerPreset(ch);
                    else
                        TuneToDirectFrequency(txt);
                }
            };
            tunerRow.Controls.Add(_txtTunerFreq, 5, 0);
            cardTuner.Controls.Add(tunerRow);

            rightStack.Controls.Add(cardInputs, 0, 0);
            rightStack.Controls.Add(cardModes, 0, 1);
            rightStack.Controls.Add(cardTuner, 0, 2);

            body.Controls.Add(cardKnob, 0, 0);
            body.Controls.Add(rightStack, 1, 0);

            this.Controls.Add(body);
            this.Controls.Add(_routeBar);
            this.Controls.Add(vfdWrap);
        }

        private void RebuildAudioRouteBar()
        {
            if (_routeBar == null) return;
            _routeBar.SuspendLayout();
            _routeBar.Controls.Clear();
            _routeBar.ColumnStyles.Clear();

            int profCount = Math.Min(4, _config.AudioProfiles.Count);
            _routeBar.ColumnCount = profCount + 1;

            float pct = profCount > 0 ? (100F / profCount) : 100F;
            for (int i = 0; i < profCount; i++)
            {
                _routeBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, pct));
                var captured = _config.AudioProfiles[i];
                _routeBar.Controls.Add(
                    CreateWin11Btn(captured.Name, Color.FromArgb(40, 44, 52), Color.White, (s, e) => SwitchProfile(captured)),
                    i, 0);
            }

            _routeBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(92)));
            _routeBar.Controls.Add(
                CreateWin11Btn("Settings", Color.FromArgb(36, 40, 48), Color.FromArgb(140, 215, 240), (s, e) => OpenSettingsDialog()),
                profCount, 0);

            _routeBar.ResumeLayout();
        }

        private Panel CreateWin11Card(string title)
        {
            Panel p = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(35, 35, 38),
                Padding = new Padding(S(8), S(4), S(8), S(6)),
                Margin = new Padding(S(2))
            };
            Label lbl = new Label
            {
                Text = title,
                Font = new Font("Segoe UI Semibold", 8.2F, FontStyle.Bold),
                ForeColor = Color.FromArgb(150, 156, 166),
                Dock = DockStyle.Top,
                Height = S(18)
            };
            p.Controls.Add(lbl);
            return p;
        }

        private Button CreateWin11Btn(string text, Color bg, Color fg, EventHandler onClick)
        {
            Button b = new Button
            {
                Text = text,
                BackColor = bg,
                ForeColor = fg,
                Dock = DockStyle.Fill,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
                Margin = new Padding(S(2)),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(58, 58, 64);
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(62, 66, 74);
            if (onClick != null) b.Click += onClick;
            return b;
        }

        private void BuildPopoutLogWindow()
        {
            _logPopup = new Form
            {
                Text = "Denon BT WinVol — Diagnostic Packet Shell",
                Size = new Size(S(640), S(420)),
                StartPosition = FormStartPosition.CenterScreen,
                BackColor = Color.FromArgb(24, 24, 26),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.0F, FontStyle.Regular),
                Icon = NativeMethods.LoadAppIcon()
            };
            _logPopup.HandleCreated += (s, e) => NativeMethods.ApplyWin11WindowStyle(_logPopup.Handle, false);
            _logPopup.FormClosing += (s, e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    _logPopup.Hide();
                }
            };

            Panel cliBottom = new Panel { Dock = DockStyle.Bottom, Height = S(38), Padding = new Padding(S(6)), BackColor = Color.FromArgb(32, 32, 36) };
            Button btnSendCli = new Button
            {
                Text = "Send",
                Dock = DockStyle.Right,
                Width = S(70),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(0, 120, 212),
                ForeColor = Color.White
            };
            btnSendCli.Click += (s, e) => SubmitCli();
            _txtCli = new TextBox { Dock = DockStyle.Fill, Font = new Font("Consolas", 11F), BackColor = Color.FromArgb(18, 18, 20), ForeColor = Color.White };
            _txtCli.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SubmitCli(); } };
            cliBottom.Controls.Add(_txtCli);
            cliBottom.Controls.Add(btnSendCli);

            _rtbLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(18, 18, 20),
                ForeColor = Color.FromArgb(220, 225, 230),
                Font = new Font("Consolas", 9.5F),
                ReadOnly = true,
                BorderStyle = BorderStyle.None
            };

            _logPopup.Controls.Add(_rtbLog);
            _logPopup.Controls.Add(cliBottom);
        }

        private void ToggleLogPopup()
        {
            if (_logPopup.Visible) _logPopup.Hide();
            else _logPopup.Show();
        }

        private void CycleTunerPreset(int dir)
        {
            CancelPendingWakeRestore();
            ExecuteSmartAction(dir > 0 ? "Next Tuner Preset" : "Prev Tuner Preset", () =>
            {
                byte cat = EnsureTunerActive();
                byte typ = (byte)(dir > 0 ? 0x07 : 0x08);
                SendRawDirect(MakePkt(cat, typ, new byte[] { 0x00 }));
            }, true);
        }

        private void JumpToTunerPreset(int presetNum)
        {
            CancelPendingWakeRestore();
            ExecuteSmartAction("Tuner Preset CH " + presetNum, () =>
            {
                byte cat = EnsureTunerActive();
                SendRawDirect(MakePkt(cat, 0x38, new byte[] { (byte)presetNum }));
            }, true);
        }

        private void StepTunerFrequency(int dir)
        {
            CancelPendingWakeRestore();
            ExecuteSmartAction(dir > 0 ? "Tune Frequency +" : "Tune Frequency -", () =>
            {
                byte cat = EnsureTunerActive();
                byte typ = (byte)(dir > 0 ? 0x05 : 0x06);
                SendRawDirect(MakePkt(cat, typ));
            }, true);
        }

        private void TuneToDirectFrequency(string input)
        {
            if (string.IsNullOrEmpty(input)) return;
            CancelPendingWakeRestore();
            string cleaned = input.ToLowerInvariant().Replace("mhz", "").Replace("khz", "").Trim();
            if (!double.TryParse(cleaned, out double val)) return;

            if (val >= 520 && val <= 1710)
            {
                int targetKhz = ((int)Math.Round(val / 10.0)) * 10;
                ExecuteSmartAction("Tune AM " + targetKhz + " kHz", () =>
                {
                    if (_activeSourceCode != 0x82)
                    {
                        SendRawDirect(MakePkt(0x00, 0x01, new byte[] { 0x82 }));
                        Thread.Sleep(300);
                    }
                    _tunerEvent.Reset();
                    SendRawDirect(MakePkt(0x82, 0x31));
                    _tunerEvent.WaitOne(250);

                    for (int step = 0; step < 120; step++)
                    {
                        int diff = targetKhz - _amFreqKhz;
                        if (Math.Abs(diff) < 5) break;
                        byte typ = (byte)(diff > 0 ? 0x05 : 0x06);
                        _tunerEvent.Reset();
                        SendRawDirect(MakePkt(0x82, typ));
                        _tunerEvent.WaitOne(160);
                    }
                }, true);
            }
            else if (val >= 87.5 && val <= 108.0)
            {
                int stepsFrom875 = (int)Math.Round((val - 87.5) / 0.2);
                int targetKhz = 87500 + stepsFrom875 * 200;
                ExecuteSmartAction(string.Format("Tune FM {0:F2} MHz", targetKhz / 1000.0), () =>
                {
                    if (_activeSourceCode != 0x81)
                    {
                        SendRawDirect(MakePkt(0x00, 0x01, new byte[] { 0x81 }));
                        Thread.Sleep(300);
                    }
                    _tunerEvent.Reset();
                    SendRawDirect(MakePkt(0x81, 0x31));
                    _tunerEvent.WaitOne(250);

                    int curDiff = Math.Abs(targetKhz - _fmFreqKhz);
                    if (Math.Abs(targetKhz - 87500) + 400 < curDiff)
                    {
                        _tunerEvent.Reset();
                        SendRawDirect(MakePkt(0x81, 0x38, new byte[] { 0x00 }));
                        _tunerEvent.WaitOne(220);
                    }

                    for (int step = 0; step < 105; step++)
                    {
                        int diff = targetKhz - _fmFreqKhz;
                        if (Math.Abs(diff) <= 50) break;
                        byte typ = (byte)(diff > 0 ? 0x05 : 0x06);
                        _tunerEvent.Reset();
                        SendRawDirect(MakePkt(0x81, typ));
                        _tunerEvent.WaitOne(140);
                    }
                }, true);
            }
        }

        private byte EnsureTunerActive()
        {
            if (_activeSourceCode == 0x81 || _activeSourceCode == 0x82) return (byte)_activeSourceCode;
            SendRawDirect(MakePkt(0x00, 0x01, new byte[] { 0x81 }));
            Thread.Sleep(280);
            return 0x81;
        }

        private void ExecuteSmartAction(string actionName, Action actionBody, bool pollAfter = true)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (!_connected || _sock == new IntPtr(-1))
                    {
                        if (!ConnectSync()) return;
                    }
                    actionBody();
                    if (pollAfter)
                    {
                        Thread.Sleep(150);
                        PollReceiverStatusNow();
                    }
                }
                catch (Exception ex)
                {
                    UpdateConnStatus("OFFLINE", false);
                    AddLog("ERROR", null, string.Format("[{0}] Error: {1}", actionName, ex.Message));
                }
            });
        }

        private void PollReceiverStatusNow()
        {
            if (!_connected || _sock == new IntPtr(-1)) return;
            SendRawDirect(MakePkt(0x00, 0x0B, new byte[] { 0x00 }));
            SendRawDirect(MakePkt(0x00, 0x06));
            if (_activeSourceCode == 0x81 || _activeSourceCode == 0x82)
            {
                SendRawDirect(MakePkt((byte)_activeSourceCode, 0x31));
            }
        }

        private bool SyncKnownStateFromAvr(bool forceProbeIfSilent)
        {
            _volEvent.Reset();
            SendRawDirect(MakePkt(0x00, 0x04));
            PollReceiverStatusNow();

            if (_volEvent.WaitOne(450) && _volCurrentRaw >= 0)
            {
                UpdateVfdUI();
                return true;
            }

            if (forceProbeIfSilent && _volCurrentRaw < 0)
            {
                _volEvent.Reset();
                SendRawDirect(MakePkt(0x00, 0x06));
                if (_volEvent.WaitOne(400) && _volCurrentRaw >= 0)
                {
                    UpdateVfdUI();
                    return true;
                }
            }

            UpdateVfdUI();
            return _volCurrentRaw >= 0;
        }

        private void PeriodicStatusPollLoop()
        {
            while (!_stopRequested && _connected)
            {
                Thread.Sleep(IDLE_POLL_INTERVAL_MS);
                if (_stopRequested || !_connected || _sock == new IntPtr(-1)) break;
                if (_volTargetRaw >= 0 || _targetSoundMode != null) continue;

                try { PollReceiverStatusNow(); }
                catch { }
            }
        }

        private void SelectSoundModeByName(string targetMode)
        {
            ExecuteSmartAction("Sound Mode -> " + targetMode, () =>
            {
                if (string.Equals(_currentSoundMode, targetMode, StringComparison.OrdinalIgnoreCase)) return;

                _targetSoundMode = targetMode;
                if (string.Equals(targetMode, "Direct", StringComparison.OrdinalIgnoreCase))
                {
                    _modeEvent.Reset();
                    SendRawDirect(MakePkt(0x07, 0x20, new byte[] { 0x52 }));
                    if (_modeEvent.WaitOne(420) && string.Equals(_currentSoundMode, "Direct", StringComparison.OrdinalIgnoreCase))
                    {
                        _targetSoundMode = null;
                        PollReceiverStatusNow();
                        return;
                    }
                }

                string startMode = _currentSoundMode;
                for (int step = 0; step < 12; step++)
                {
                    if (_targetSoundMode != targetMode) return;
                    if (string.Equals(_currentSoundMode, targetMode, StringComparison.OrdinalIgnoreCase))
                    {
                        _targetSoundMode = null;
                        PollReceiverStatusNow();
                        return;
                    }

                    _modeEvent.Reset();
                    if (!SendRawDirect(MakePkt(0x07, 0x1E, new byte[] { 0x00 }))) break;
                    _modeEvent.WaitOne(480);

                    if (string.Equals(_currentSoundMode, targetMode, StringComparison.OrdinalIgnoreCase))
                    {
                        _targetSoundMode = null;
                        PollReceiverStatusNow();
                        return;
                    }

                    if (step >= 2 && !string.IsNullOrEmpty(startMode) && string.Equals(_currentSoundMode, startMode, StringComparison.OrdinalIgnoreCase))
                        break;
                }
                _targetSoundMode = null;
                PollReceiverStatusNow();
            }, false);
        }

        public static byte[] MakePkt(byte cat, byte typ, byte[] payload = null)
        {
            if (payload == null) payload = Array.Empty<byte>();
            int len = payload.Length;
            int sum = len;
            for (int i = 0; i < len; i++) sum += payload[i];
            byte chk = (byte)((-sum) & 0xFF);
            byte[] pkt = new byte[6 + len];
            pkt[0] = 0x41;
            pkt[1] = 0x54;
            pkt[2] = cat;
            pkt[3] = typ;
            pkt[4] = (byte)len;
            if (len > 0) Buffer.BlockCopy(payload, 0, pkt, 5, len);
            pkt[5 + len] = chk;
            return pkt;
        }

        private string DecodePacketMeaning(byte[] pkt)
        {
            if (pkt == null || pkt.Length < 6 || pkt[0] != 0x41 || pkt[1] != 0x54) return "Raw bytes";
            byte cat = pkt[2], typ = pkt[3], len = pkt[4];
            StringBuilder sbAscii = new StringBuilder();
            for (int i = 5; i < pkt.Length - 1; i++)
            {
                if (pkt[i] >= 32 && pkt[i] < 127) sbAscii.Append((char)pkt[i]);
            }
            string ascii = sbAscii.ToString().Trim();

            if (cat == 0x00 && typ == 0x01 && len == 1)
            {
                int s = pkt[5];
                return string.Format("Select Input -> 0x{0:X2} ({1})", s, _knownSources.ContainsKey(s) ? _knownSources[s] : "?");
            }
            if (cat == 0x00 && typ == 0x0B && len == 1)
            {
                int s = pkt[5];
                return string.Format("Active Input = 0x{0:X2} ({1})", s, _knownSources.ContainsKey(s) ? _knownSources[s] : "?");
            }
            if (typ == 0x02 && len >= 2 && pkt[5] == 0xC5)
            {
                int raw = pkt[6];
                return string.Format("Volume = {0:F1} (raw={1})", raw / 2.0, raw);
            }
            if (typ == 0x1D && len == 1) return "Mute " + (pkt[5] == 1 ? "ON" : "OFF");
            if (typ == 0x1E && ascii.Length > 0) return string.Format("Sound Mode = \"{0}\"", ascii);

            return string.Format("AT 0x{0:X2} 0x{1:X2} len={2} {3}", cat, typ, len, ascii.Length > 0 ? "\"" + ascii + "\"" : "");
        }

        private void AddLog(string dir, byte[] pkt, string text = "")
        {
            if (this.IsDisposed || _rtbLog == null || _rtbLog.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke(new Action(() => AddLog(dir, pkt, text))); } catch { }
                return;
            }

            string ts = DateTime.Now.ToString("HH:mm:ss.fff");
            _rtbLog.SelectionStart = _rtbLog.TextLength;
            _rtbLog.SelectionColor = Color.FromArgb(120, 128, 140);
            _rtbLog.AppendText(ts + " " + dir.PadRight(6));

            if (pkt != null)
            {
                StringBuilder hex = new StringBuilder();
                for (int i = 0; i < pkt.Length; i++) hex.AppendFormat("{0:x2} ", pkt[i]);
                _rtbLog.SelectionColor = Color.White;
                _rtbLog.AppendText(hex.ToString() + " [" + DecodePacketMeaning(pkt) + "]\n");
            }
            else
            {
                _rtbLog.SelectionColor = Color.FromArgb(200, 205, 215);
                _rtbLog.AppendText(text + "\n");
            }
            _rtbLog.ScrollToCaret();
        }

        private void ConnectAsync()
        {
            ThreadPool.QueueUserWorkItem(_ => ConnectSync());
        }

        private bool ConnectSync()
        {
            lock (_connectLock)
            {
                if (_connected && _sock != new IntPtr(-1)) return true;
                _stopRequested = false;
                _volTargetRaw = -1;

                if (!BluetoothDiscovery.TryParseMac(_config.ReceiverMac, out ulong btAddr) || btAddr == 0)
                {
                    var auto = BluetoothDiscovery.FindDefaultDenonReceiver();
                    if (auto != null)
                    {
                        _config.ReceiverName = auto.Name;
                        _config.ReceiverMac = auto.MacString;
                        _config.Save();
                        btAddr = auto.Address;
                    }
                    else
                    {
                        UpdateConnStatus("NO RECEIVER — OPEN SETTINGS", false);
                        AddLog("INFO", null, "No paired Denon Bluetooth receiver configured. Right-click tray -> Settings to select one.");
                        return false;
                    }
                }

                UpdateConnStatus("CONNECTING...", false);

                try
                {
                    IntPtr s = WinSock.socket(WinSock.AF_BTH, WinSock.SOCK_STREAM, WinSock.BTHPROTO_RFCOMM);
                    if (s == new IntPtr(-1)) throw new Exception("Bluetooth socket failed");

                    SOCKADDR_BTH addr = new SOCKADDR_BTH
                    {
                        addressFamily = WinSock.AF_BTH,
                        btAddr = btAddr,
                        serviceClassId = Guid.Empty,
                        port = _config.RfcommChannel > 0 ? _config.RfcommChannel : 2
                    };

                    int rc = WinSock.connect(s, ref addr, Marshal.SizeOf(typeof(SOCKADDR_BTH)));
                    if (rc != 0)
                    {
                        WinSock.closesocket(s);
                        throw new Exception("Bluetooth connect failed (" + _config.ReceiverMac + ")");
                    }

                    int rcvTimeout = 350;
                    WinSock.setsockopt(s, WinSock.SOL_SOCKET, WinSock.SO_RCVTIMEO, ref rcvTimeout, 4);

                    _sock = s;
                    _connected = true;
                    UpdateConnStatus("ONLINE", true);

                    new Thread(RecvLoop) { IsBackground = true }.Start();
                    new Thread(VolStepperLoop) { IsBackground = true }.Start();
                    new Thread(PeriodicStatusPollLoop) { IsBackground = true }.Start();

                    Thread.Sleep(450);
                    SyncKnownStateFromAvr(true);
                    SendRawDirect(MakePkt(0x81, 0x31));
                    return true;
                }
                catch (Exception ex)
                {
                    _connected = false;
                    UpdateConnStatus("OFFLINE", false);
                    AddLog("ERROR", null, ex.Message);
                    return false;
                }
            }
        }

        private void Disconnect()
        {
            _stopRequested = true;
            _volTargetRaw = -1;
            _targetSoundMode = null;
            _volEvent.Set();
            _modeEvent.Set();
            _tunerEvent.Set();
            _srcEvent.Set();
            _connected = false;
            if (_sock != new IntPtr(-1))
            {
                try { WinSock.closesocket(_sock); } catch { }
                _sock = new IntPtr(-1);
            }
            UpdateConnStatus("DISCONNECTED", false);
            UpdateVfdUI();
        }

        private void UpdateConnStatus(string txt, bool ok)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke(new Action(() => UpdateConnStatus(txt, ok))); } catch { }
                return;
            }
            _vfd.Connected = ok;
            _vfd.StatusMessage = txt;
            _vfd.Invalidate();
            if (!ok)
            {
                if (_miniKnob != null) _miniKnob.BottomCaption = "AVR " + txt;
                if (_knob != null) _knob.BottomCaption = "AVR " + txt;
            }
        }

        private bool SendRawDirect(byte[] data)
        {
            if (!_connected || _sock == new IntPtr(-1)) return false;
            lock (_sendLock)
            {
                int sent = WinSock.send(_sock, data, data.Length, 0);
                if (sent <= 0)
                {
                    Disconnect();
                    if (ConnectSync()) sent = WinSock.send(_sock, data, data.Length, 0);
                    if (sent <= 0) return false;
                }
                AddLog("SENT", data);
                return true;
            }
        }

        private void RecvLoop()
        {
            List<byte> buf = new List<byte>();
            byte[] chunk = new byte[256];
            while (!_stopRequested && _connected && _sock != new IntPtr(-1))
            {
                int n = WinSock.recv(_sock, chunk, chunk.Length, 0);
                if (n > 0)
                {
                    for (int i = 0; i < n; i++) buf.Add(chunk[i]);
                    while (buf.Count >= 6)
                    {
                        int idx = -1;
                        for (int i = 0; i < buf.Count - 1; i++)
                        {
                            if (buf[i] == 0x41 && buf[i + 1] == 0x54) { idx = i; break; }
                        }
                        if (idx == -1) { buf.Clear(); break; }
                        if (idx > 0) buf.RemoveRange(0, idx);
                        if (buf.Count < 5) break;
                        int payloadLen = buf[4];
                        int totalLen = 6 + payloadLen;
                        if (buf.Count < totalLen) break;
                        byte[] pkt = buf.GetRange(0, totalLen).ToArray();
                        buf.RemoveRange(0, totalLen);
                        HandlePacket(pkt);
                    }
                }
                else if (n == 0)
                {
                    break;
                }
                else
                {
                    int err = WinSock.WSAGetLastError();
                    if (err == 10060) continue;
                    break;
                }
            }
            if (_connected) Disconnect();
        }

        private void HandlePacket(byte[] pkt)
        {
            AddLog("RECV", pkt);
            byte cat = pkt[2], typ = pkt[3], len = pkt[4];
            StringBuilder sbAscii = new StringBuilder();
            for (int i = 5; i < pkt.Length - 1; i++)
            {
                if (pkt[i] >= 32 && pkt[i] < 127) sbAscii.Append((char)pkt[i]);
            }
            string ascii = sbAscii.ToString().Trim();

            if (cat == 0x00 && typ == 0x0B && len == 1)
            {
                int newSrc = pkt[5];
                bool changed = (_activeSourceCode != newSrc);
                _activeSourceCode = newSrc;
                _srcEvent.Set();
                UpdateVfdUI();
                if (changed)
                {
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        Thread.Sleep(150);
                        SendRawDirect(MakePkt(0x00, 0x06));
                        if (newSrc == 0x81 || newSrc == 0x82)
                            SendRawDirect(MakePkt((byte)newSrc, 0x31));
                    });
                }
            }
            else if (typ == 0x17 && len > 1 && ascii.Length > 0)
            {
                if (cat == 0x40 || cat == 0x07) _usbBtMeta = ascii;
                else if (_knownSources.ContainsKey(cat)) _knownSources[cat] = ascii;
                UpdateVfdUI();
            }
            else if (cat == 0x40 && typ == 0x16 && len >= 5 && ascii.Length > 0)
            {
                _usbBtTimer = ascii;
                UpdateVfdUI();
            }
            else if (typ == 0x02 && len >= 2 && pkt[5] == 0xC5)
            {
                _volCurrentRaw = pkt[6];
                _volEvent.Set();
                UpdateVfdUI();
            }
            else if (typ == 0x1D && len == 1)
            {
                _muted = (pkt[5] == 1);
                UpdateVfdUI();
            }
            else if (typ == 0x1E && len > 2 && ascii.Length > 0)
            {
                _currentSoundMode = ascii;
                _modeEvent.Set();
                UpdateVfdUI();
            }
            else if ((cat == 0x81 || cat == 0x82) && typ == 0x04 && len == 1)
            {
                _tunerStereo = (pkt[5] == 1);
                UpdateVfdUI();
            }
            else if ((cat == 0x81 || cat == 0x82) && typ == 0x31 && len >= 8)
            {
                int preset = pkt[5] == 1 ? pkt[6] : 0;
                string digits = Encoding.ASCII.GetString(pkt, 7, 6);
                if (int.TryParse(digits, out int khz))
                {
                    if (cat == 0x81) { _fmPreset = preset; _fmFreqKhz = khz; }
                    else { _amPreset = preset; _amFreqKhz = khz; }
                    _tunerEvent.Set();
                    UpdateVfdUI();
                }
            }
        }

        private string BuildBtReceiverSignalString()
        {
            if (!_connected) return "AVR OFFLINE";

            bool isTuner = (_activeSourceCode == 0x81 || _activeSourceCode == 0x82);
            bool isAm = (_activeSourceCode == 0x82);
            if (isTuner)
            {
                string carrier = isAm ? "AM TUNER" : (_tunerStereo ? "FM STEREO" : "FM MONO");
                int pr = isAm ? _amPreset : _fmPreset;
                string chStr = pr > 0 ? string.Format("CH {0:00}  •  ", pr) : "";
                string freqStr = isAm ? string.Format("{0} kHz", _amFreqKhz) : string.Format("{0:F2} MHz", _fmFreqKhz / 1000.0);
                return string.Format("{0}  •  {1}{2}", carrier, chStr, freqStr);
            }

            if ((_activeSourceCode == 0x40 || _activeSourceCode == 0x07) && (!string.IsNullOrEmpty(_usbBtMeta) || !string.IsNullOrEmpty(_usbBtTimer)))
            {
                string mode = string.IsNullOrEmpty(_currentSoundMode) ? "STEREO" : _currentSoundMode.ToUpperInvariant();
                string extra = !string.IsNullOrEmpty(_usbBtMeta) ? _usbBtMeta : _usbBtTimer;
                return string.Format("{0}  •  {1}", mode, extra);
            }

            string sm = (_currentSoundMode ?? "").Trim();
            if (string.IsNullOrEmpty(sm)) return "SYNCING AVR DECODER...";

            string chTag;
            if (sm.IndexOf("Multi Ch In", StringComparison.OrdinalIgnoreCase) >= 0) chTag = "5.1 CH PCM";
            else if (sm.IndexOf("Multi Ch Stereo", StringComparison.OrdinalIgnoreCase) >= 0) chTag = "5.1 CH";
            else if (sm.IndexOf("Dolby", StringComparison.OrdinalIgnoreCase) >= 0 || sm.IndexOf("DTS", StringComparison.OrdinalIgnoreCase) >= 0) chTag = "5.1 SURR";
            else if (sm.IndexOf("Stereo", StringComparison.OrdinalIgnoreCase) >= 0 || sm.IndexOf("Direct", StringComparison.OrdinalIgnoreCase) >= 0) chTag = "2.0 CH";
            else if (sm.IndexOf("Virtual", StringComparison.OrdinalIgnoreCase) >= 0) chTag = "VIRTUAL";
            else chTag = "AVR DSP";

            return string.Format("{0}  •  {1}", chTag, sm.ToUpperInvariant());
        }

        private void UpdateVfdUI()
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke(new Action(UpdateVfdUI)); } catch { }
                return;
            }

            string srcName = _activeSourceCode >= 0
                ? (_knownSources.ContainsKey(_activeSourceCode) ? _knownSources[_activeSourceCode] : string.Format("0x{0:X2}", _activeSourceCode))
                : "SYNCING";

            double vDisp = _volCurrentRaw >= 0 ? (_volCurrentRaw / 2.0) : -1.0;
            double vTgt = _volTargetRaw >= 0 ? (_volTargetRaw / 2.0) : -1.0;

            bool isTuner = (_activeSourceCode == 0x81 || _activeSourceCode == 0x82);
            bool isAm = (_activeSourceCode == 0x82);
            int curPreset = isAm ? _amPreset : _fmPreset;
            string freqStr = isAm ? string.Format("{0} kHz", _amFreqKhz) : string.Format("{0:F2} MHz", _fmFreqKhz / 1000.0);
            string btSignal = BuildBtReceiverSignalString();

            _vfd.ActiveInput = srcName;
            _vfd.Volume = vDisp;
            _vfd.TargetVolume = vTgt;
            _vfd.SoundMode = _currentSoundMode;
            _vfd.BtSignalSummary = btSignal;
            _vfd.Muted = _muted;
            _vfd.IsTunerActive = isTuner;
            _vfd.TunerBand = isAm ? "AM" : "FM";
            _vfd.TunerPreset = curPreset;
            _vfd.TunerFreqText = freqStr;
            _vfd.TunerStereo = _tunerStereo;
            _vfd.Invalidate();

            if (!_txtTunerFreq.Focused)
            {
                _txtTunerFreq.Text = isAm ? _amFreqKhz.ToString() : (_fmFreqKhz / 1000.0).ToString("F1");
            }

            _knob.CurrentVolume = vDisp;
            _knob.TargetVolume = vTgt;
            _knob.Muted = _muted;
            _knob.TopCaption = "AVR  •  " + srcName.ToUpperInvariant();
            _knob.BottomCaption = btSignal;

            if (_miniKnob != null)
            {
                _miniKnob.CurrentVolume = vDisp;
                _miniKnob.TargetVolume = vTgt;
                _miniKnob.Muted = _muted;
                _miniKnob.TopCaption = "AVR  •  " + srcName.ToUpperInvariant();
                _miniKnob.BottomCaption = btSignal;
            }

            if (_trayIcon != null)
            {
                string volShort = (_muted || (vDisp >= 0 && vDisp <= 0.05)) ? "MUTE" : (vDisp >= 0 ? string.Format("Vol {0:F1}", vDisp) : "Syncing");
                string tip = string.Format("Denon: {0} | {1} | {2}", srcName, volShort, btSignal);
                _trayIcon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            }

            foreach (var kv in _srcButtons)
            {
                if (kv.Key == _activeSourceCode)
                {
                    kv.Value.BackColor = Color.FromArgb(0, 120, 212);
                    kv.Value.ForeColor = Color.White;
                    kv.Value.FlatAppearance.BorderColor = Color.FromArgb(60, 170, 255);
                }
                else
                {
                    kv.Value.BackColor = Color.FromArgb(45, 45, 48);
                    kv.Value.ForeColor = Color.FromArgb(235, 235, 240);
                    kv.Value.FlatAppearance.BorderColor = Color.FromArgb(58, 58, 64);
                }
            }

            foreach (var kv in _modeButtons)
            {
                if (string.Equals(kv.Key, _currentSoundMode, StringComparison.OrdinalIgnoreCase))
                {
                    kv.Value.BackColor = Color.FromArgb(0, 120, 212);
                    kv.Value.ForeColor = Color.White;
                    kv.Value.FlatAppearance.BorderColor = Color.FromArgb(60, 170, 255);
                }
                else
                {
                    kv.Value.BackColor = Color.FromArgb(45, 45, 48);
                    kv.Value.ForeColor = Color.FromArgb(235, 235, 240);
                    kv.Value.FlatAppearance.BorderColor = Color.FromArgb(58, 58, 64);
                }
            }
        }

        private void SetTargetVolumeDirect(double displayVal)
        {
            int raw = (int)Math.Round(displayVal * 2.0);
            if (raw < 0) raw = 0;
            if (raw > 180) raw = 180;

            if (_volCurrentRaw < 0) SyncKnownStateFromAvr(true);

            _volTargetRaw = raw;
            UpdateVfdUI();
            _volEvent.Set();
        }

        private void VolStepperLoop()
        {
            bool inFastGear = false;
            int fastClicks = 0;
            int lastDir = 0;
            int missedReports = 0;

            while (!_stopRequested && _connected)
            {
                int target = _volTargetRaw;
                if (target < 0)
                {
                    inFastGear = false;
                    fastClicks = 0;
                    lastDir = 0;
                    missedReports = 0;
                    Thread.Sleep(35);
                    continue;
                }

                if (_volCurrentRaw < 0)
                {
                    _volEvent.Reset();
                    SendRawDirect(MakePkt(0x00, 0x06));
                    if (!_volEvent.WaitOne(450) && _volCurrentRaw < 0)
                    {
                        byte cat = (byte)(_activeSourceCode > 0 ? _activeSourceCode : 0x07);
                        SendRawDirect(MakePkt(cat, 0x00));
                        _volEvent.WaitOne(350);
                    }
                    continue;
                }

                int cur = _volCurrentRaw;
                int diff = target - cur;
                if (diff == 0)
                {
                    _volTargetRaw = -1;
                    inFastGear = false;
                    fastClicks = 0;
                    lastDir = 0;
                    missedReports = 0;
                    UpdateVfdUI();
                    continue;
                }

                int curDir = diff > 0 ? 1 : -1;
                if (lastDir != 0 && curDir != lastDir)
                {
                    inFastGear = false;
                    fastClicks = 0;
                    Thread.Sleep(360);
                    _volEvent.Reset();
                    SendRawDirect(MakePkt(0x00, 0x06));
                    _volEvent.WaitOne(300);
                    lastDir = 0;
                    continue;
                }

                byte[] cmd = curDir > 0 ? MakePkt(0x07, 0x00) : MakePkt(0x07, 0x01);
                lastDir = curDir;
                int minFastDiff = fastClicks >= 4 ? 8 : 5;

                if (Math.Abs(diff) >= minFastDiff)
                {
                    inFastGear = true;
                    fastClicks++;
                    _volEvent.Reset();
                    SendRawDirect(cmd);
                    bool gotReport = _volEvent.WaitOne(250);
                    if (!gotReport)
                    {
                        missedReports++;
                        if (missedReports >= 2)
                        {
                            SendRawDirect(MakePkt(0x00, 0x06));
                            _volEvent.WaitOne(300);
                            missedReports = 0;
                        }
                    }
                    else missedReports = 0;
                    Thread.Sleep(18);
                }
                else
                {
                    if (inFastGear)
                    {
                        inFastGear = false;
                        fastClicks = 0;
                        Thread.Sleep(380);
                        _volEvent.Reset();
                        SendRawDirect(MakePkt(0x00, 0x06));
                        _volEvent.WaitOne(280);
                        continue;
                    }

                    int prevCur = cur;
                    _volEvent.Reset();
                    SendRawDirect(cmd);
                    bool gotReport = _volEvent.WaitOne(260);
                    if (!gotReport)
                    {
                        SendRawDirect(MakePkt(0x00, 0x06));
                        _volEvent.WaitOne(280);
                    }
                    int newCur = _volCurrentRaw;
                    Thread.Sleep(Math.Abs(newCur - prevCur) > 1 ? 380 : 210);
                }
            }
        }

        private void SwitchProfile(AudioProfileConfig profile)
        {
            if (profile == null) return;
            CancelPendingWakeRestore();

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (profile.DenonInputCode.HasValue)
                    {
                        if (!_connected || _sock == new IntPtr(-1)) ConnectSync();
                        if (_connected)
                        {
                            _volTargetRaw = -1;
                            SendRawDirect(MakePkt(0x00, 0x01, new byte[] { (byte)profile.DenonInputCode.Value }));
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(profile.WindowsAudioMatch))
                    {
                        string res = NativeAudioSwitcher.SwitchTo(
                            profile.WindowsAudioMatch,
                            profile.Configure51Lpcm,
                            _config.QuickFlipAudioResync);
                        AddLog("AUDIO", null, res);
                        if (profile.Configure51Lpcm)
                        {
                            RunAudioHealthCheckAsync(400, "Profile Switch");
                        }
                    }

                    if (_connected)
                    {
                        Thread.Sleep(180);
                        PollReceiverStatusNow();
                    }
                }
                catch (Exception ex)
                {
                    AddLog("ERROR", null, "[Profile " + profile.Name + "] " + ex.Message);
                }
            });
        }

        private void SubmitCli()
        {
            string cmd = _txtCli.Text.Trim();
            if (string.IsNullOrEmpty(cmd)) return;
            _txtCli.Clear();
            string[] parts = cmd.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            CancelPendingWakeRestore();
            ExecuteSmartAction("CLI: " + cmd, () =>
            {
                string head = parts[0].ToLowerInvariant();
                if (head == "vol" && parts.Length == 2)
                {
                    SetTargetVolumeDirect(double.Parse(parts[1]));
                    return;
                }
                if (head == "input" && parts.Length == 2)
                {
                    byte src = Convert.ToByte(parts[1], 16);
                    SendRawDirect(MakePkt(0x00, 0x01, new byte[] { src }));
                    return;
                }
                int startIdx = (head == "pkt" || head == "at") ? 1 : 0;
                List<byte> bytes = new List<byte>();
                for (int i = startIdx; i < parts.Length; i++) bytes.Add(Convert.ToByte(parts[i], 16));
                if (bytes.Count >= 2 && bytes[0] == 0x41 && bytes[1] == 0x54 && startIdx == 0)
                {
                    SendRawDirect(bytes.ToArray());
                }
                else if (bytes.Count >= 2)
                {
                    byte cat = bytes[0], typ = bytes[1];
                    byte[] payload = bytes.Count > 2 ? bytes.GetRange(2, bytes.Count - 2).ToArray() : Array.Empty<byte>();
                    SendRawDirect(MakePkt(cat, typ, payload));
                }
            });
        }
    }
}
