using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DenonBTWinVol
{
    public class SettingsForm : Form
    {
        private readonly AppConfig _cfg;
        private readonly float _dpiScale;

        private ComboBox _cmbDevices;
        private TextBox _txtMac;
        private NumericUpDown _numChannel;
        private CheckBox _chkWakeRestore;
        private CheckBox _chkQuickFlip;
        private CheckBox _chkMaintain51;
        private CheckBox _chkAutoUpdates;
        private CheckBox _chkStartup;
        private ListBox _lstProfiles;
        private TextBox _txtProfName;
        private ComboBox _cmbWinAudio;
        private ComboBox _cmbDenonInput;
        private CheckBox _chkProf51;
        private CheckBox _chkProfTray;
        private Label _lblConfigPath;

        private readonly List<AudioProfileConfig> _workingProfiles = new List<AudioProfileConfig>();
        private bool _updatingProfileFields = false;

        private static readonly KeyValuePair<int?, string>[] InputChoices = new KeyValuePair<int?, string>[]
        {
            new KeyValuePair<int?, string>(null, "(Leave Denon Input Unchanged)"),
            new KeyValuePair<int?, string>(0x56, "GAME (0x56)"),
            new KeyValuePair<int?, string>(0x57, "TV AUDIO (0x57)"),
            new KeyValuePair<int?, string>(0x52, "CBL/SAT (0x52)"),
            new KeyValuePair<int?, string>(0x53, "DVD (0x53)"),
            new KeyValuePair<int?, string>(0x55, "Blu-ray (0x55)"),
            new KeyValuePair<int?, string>(0x54, "MEDIA PLAYER (0x54)"),
            new KeyValuePair<int?, string>(0x07, "Bluetooth (0x07)"),
            new KeyValuePair<int?, string>(0x40, "USB (0x40)"),
            new KeyValuePair<int?, string>(0x81, "Tuner FM (0x81)"),
            new KeyValuePair<int?, string>(0x82, "Tuner AM (0x82)")
        };

        private int S(float px) => (int)Math.Round(px * _dpiScale);

        public SettingsForm(AppConfig cfg, float dpiScale)
        {
            _cfg = cfg;
            _dpiScale = dpiScale < 1f ? 1f : dpiScale;

            foreach (var p in cfg.AudioProfiles)
            {
                _workingProfiles.Add(new AudioProfileConfig
                {
                    Name = p.Name,
                    WindowsAudioMatch = p.WindowsAudioMatch,
                    DenonInputCode = p.DenonInputCode,
                    Configure51Lpcm = p.Configure51Lpcm,
                    ShowInTray = p.ShowInTray
                });
            }

            this.Text = "Denon BT WinVol v" + AutoUpdater.GetCurrentVersion().ToString(3) + " — Settings";
            this.Size = new Size(S(620), S(630));
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = Color.FromArgb(28, 28, 30);
            this.ForeColor = Color.FromArgb(242, 242, 245);
            this.Font = new Font("Segoe UI", 9.5F, FontStyle.Regular);
            this.Icon = NativeMethods.LoadAppIcon();

            this.HandleCreated += (s, e) => NativeMethods.ApplyWin11WindowStyle(this.Handle, false);

            BuildLayout();
            PopulateBluetoothDevices();
            PopulateAudioDevices();
            RefreshProfilesList(0);
        }

        private void BuildLayout()
        {
            int pad = S(14);
            int y = S(12);

            // Section 1: Bluetooth Receiver
            Label lblSec1 = MakeSectionHeader("BLUETOOTH RECEIVER (RFCOMM)", pad, y);
            this.Controls.Add(lblSec1);
            y += S(24);

            _cmbDevices = new ComboBox
            {
                Location = new Point(pad, y),
                Width = S(460),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(38, 38, 42),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _cmbDevices.SelectedIndexChanged += (s, e) =>
            {
                if (_cmbDevices.SelectedItem is BluetoothDeviceItem item)
                {
                    _txtMac.Text = item.MacString;
                }
            };
            this.Controls.Add(_cmbDevices);

            Button btnScan = MakeBtn("Scan Paired", pad + S(468), y - S(1), S(112), S(27));
            btnScan.Click += (s, e) => PopulateBluetoothDevices();
            this.Controls.Add(btnScan);
            y += S(34);

            Label lblMac = new Label { Text = "MAC Address:", Location = new Point(pad, y + S(4)), AutoSize = true, ForeColor = Color.FromArgb(190, 195, 205) };
            _txtMac = new TextBox
            {
                Location = new Point(pad + S(96), y),
                Width = S(170),
                Text = _cfg.ReceiverMac ?? "",
                BackColor = Color.FromArgb(22, 22, 24),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 10F)
            };
            Label lblCh = new Label { Text = "RFCOMM Channel:", Location = new Point(pad + S(284), y + S(4)), AutoSize = true, ForeColor = Color.FromArgb(190, 195, 205) };
            _numChannel = new NumericUpDown
            {
                Location = new Point(pad + S(408), y),
                Width = S(60),
                Minimum = 1,
                Maximum = 30,
                Value = Math.Max(1, Math.Min(30, (int)_cfg.RfcommChannel)),
                BackColor = Color.FromArgb(22, 22, 24),
                ForeColor = Color.White
            };
            this.Controls.AddRange(new Control[] { lblMac, _txtMac, lblCh, _numChannel });
            y += S(38);

            // Section 2: Behavior & Wake Recovery
            Label lblSec2 = MakeSectionHeader("BEHAVIOR & POWER", pad, y);
            this.Controls.Add(lblSec2);
            y += S(24);

            _chkWakeRestore = new CheckBox
            {
                Text = "Restore Denon input after display wake (fixes TV ARC switching to TV AUDIO)",
                Location = new Point(pad, y),
                AutoSize = true,
                Checked = _cfg.RestoreInputAfterDisplayWake,
                ForeColor = Color.FromArgb(238, 240, 244)
            };
            y += S(25);

            _chkQuickFlip = new CheckBox
            {
                Text = "Quick-Flip audio stream resync (re-latches live browser/video streams on switch)",
                Location = new Point(pad, y),
                AutoSize = true,
                Checked = _cfg.QuickFlipAudioResync,
                ForeColor = Color.FromArgb(238, 240, 244)
            };
            y += S(25);

            _chkMaintain51 = new CheckBox
            {
                Text = "Validate & maintain 5.1 24-bit 48 kHz LPCM on Denon (auto-heal & EDID check)",
                Location = new Point(pad, y),
                AutoSize = true,
                Checked = _cfg.MaintainDenon51Audio,
                ForeColor = Color.FromArgb(238, 240, 244)
            };
            y += S(25);

            _chkAutoUpdates = new CheckBox
            {
                Text = "Automatically check GitHub Releases for Denon BT WinVol updates",
                Location = new Point(pad, y),
                AutoSize = true,
                Checked = _cfg.AutoCheckUpdates,
                ForeColor = Color.FromArgb(238, 240, 244)
            };
            y += S(25);

            _chkStartup = new CheckBox
            {
                Text = "Start Denon BT WinVol automatically with Windows",
                Location = new Point(pad, y),
                AutoSize = true,
                Checked = StartupManager.IsStartupEnabled(),
                ForeColor = Color.FromArgb(238, 240, 244)
            };
            this.Controls.AddRange(new Control[] { _chkWakeRestore, _chkQuickFlip, _chkMaintain51, _chkAutoUpdates, _chkStartup });
            y += S(34);

            // Section 3: Audio Output Profiles
            Label lblSec3 = MakeSectionHeader("AUDIO OUTPUT PROFILES (TRAY & CONSOLE BAR)", pad, y);
            this.Controls.Add(lblSec3);
            y += S(24);

            _lstProfiles = new ListBox
            {
                Location = new Point(pad, y),
                Size = new Size(S(210), S(165)),
                BackColor = Color.FromArgb(22, 22, 24),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            _lstProfiles.SelectedIndexChanged += (s, e) => LoadSelectedProfileFields();
            this.Controls.Add(_lstProfiles);

            int fx = pad + S(224);
            int fw = S(356);

            Label lpn = new Label { Text = "Profile Label:", Location = new Point(fx, y), AutoSize = true, ForeColor = Color.FromArgb(185, 190, 200) };
            _txtProfName = new TextBox
            {
                Location = new Point(fx, y + S(19)),
                Width = fw,
                BackColor = Color.FromArgb(22, 22, 24),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            _txtProfName.TextChanged += (s, e) => ApplyProfileFieldEdits();

            Label lwa = new Label { Text = "Windows Audio Device (substring or full name):", Location = new Point(fx, y + S(48)), AutoSize = true, ForeColor = Color.FromArgb(185, 190, 200) };
            _cmbWinAudio = new ComboBox
            {
                Location = new Point(fx, y + S(67)),
                Width = fw,
                DropDownStyle = ComboBoxStyle.DropDown,
                BackColor = Color.FromArgb(38, 38, 42),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _cmbWinAudio.TextChanged += (s, e) => ApplyProfileFieldEdits();

            Label ldi = new Label { Text = "Denon Receiver Input:", Location = new Point(fx, y + S(96)), AutoSize = true, ForeColor = Color.FromArgb(185, 190, 200) };
            _cmbDenonInput = new ComboBox
            {
                Location = new Point(fx, y + S(115)),
                Width = fw,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(38, 38, 42),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            foreach (var ic in InputChoices) _cmbDenonInput.Items.Add(ic.Value);
            _cmbDenonInput.SelectedIndexChanged += (s, e) => ApplyProfileFieldEdits();

            _chkProf51 = new CheckBox
            {
                Text = "Configure 5.1 24-bit 48kHz LPCM",
                Location = new Point(fx, y + S(146)),
                AutoSize = true,
                ForeColor = Color.FromArgb(230, 235, 242)
            };
            _chkProf51.CheckedChanged += (s, e) => ApplyProfileFieldEdits();

            _chkProfTray = new CheckBox
            {
                Text = "Show in Tray Menu",
                Location = new Point(fx + S(225), y + S(146)),
                AutoSize = true,
                ForeColor = Color.FromArgb(230, 235, 242)
            };
            _chkProfTray.CheckedChanged += (s, e) => ApplyProfileFieldEdits();

            this.Controls.AddRange(new Control[] { lpn, _txtProfName, lwa, _cmbWinAudio, ldi, _cmbDenonInput, _chkProf51, _chkProfTray });

            Button btnAddProf = MakeBtn("+ Add", pad, y + S(172), S(100), S(26));
            btnAddProf.Click += (s, e) =>
            {
                _workingProfiles.Add(new AudioProfileConfig { Name = "New Output", WindowsAudioMatch = "", DenonInputCode = null, Configure51Lpcm = false, ShowInTray = true });
                RefreshProfilesList(_workingProfiles.Count - 1);
            };
            Button btnRemProf = MakeBtn("Remove", pad + S(110), y + S(172), S(100), S(26));
            btnRemProf.Click += (s, e) =>
            {
                int idx = _lstProfiles.SelectedIndex;
                if (idx >= 0 && idx < _workingProfiles.Count && _workingProfiles.Count > 1)
                {
                    _workingProfiles.RemoveAt(idx);
                    RefreshProfilesList(Math.Max(0, idx - 1));
                }
            };
            this.Controls.AddRange(new Control[] { btnAddProf, btnRemProf });
            y += S(210);

            _lblConfigPath = new Label
            {
                Text = "Config: " + AppConfig.ActiveConfigPath,
                Location = new Point(pad, y + S(6)),
                Size = new Size(S(380), S(20)),
                ForeColor = Color.FromArgb(130, 136, 148),
                Font = new Font("Segoe UI", 8.2F)
            };
            this.Controls.Add(_lblConfigPath);

            Button btnRepairEdid = MakeBtn("Repair 5.1 EDID (Admin)", pad, y, S(176), S(32));
            btnRepairEdid.BackColor = Color.FromArgb(46, 56, 70);
            btnRepairEdid.Click += (s, e) => AudioGuardian.LaunchElevatedEdidRepair();

            Button btnSave = MakeBtn("Save & Apply", S(390), y, S(112), S(32));
            btnSave.BackColor = Color.FromArgb(0, 120, 212);
            btnSave.Click += OnSaveClicked;

            Button btnCancel = MakeBtn("Cancel", S(510), y, S(84), S(32));
            btnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; this.Close(); };

            this.Controls.AddRange(new Control[] { btnRepairEdid, btnSave, btnCancel });
            _lblConfigPath.Location = new Point(pad + S(184), y + S(7));
            _lblConfigPath.Size = new Size(S(200), S(20));
        }

        private Label MakeSectionHeader(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(60, 210, 240)
            };
        }

        private Button MakeBtn(string text, int x, int y, int w, int h)
        {
            Button b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(46, 48, 54),
                ForeColor = Color.White,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Semibold", 9.0F, FontStyle.Bold)
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(68, 70, 78);
            return b;
        }

        private void PopulateBluetoothDevices()
        {
            _cmbDevices.Items.Clear();
            var devices = BluetoothDiscovery.GetPairedDevices();
            int matchIdx = -1;
            for (int i = 0; i < devices.Count; i++)
            {
                _cmbDevices.Items.Add(devices[i]);
                if (!string.IsNullOrWhiteSpace(_cfg.ReceiverMac) &&
                    string.Equals(devices[i].MacString, _cfg.ReceiverMac, StringComparison.OrdinalIgnoreCase))
                {
                    matchIdx = i;
                }
            }
            if (matchIdx >= 0) _cmbDevices.SelectedIndex = matchIdx;
            else if (devices.Count > 0) _cmbDevices.SelectedIndex = 0;
        }

        private void PopulateAudioDevices()
        {
            _cmbWinAudio.Items.Clear();
            _cmbWinAudio.Items.Add("");
            foreach (string name in NativeAudioSwitcher.ListActivePlaybackDevices())
            {
                _cmbWinAudio.Items.Add(name);
            }
        }

        private void RefreshProfilesList(int selectIdx)
        {
            _lstProfiles.Items.Clear();
            foreach (var p in _workingProfiles)
            {
                _lstProfiles.Items.Add(string.IsNullOrWhiteSpace(p.Name) ? "(Unnamed)" : p.Name);
            }
            if (_lstProfiles.Items.Count > 0)
            {
                _lstProfiles.SelectedIndex = Math.Max(0, Math.Min(selectIdx, _lstProfiles.Items.Count - 1));
            }
        }

        private void LoadSelectedProfileFields()
        {
            int idx = _lstProfiles.SelectedIndex;
            if (idx < 0 || idx >= _workingProfiles.Count) return;

            _updatingProfileFields = true;
            try
            {
                var p = _workingProfiles[idx];
                _txtProfName.Text = p.Name ?? "";
                _cmbWinAudio.Text = p.WindowsAudioMatch ?? "";
                _chkProf51.Checked = p.Configure51Lpcm;
                _chkProfTray.Checked = p.ShowInTray;

                int inputIdx = 0;
                for (int i = 0; i < InputChoices.Length; i++)
                {
                    if (InputChoices[i].Key == p.DenonInputCode) { inputIdx = i; break; }
                }
                _cmbDenonInput.SelectedIndex = inputIdx;
            }
            finally
            {
                _updatingProfileFields = false;
            }
        }

        private void ApplyProfileFieldEdits()
        {
            if (_updatingProfileFields) return;
            int idx = _lstProfiles.SelectedIndex;
            if (idx < 0 || idx >= _workingProfiles.Count) return;

            var p = _workingProfiles[idx];
            p.Name = _txtProfName.Text.Trim();
            p.WindowsAudioMatch = _cmbWinAudio.Text.Trim();
            p.Configure51Lpcm = _chkProf51.Checked;
            p.ShowInTray = _chkProfTray.Checked;
            if (_cmbDenonInput.SelectedIndex >= 0 && _cmbDenonInput.SelectedIndex < InputChoices.Length)
            {
                p.DenonInputCode = InputChoices[_cmbDenonInput.SelectedIndex].Key;
            }

            string display = string.IsNullOrWhiteSpace(p.Name) ? "(Unnamed)" : p.Name;
            if (!string.Equals(_lstProfiles.Items[idx]?.ToString(), display, StringComparison.Ordinal))
            {
                _updatingProfileFields = true;
                _lstProfiles.Items[idx] = display;
                _updatingProfileFields = false;
            }
        }

        private void OnSaveClicked(object sender, EventArgs e)
        {
            string mac = _txtMac.Text.Trim();
            if (!string.IsNullOrEmpty(mac) && !BluetoothDiscovery.TryParseMac(mac, out ulong parsed))
            {
                MessageBox.Show(this, "Please enter a valid 12-hex Bluetooth MAC address (for example: C4:30:18:1F:66:C3).",
                    "Invalid Bluetooth MAC", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (_cmbDevices.SelectedItem is BluetoothDeviceItem dev &&
                string.Equals(dev.MacString, mac, StringComparison.OrdinalIgnoreCase))
            {
                _cfg.ReceiverName = string.IsNullOrWhiteSpace(dev.Name) ? "Denon AVR" : dev.Name;
            }

            _cfg.ReceiverMac = BluetoothDiscovery.TryParseMac(mac, out ulong cleanAddr) ? BluetoothDiscovery.FormatMac(cleanAddr) : "";
            _cfg.RfcommChannel = (uint)_numChannel.Value;
            _cfg.RestoreInputAfterDisplayWake = _chkWakeRestore.Checked;
            _cfg.QuickFlipAudioResync = _chkQuickFlip.Checked;
            _cfg.MaintainDenon51Audio = _chkMaintain51.Checked;
            _cfg.AutoCheckUpdates = _chkAutoUpdates.Checked;
            _cfg.AudioProfiles = _workingProfiles;
            _cfg.Save();

            if (_chkStartup.Checked != StartupManager.IsStartupEnabled())
            {
                StartupManager.SetStartupEnabled(_chkStartup.Checked, out _);
            }

            this.DialogResult = DialogResult.OK;
            this.Close();
        }
    }
}
