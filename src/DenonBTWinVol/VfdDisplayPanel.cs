using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DenonBTWinVol
{
    /// <summary>
    /// Photorealistic Vacuum Fluorescent Display (VFD) Control.
    /// Displays real telemetry reported by the Denon AVR over Bluetooth RFCOMM.
    /// </summary>
    public class VfdDisplayPanel : Control
    {
        public string ActiveInput { get; set; } = "SYNCING";
        public double Volume { get; set; } = -1.0;
        public double TargetVolume { get; set; } = -1.0;
        public string SoundMode { get; set; } = "";
        public string BtSignalSummary { get; set; } = "POLLING AVR OVER BLUETOOTH...";
        public bool Muted { get; set; } = false;
        public bool Connected { get; set; } = false;
        public string StatusMessage { get; set; } = "Connecting...";
        public bool IsTunerActive { get; set; } = false;
        public string TunerBand { get; set; } = "FM";
        public int TunerPreset { get; set; } = 0;
        public string TunerFreqText { get; set; } = "98.70 MHz";
        public bool TunerStereo { get; set; } = true;

        public VfdDisplayPanel()
        {
            this.DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            float s = Height / 96f;
            if (s < 0.5f) s = 1f;

            int pad = (int)Math.Round(4 * s);
            Rectangle bezel = new Rectangle(0, 0, Width - 1, Height - 1);
            Rectangle glass = new Rectangle(pad, pad, Width - pad * 2 - 1, Height - pad * 2 - 1);

            // 1. Machined dark-anodized recessed aluminum housing
            using (LinearGradientBrush bBezel = new LinearGradientBrush(bezel, Color.FromArgb(20, 22, 25), Color.FromArgb(38, 41, 46), 90f))
            using (Pen pBezel = new Pen(Color.FromArgb(48, 52, 58), 1f))
            {
                g.FillRectangle(bBezel, bezel);
                g.DrawRectangle(pBezel, bezel);
            }

            // 2. Deep Smoked-Acrylic Vacuum Cavity
            using (LinearGradientBrush bGlass = new LinearGradientBrush(glass, Color.FromArgb(4, 7, 8), Color.FromArgb(8, 13, 15), 90f))
            {
                g.FillRectangle(bGlass, glass);
            }

            // 3. Faint Horizontal Cathode Filament Wires
            using (Pen filamentPen = new Pen(Color.FromArgb(9, 255, 130, 70), 1f))
            {
                int stepY = Math.Max(6, (int)Math.Round(11 * s));
                for (int y = glass.Top + stepY; y < glass.Bottom - 4; y += stepY)
                {
                    g.DrawLine(filamentPen, glass.Left + 4, y, glass.Right - 4, y);
                }
            }

            // 4. Unlit VFD Character Matrix Ghost Grid behind main characters
            int charY = glass.Top + (int)Math.Round(29 * s);
            int charH = (int)Math.Round(34 * s);
            int charW = (int)Math.Round(19 * s);
            int charGap = (int)Math.Round(3 * s);
            using (SolidBrush unlitCell = new SolidBrush(Color.FromArgb(11, 28, 30)))
            using (Pen unlitMesh = new Pen(Color.FromArgb(18, 42, 44), 1f))
            {
                int startX = glass.Left + (int)Math.Round(16 * s);
                int maxCells = 16;
                for (int i = 0; i < maxCells; i++)
                {
                    int cx = startX + i * (charW + charGap);
                    if (cx + charW > glass.Right - (int)(180 * s)) break;
                    g.FillRectangle(unlitCell, cx, charY, charW, charH);
                    g.DrawLine(unlitMesh, cx + charW / 2, charY + 2, cx + charW / 2, charY + charH - 2);
                    g.DrawLine(unlitMesh, cx + 2, charY + charH / 2, cx + charW - 2, charY + charH / 2);
                }
            }

            // Authentic Denon VFD Phosphor Palette
            Color phosCore = Color.FromArgb(215, 255, 246);
            Color phosBloom = Color.FromArgb(42, 0, 235, 200);
            Color phosSub = Color.FromArgb(145, 225, 212);
            Color phosUnlit = Color.FromArgb(20, 44, 44);
            Color phosRed = Color.FromArgb(255, 88, 72);
            Color phosAmber = Color.FromArgb(255, 195, 75);

            // 5. Top Row: Silk-screened VFD Status Legends
            float indY = glass.Top + 7 * s;
            float indX = glass.Left + 16 * s;
            bool isMulti = SoundMode != null && SoundMode.IndexOf("Multi", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isDirect = string.Equals(SoundMode, "Direct", StringComparison.OrdinalIgnoreCase);
            bool isStereo = (IsTunerActive && TunerStereo) || string.Equals(SoundMode, "Stereo", StringComparison.OrdinalIgnoreCase);
            bool isDolbyDts = SoundMode != null && (SoundMode.IndexOf("Dolby", StringComparison.OrdinalIgnoreCase) >= 0 || SoundMode.IndexOf("DTS", StringComparison.OrdinalIgnoreCase) >= 0);

            indX += DrawLegend(g, "MULTI CH", indX, indY, isMulti, phosCore, phosUnlit);
            indX += DrawLegend(g, "DIRECT", indX, indY, isDirect, phosAmber, phosUnlit);
            indX += DrawLegend(g, "STEREO", indX, indY, isStereo, phosCore, phosUnlit);
            indX += DrawLegend(g, "DOLBY / DTS", indX, indY, isDolbyDts, phosCore, phosUnlit);
            indX += DrawLegend(g, "TUNED", indX, indY, IsTunerActive, phosAmber, phosUnlit);
            DrawLegend(g, "MUTE", indX, indY, Muted, phosRed, phosUnlit);

            using (Font fLink = new Font("Segoe UI Semibold", 8.0f, FontStyle.Bold))
            using (SolidBrush bLink = new SolidBrush(Connected ? Color.FromArgb(90, 195, 180) : phosRed))
            {
                string linkTxt = Connected ? "BT LIVE POLL" : (StatusMessage ?? "OFFLINE");
                SizeF szL = g.MeasureString(linkTxt, fLink);
                g.DrawString(linkTxt, fLink, bLink, glass.Right - szL.Width - 12 * s, indY);
            }

            // 6. Main VFD Character Matrix Readout (Left)
            string mainText;
            if (IsTunerActive)
            {
                string chPart = TunerPreset > 0 ? string.Format("CH {0:00}  ", TunerPreset) : "";
                mainText = string.Format("{0} {1}{2}", TunerBand, chPart, TunerFreqText);
            }
            else
            {
                mainText = string.IsNullOrEmpty(ActiveInput) ? "—" : ActiveInput.ToUpperInvariant();
            }

            float mainTextY = glass.Top + 24 * s;
            using (Font fMain = new Font("Consolas", 23f, FontStyle.Bold))
            using (SolidBrush bBloom = new SolidBrush(phosBloom))
            using (SolidBrush bCore = new SolidBrush(phosCore))
            {
                float mx = glass.Left + 14 * s;
                g.DrawString(mainText, fMain, bBloom, mx - 1f, mainTextY);
                g.DrawString(mainText, fMain, bBloom, mx + 1f, mainTextY);
                g.DrawString(mainText, fMain, bBloom, mx, mainTextY + 1f);
                g.DrawString(mainText, fMain, bCore, mx, mainTextY);
            }

            string subText = string.IsNullOrEmpty(BtSignalSummary) ? "—" : BtSignalSummary.ToUpperInvariant();
            using (Font fSub = new Font("Segoe UI Semibold", 9.0f, FontStyle.Bold))
            using (SolidBrush bSub = new SolidBrush(phosSub))
            {
                g.DrawString(subText, fSub, bSub, glass.Left + 16 * s, glass.Bottom - 22 * s);
            }

            // 7. Right Master Volume VFD Readout
            bool isZeroMute = Muted || (Volume >= 0 && Volume <= 0.05);
            string volStr = isZeroMute ? "MUTE" : (Volume >= 0 ? string.Format("{0,4:F1}", Volume) : "--.-");
            Color vCol = isZeroMute ? phosRed : phosCore;

            using (Font fVolLbl = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
            using (Font fVolNum = new Font("Consolas", 23f, FontStyle.Bold))
            using (SolidBrush bBloom = new SolidBrush(isZeroMute ? Color.FromArgb(45, 255, 70, 55) : phosBloom))
            using (SolidBrush bVol = new SolidBrush(vCol))
            using (SolidBrush bSub = new SolidBrush(phosSub))
            {
                SizeF szV = g.MeasureString(volStr, fVolNum);
                float vx = glass.Right - szV.Width - 14 * s;
                if (!isZeroMute)
                {
                    g.DrawString("VOL", fVolLbl, bSub, vx - 34 * s, mainTextY + 6 * s);
                }
                g.DrawString(volStr, fVolNum, bBloom, vx + 1f, mainTextY + 1f);
                g.DrawString(volStr, fVolNum, bVol, vx, mainTextY);

                string dbStr;
                Color dbCol = phosSub;
                if (TargetVolume >= 0 && Volume >= 0 && Math.Abs(TargetVolume - Volume) >= 0.4)
                {
                    dbStr = string.Format("▶ {0:F1}", TargetVolume);
                    dbCol = phosAmber;
                }
                else if (Volume >= 0)
                {
                    dbStr = string.Format("{0:+0.0;-0.0;0.0} dB", Volume - 80.0);
                }
                else
                {
                    dbStr = "SYNCING";
                }
                SizeF szDb = g.MeasureString(dbStr, fVolLbl);
                using (SolidBrush bDb = new SolidBrush(dbCol))
                {
                    g.DrawString(dbStr, fVolLbl, bDb, glass.Right - szDb.Width - 18 * s, glass.Bottom - 22 * s);
                }
            }

            // 8. Curved Acrylic Top-Half Specular Reflection Overlay
            Rectangle lensHighlight = new Rectangle(glass.Left + 1, glass.Top + 1, glass.Width - 2, (int)(glass.Height * 0.44f));
            using (LinearGradientBrush bLens = new LinearGradientBrush(
                lensHighlight,
                Color.FromArgb(18, 255, 255, 255),
                Color.FromArgb(1, 255, 255, 255),
                90f))
            {
                g.FillRectangle(bLens, lensHighlight);
            }

            using (Pen innerShadow = new Pen(Color.FromArgb(180, 0, 0, 0), 1.5f))
            {
                g.DrawRectangle(innerShadow, glass);
            }
        }

        private float DrawLegend(Graphics g, string text, float x, float y, bool lit, Color litColor, Color unlitColor)
        {
            using (Font f = new Font("Segoe UI Semibold", 7.8f, FontStyle.Bold))
            {
                SizeF sz = g.MeasureString(text, f);
                if (lit)
                {
                    using (SolidBrush glow = new SolidBrush(Color.FromArgb(38, litColor)))
                    {
                        g.DrawString(text, f, glow, x + 0.8f, y + 0.8f);
                    }
                }
                using (SolidBrush b = new SolidBrush(lit ? litColor : unlitColor))
                {
                    g.DrawString(text, f, b, x, y);
                }
                return sz.Width + (Height / 96f) * 10f;
            }
        }
    }
}
