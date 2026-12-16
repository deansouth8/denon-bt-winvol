using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DenonBTWinVol
{
    /// <summary>
    /// Hyper-Realistic Studio Master Volume Knob Control.
    /// Displays real-time Denon AVR Bluetooth status with 37 LED halo capsules and rotating knurled rim.
    /// </summary>
    public class RotaryVolumeKnob : Control
    {
        private double _currentVol = -1.0;
        private double _targetVol = -1.0;
        private bool _muted = false;
        private string _topCaption = "";
        private string _bottomCaption = "";
        private bool _dragging = false;

        private static readonly int[] ScaleMarks = new int[] { 0, 20, 40, 60, 80, 98 };

        public event Action<double> VolumeChangedByUser;

        public double CurrentVolume
        {
            get { return _currentVol; }
            set
            {
                _currentVol = value < 0 ? -1.0 : Math.Max(0.0, Math.Min(98.0, value));
                Invalidate();
            }
        }

        public double TargetVolume
        {
            get { return _targetVol; }
            set
            {
                _targetVol = value < 0 ? -1.0 : Math.Max(0.0, Math.Min(98.0, value));
                Invalidate();
            }
        }

        public bool Muted
        {
            get { return _muted; }
            set { _muted = value; Invalidate(); }
        }

        public string TopCaption
        {
            get { return _topCaption; }
            set { _topCaption = value ?? ""; Invalidate(); }
        }

        public string BottomCaption
        {
            get { return _bottomCaption; }
            set { _bottomCaption = value ?? ""; Invalidate(); }
        }

        public RotaryVolumeKnob()
        {
            this.DoubleBuffered = true;
            this.Size = new Size(240, 260);
            this.Cursor = Cursors.Hand;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                UpdateFromMouse(e.Location);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                UpdateFromMouse(e.Location);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                UpdateFromMouse(e.Location);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_currentVol < 0 && _targetVol < 0)
            {
                VolumeChangedByUser?.Invoke(-1.0);
                return;
            }
            double baseVal = _targetVol >= 0 ? _targetVol : _currentVol;
            double step = e.Delta > 0 ? 1.5 : -1.5;
            double next = Math.Max(0.0, Math.Min(90.0, Math.Round((baseVal + step) * 2.0) / 2.0));
            _targetVol = next;
            Invalidate();
            VolumeChangedByUser?.Invoke(next);
        }

        private void UpdateFromMouse(Point pt)
        {
            float minDim = Math.Min(Width, Height);
            float s = minDim / 252f;
            float cx = Width / 2f;
            float cy = Height / 2f;

            double dx = pt.X - cx;
            double dy = pt.Y - cy;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < 8.0 * s) return;

            double deg = Math.Atan2(dy, dx) * 180.0 / Math.PI;
            if (deg < 0) deg += 360.0;

            double rel = deg - 135.0;
            if (rel < 0) rel += 360.0;
            if (rel > 270.0)
            {
                rel = (rel < 315.0) ? 270.0 : 0.0;
            }

            double val = (rel / 270.0) * 98.0;
            double snapped = Math.Round(val * 2.0) / 2.0;
            if (snapped <= 1.0) snapped = 0.0;
            snapped = Math.Max(0.0, Math.Min(90.0, snapped));

            _targetVol = snapped;
            Invalidate();
            VolumeChangedByUser?.Invoke(snapped);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            float minDim = Math.Min(Width, Height);
            float s = minDim / 252f;
            float cx = Width / 2f;
            float cy = Height / 2f;

            using (Font fCap = new Font("Segoe UI Semibold", 8.8f, FontStyle.Bold))
            using (SolidBrush bCap = new SolidBrush(Color.FromArgb(172, 180, 192)))
            {
                if (!string.IsNullOrEmpty(_topCaption))
                {
                    SizeF szTop = g.MeasureString(_topCaption, fCap);
                    g.DrawString(_topCaption, fCap, bCap, cx - szTop.Width / 2f, 6f * s);
                }
                if (!string.IsNullOrEmpty(_bottomCaption))
                {
                    SizeF szBot = g.MeasureString(_bottomCaption, fCap);
                    g.DrawString(_bottomCaption, fCap, bCap, cx - szBot.Width / 2f, Height - szBot.Height - 6f * s);
                }
            }

            float rScaleText = 90f * s;
            float rLedRing = 76f * s;
            float rWell = 67f * s;
            float rSkirt = 62f * s;
            float rFace = 52f * s;
            float rCenterCap = 23f * s;

            double dispVol = _currentVol >= 0 ? _currentVol : (_targetVol >= 0 ? _targetVol : 0.0);
            bool isZeroOrMuted = _muted || (_currentVol >= 0 && _currentVol <= 0.05) || (_targetVol >= 0 && _targetVol <= 0.05 && _dragging);

            RectangleF outerRingRect = new RectangleF(cx - rLedRing - 7f * s, cy - rLedRing - 7f * s, (rLedRing + 7f * s) * 2f, (rLedRing + 7f * s) * 2f);
            using (LinearGradientBrush wellRingBrush = new LinearGradientBrush(outerRingRect, Color.FromArgb(24, 26, 30), Color.FromArgb(36, 39, 45), 90f))
            using (Pen wellRimPen = new Pen(Color.FromArgb(48, 52, 60), 1.2f * s))
            {
                g.FillEllipse(wellRingBrush, outerRingRect);
                g.DrawEllipse(wellRimPen, outerRingRect);
            }

            RectangleF wellRect = new RectangleF(cx - rWell, cy - rWell, rWell * 2f, rWell * 2f);
            using (SolidBrush wellDark = new SolidBrush(Color.FromArgb(14, 15, 18)))
            using (Pen wellInnerShadow = new Pen(Color.FromArgb(8, 9, 11), 2f * s))
            {
                g.FillEllipse(wellDark, wellRect);
                g.DrawEllipse(wellInnerShadow, wellRect);
            }

            int numLeds = 37;
            for (int i = 0; i < numLeds; i++)
            {
                double frac = i / (double)(numLeds - 1);
                double ledVol = frac * 98.0;
                double deg = 135.0 + frac * 270.0;
                double rad = deg * Math.PI / 180.0;
                float cos = (float)Math.Cos(rad);
                float sin = (float)Math.Sin(rad);

                float lx = cx + cos * rLedRing;
                float ly = cy + sin * rLedRing;
                float ledRadius = (i % 6 == 0) ? 3.0f * s : 2.2f * s;

                bool isLit = (_currentVol >= 0 && ledVol <= _currentVol + 0.4);
                if (i == 0 && _currentVol >= 0) isLit = true;

                bool isSteppingRange = (_targetVol >= 0 && _currentVol >= 0 &&
                    ledVol >= Math.Min(_currentVol, _targetVol) - 0.5 &&
                    ledVol <= Math.Max(_currentVol, _targetVol) + 0.5);

                RectangleF socketRect = new RectangleF(lx - ledRadius - 1f * s, ly - ledRadius - 1f * s, (ledRadius + 1f * s) * 2f, (ledRadius + 1f * s) * 2f);
                using (SolidBrush sockBrush = new SolidBrush(Color.FromArgb(12, 14, 17)))
                {
                    g.FillEllipse(sockBrush, socketRect);
                }

                if (isLit || isSteppingRange)
                {
                    Color glowCol;
                    Color bodyCol;
                    if (isZeroOrMuted && i == 0)
                    {
                        glowCol = Color.FromArgb(95, 255, 60, 50);
                        bodyCol = Color.FromArgb(255, 75, 65);
                    }
                    else if (!isLit && isSteppingRange)
                    {
                        glowCol = Color.FromArgb(85, 255, 180, 30);
                        bodyCol = Color.FromArgb(255, 196, 55);
                    }
                    else if (isZeroOrMuted)
                    {
                        glowCol = Color.FromArgb(40, 255, 60, 50);
                        bodyCol = Color.FromArgb(180, 50, 45);
                    }
                    else
                    {
                        glowCol = Color.FromArgb(90, 0, 215, 255);
                        bodyCol = Color.FromArgb(30, 225, 255);
                    }

                    float bloomR = ledRadius * 3.2f;
                    using (GraphicsPath gp = new GraphicsPath())
                    {
                        gp.AddEllipse(lx - bloomR, ly - bloomR, bloomR * 2f, bloomR * 2f);
                        using (PathGradientBrush pgb = new PathGradientBrush(gp))
                        {
                            pgb.CenterColor = glowCol;
                            pgb.SurroundColors = new Color[] { Color.FromArgb(0, glowCol) };
                            g.FillEllipse(pgb, lx - bloomR, ly - bloomR, bloomR * 2f, bloomR * 2f);
                        }
                    }

                    RectangleF bodyRect = new RectangleF(lx - ledRadius, ly - ledRadius, ledRadius * 2f, ledRadius * 2f);
                    using (SolidBrush bBody = new SolidBrush(bodyCol))
                    {
                        g.FillEllipse(bBody, bodyRect);
                    }

                    float coreR = ledRadius * 0.48f;
                    using (SolidBrush bCore = new SolidBrush(Color.FromArgb(240, 255, 255, 255)))
                    {
                        g.FillEllipse(bCore, lx - coreR, ly - coreR, coreR * 2f, coreR * 2f);
                    }
                }
                else
                {
                    RectangleF unlitRect = new RectangleF(lx - ledRadius, ly - ledRadius, ledRadius * 2f, ledRadius * 2f);
                    using (SolidBrush bUnlit = new SolidBrush(Color.FromArgb(26, 30, 36)))
                    using (Pen pUnlit = new Pen(Color.FromArgb(40, 45, 54), 0.8f * s))
                    {
                        g.FillEllipse(bUnlit, unlitRect);
                        g.DrawEllipse(pUnlit, unlitRect);
                    }
                }
            }

            using (Font fScale = new Font("Segoe UI Semibold", 7.6f, FontStyle.Bold))
            using (SolidBrush bScale = new SolidBrush(Color.FromArgb(135, 145, 158)))
            {
                foreach (int mark in ScaleMarks)
                {
                    double deg = 135.0 + (mark / 98.0) * 270.0;
                    double rad = deg * Math.PI / 180.0;
                    float tx = cx + (float)Math.Cos(rad) * rScaleText;
                    float ty = cy + (float)Math.Sin(rad) * rScaleText;
                    string txt = mark == 0 ? "MIN" : mark.ToString();
                    SizeF sz = g.MeasureString(txt, fScale);
                    g.DrawString(txt, fScale, bScale, tx - sz.Width / 2f, ty - sz.Height / 2f);
                }
            }

            for (int sh = 6; sh >= 1; sh--)
            {
                float expand = sh * 1.5f * s;
                float offY = sh * 1.2f * s;
                float offX = sh * 0.5f * s;
                RectangleF shRect = new RectangleF(cx - rSkirt - expand + offX, cy - rSkirt - expand + offY, (rSkirt + expand) * 2f, (rSkirt + expand) * 2f);
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(28, 0, 0, 0)))
                {
                    g.FillEllipse(sb, shRect);
                }
            }

            RectangleF skirtRect = new RectangleF(cx - rSkirt, cy - rSkirt, rSkirt * 2f, rSkirt * 2f);
            using (LinearGradientBrush skirtGrad = new LinearGradientBrush(skirtRect, Color.FromArgb(82, 88, 98), Color.FromArgb(20, 22, 27), 55f))
            {
                g.FillEllipse(skirtGrad, skirtRect);
            }

            double rotDeg = (dispVol / 98.0) * 270.0;
            using (Pen fluteDark = new Pen(Color.FromArgb(14, 16, 20), 2.0f * s))
            using (Pen fluteHighlight = new Pen(Color.FromArgb(105, 114, 126), 1.0f * s))
            {
                int flutes = 64;
                for (int i = 0; i < flutes; i++)
                {
                    double a1 = (i * (360.0 / flutes) + rotDeg) * Math.PI / 180.0;
                    double a2 = a1 + 0.028;
                    float c1 = (float)Math.Cos(a1), s1 = (float)Math.Sin(a1);
                    float c2 = (float)Math.Cos(a2), s2 = (float)Math.Sin(a2);
                    g.DrawLine(fluteDark, cx + c1 * (rFace + 0.5f * s), cy + s1 * (rFace + 0.5f * s), cx + c1 * (rSkirt - 0.8f * s), cy + s1 * (rSkirt - 0.8f * s));
                    g.DrawLine(fluteHighlight, cx + c2 * (rFace + 0.5f * s), cy + s2 * (rFace + 0.5f * s), cx + c2 * (rSkirt - 0.8f * s), cy + s2 * (rSkirt - 0.8f * s));
                }
            }

            using (Pen skirtOuterEdge = new Pen(Color.FromArgb(95, 102, 115), 1.2f * s))
            {
                g.DrawEllipse(skirtOuterEdge, skirtRect);
            }

            RectangleF faceRect = new RectangleF(cx - rFace, cy - rFace, rFace * 2f, rFace * 2f);
            using (LinearGradientBrush faceBrush = new LinearGradientBrush(faceRect, Color.FromArgb(74, 80, 90), Color.FromArgb(26, 29, 35), 130f))
            {
                ColorBlend cb = new ColorBlend(5);
                cb.Colors = new Color[]
                {
                    Color.FromArgb(88, 95, 106),
                    Color.FromArgb(46, 51, 59),
                    Color.FromArgb(72, 78, 88),
                    Color.FromArgb(30, 34, 40),
                    Color.FromArgb(52, 57, 66)
                };
                cb.Positions = new float[] { 0.0f, 0.28f, 0.50f, 0.78f, 1.0f };
                faceBrush.InterpolationColors = cb;
                g.FillEllipse(faceBrush, faceRect);
            }

            using (Pen latheLight = new Pen(Color.FromArgb(16, 255, 255, 255), 0.9f * s))
            using (Pen latheDark = new Pen(Color.FromArgb(22, 0, 0, 0), 0.9f * s))
            {
                for (float r = rCenterCap + 4f * s; r < rFace - 3f * s; r += 3.6f * s)
                {
                    g.DrawEllipse(latheLight, cx - r, cy - r, r * 2f, r * 2f);
                    g.DrawEllipse(latheDark, cx - r - 1.2f * s, cy - r - 1.2f * s, (r + 1.2f * s) * 2f, (r + 1.2f * s) * 2f);
                }
            }

            using (LinearGradientBrush chamferBrush = new LinearGradientBrush(faceRect, Color.FromArgb(160, 170, 185), Color.FromArgb(28, 32, 38), 45f))
            using (Pen chamferPen = new Pen(chamferBrush, 2.2f * s))
            {
                g.DrawEllipse(chamferPen, faceRect);
            }

            double ptrVal = (_dragging && _targetVol >= 0) ? _targetVol : (_currentVol >= 0 ? _currentVol : 0.0);
            double ptrRad = (135.0 + (ptrVal / 98.0) * 270.0) * Math.PI / 180.0;
            float pCos = (float)Math.Cos(ptrRad);
            float pSin = (float)Math.Sin(ptrRad);
            float pIn = rCenterCap + 4.5f * s;
            float pOut = rFace - 4.0f * s;

            Color ptrColor = isZeroOrMuted ? Color.FromArgb(255, 80, 70) : Color.FromArgb(40, 230, 255);
            using (Pen channelPen = new Pen(Color.FromArgb(12, 14, 18), 5.0f * s))
            using (Pen glowPen = new Pen(Color.FromArgb(90, ptrColor), 4.0f * s))
            using (Pen pipePen = new Pen(ptrColor, 2.3f * s))
            using (Pen corePen = new Pen(Color.FromArgb(240, 255, 255, 255), 1.0f * s))
            {
                channelPen.StartCap = LineCap.Round; channelPen.EndCap = LineCap.Round;
                glowPen.StartCap = LineCap.Round; glowPen.EndCap = LineCap.Round;
                pipePen.StartCap = LineCap.Round; pipePen.EndCap = LineCap.Round;
                corePen.StartCap = LineCap.Round; corePen.EndCap = LineCap.Round;

                g.DrawLine(channelPen, cx + pCos * pIn, cy + pSin * pIn, cx + pCos * pOut, cy + pSin * pOut);
                g.DrawLine(glowPen, cx + pCos * (pIn + 1f * s), cy + pSin * (pIn + 1f * s), cx + pCos * (pOut - 1f * s), cy + pSin * (pOut - 1f * s));
                g.DrawLine(pipePen, cx + pCos * (pIn + 1f * s), cy + pSin * (pIn + 1f * s), cx + pCos * (pOut - 1f * s), cy + pSin * (pOut - 1f * s));
                g.DrawLine(corePen, cx + pCos * (pIn + 2f * s), cy + pSin * (pIn + 2f * s), cx + pCos * (pOut - 2f * s), cy + pSin * (pOut - 2f * s));
            }

            RectangleF capRect = new RectangleF(cx - rCenterCap, cy - rCenterCap, rCenterCap * 2f, rCenterCap * 2f);
            using (LinearGradientBrush capBg = new LinearGradientBrush(capRect, Color.FromArgb(14, 16, 20), Color.FromArgb(24, 28, 34), 90f))
            using (Pen capRim = new Pen(Color.FromArgb(65, 72, 84), 1.3f * s))
            {
                g.FillEllipse(capBg, capRect);
                g.DrawEllipse(capRim, capRect);
            }

            double readVal = (_dragging && _targetVol >= 0) ? _targetVol : _currentVol;
            string centerStr = isZeroOrMuted ? "MUTE" : (readVal >= 0 ? readVal.ToString("F1") : "--");
            Color txtCol = isZeroOrMuted ? Color.FromArgb(255, 95, 85) : Color.FromArgb(242, 246, 250);

            using (Font fCenter = new Font("Segoe UI Semibold", isZeroOrMuted ? 9.0f : 10.8f, FontStyle.Bold))
            using (SolidBrush bCenter = new SolidBrush(txtCol))
            {
                SizeF sz = g.MeasureString(centerStr, fCenter);
                g.DrawString(centerStr, fCenter, bCenter, cx - sz.Width / 2f, cy - sz.Height / 2f);
            }
        }
    }
}
