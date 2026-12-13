using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;

namespace HuoyingJishiqi {
    internal enum IslandMode { Idle, Ready, NoBeans, Cooldown, Frozen }

    internal struct IslandVisualModel {
        public IslandMode Mode;
        public double RemainingSeconds;
        public double TotalSeconds;
        public int TargetSide;      // 0 = Left(1P), 1 = Right(2P)
        public int BeanCount;       // 0..6
        public int MaxSlots;        // 4 or 6
        public int BeanColorKind;   // 0=blue, 1=gold, 2=red6, 3=purple
        public bool UsingWallClock; // true in training ground (no top clock)
        public bool EditUnlocked;
        public string StatusHint;
    }

    internal sealed class HudOverlayPainter : IDisposable {
        private Bitmap _bmp;
        private int _w, _h;

        public Bitmap Paint(int pixelW, int pixelH, float dpiScale, IslandVisualModel m, float pulse) {
            if (pixelW < 64) pixelW = 64;
            if (pixelH < 24) pixelH = 24;
            if (_bmp == null || _w != pixelW || _h != pixelH) {
                if (_bmp != null) _bmp.Dispose();
                _w = pixelW; _h = pixelH;
                _bmp = new Bitmap(_w, _h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            }

            using (Graphics g = Graphics.FromImage(_bmp)) {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                float s = Math.Max(0.75f, dpiScale);
                float padX = 14f * s;
                float cy = _h * 0.5f;

                // Status orb color
                Color orb = Color.FromArgb(148, 163, 184);
                if (m.Mode == IslandMode.Ready) orb = Color.FromArgb(74, 222, 128);
                else if (m.Mode == IslandMode.NoBeans) orb = Color.FromArgb(156, 168, 186);
                else if (m.Mode == IslandMode.Frozen) orb = Color.FromArgb(96, 195, 255);
                else if (m.Mode == IslandMode.Cooldown) {
                    orb = m.RemainingSeconds <= 3.0
                        ? Color.FromArgb(255, 92, 92)
                        : Color.FromArgb(255, 204, 77);
                }

                // Draw glowing status dot on left
                float dotR = 4.6f * s;
                float dotX = padX + dotR;
                using (SolidBrush halo = new SolidBrush(Color.FromArgb((int)(70 + 50 * pulse), orb)))
                    g.FillEllipse(halo, dotX - dotR * 1.9f, cy - dotR * 1.9f, dotR * 3.8f, dotR * 3.8f);
                using (SolidBrush br = new SolidBrush(orb))
                    g.FillEllipse(br, dotX - dotR, cy - dotR, dotR * 2f, dotR * 2f);

                if (m.Mode == IslandMode.Idle) {
                    string txt = string.IsNullOrEmpty(m.StatusHint) ? "待机 · MuMu" : m.StatusHint;
                    DrawShadowText(g, txt, "Microsoft YaHei UI", 10.5f * s, FontStyle.Bold,
                        Color.FromArgb(232, 240, 246, 255), dotX + 12f * s, cy, false);
                } else {
                    // Main text: Ready / Countdown / Frozen
                    string mainTxt;
                    Color mainCol;
                    float mainSize;
                    string fontName;
                    if (m.Mode == IslandMode.Ready) {
                        mainTxt = "可替身";
                        mainCol = Color.FromArgb(250, 232, 255, 240);
                        mainSize = 13.5f * s;
                        fontName = "Microsoft YaHei UI";
                    } else if (m.Mode == IslandMode.NoBeans) {
                        mainTxt = "无豆不可替";
                        mainCol = Color.FromArgb(238, 214, 222, 236);
                        mainSize = 12.2f * s;
                        fontName = "Microsoft YaHei UI";
                    } else {
                        string num = m.RemainingSeconds.ToString("0.0", CultureInfo.InvariantCulture);
                        mainTxt = num;
                        mainCol = m.Mode == IslandMode.Frozen
                            ? Color.FromArgb(255, 165, 232, 255)
                            : (m.RemainingSeconds <= 3.0 ? Color.FromArgb(255, 255, 132, 132) : Color.FromArgb(255, 255, 244, 214));
                        mainSize = (m.Mode == IslandMode.Frozen ? 18.0f : 19.5f) * s;
                        fontName = "Segoe UI";
                    }
                    float textX = dotX + 11f * s;
                    if (m.Mode == IslandMode.Frozen) {
                        // Crisp vector pause bars instead of chunky GDI emoji fallback
                        float bw = 2.6f * s, bh = 11.5f * s, gap = 2.8f * s;
                        float py = cy - bh * 0.5f - 1.2f * s;
                        using (SolidBrush psh = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) {
                            g.FillRectangle(psh, textX + 1f, py + 1.2f, bw, bh);
                            g.FillRectangle(psh, textX + bw + gap + 1f, py + 1.2f, bw, bh);
                        }
                        using (SolidBrush pbr = new SolidBrush(Color.FromArgb(245, 145, 224, 255))) {
                            g.FillRectangle(pbr, textX, py, bw, bh);
                            g.FillRectangle(pbr, textX + bw + gap, py, bw, bh);
                        }
                        textX += bw * 2f + gap + 6.5f * s;
                    }
                    DrawShadowText(g, mainTxt, fontName, mainSize, FontStyle.Bold, mainCol, textX, cy - ((m.Mode == IslandMode.Ready || m.Mode == IslandMode.NoBeans) ? 0.5f : 1.5f) * s, false);

                    // Right cluster: side badge (1P/2P) + mini diamond bean dots
                    DrawRightCluster(g, s, m);

                    // Bottom glowing progress hairline during cooldown / frozen
                    if (m.Mode == IslandMode.Cooldown || m.Mode == IslandMode.Frozen) {
                        float frac = (float)Math.Max(0.0, Math.Min(1.0, m.RemainingSeconds / Math.Max(1.0, m.TotalSeconds)));
                        float barMargin = 18f * s;
                        float barW = Math.Max(12f, _w - barMargin * 2f);
                        float barH = Math.Max(2f, 2.4f * s);
                        float barY = _h - 5.5f * s;
                        using (SolidBrush track = new SolidBrush(Color.FromArgb(52, 255, 255, 255)))
                            g.FillRectangle(track, barMargin, barY, barW, barH);
                        using (SolidBrush fill = new SolidBrush(Color.FromArgb(235, orb)))
                            g.FillRectangle(fill, barMargin, barY, barW * frac, barH);
                    }
                }

                if (m.EditUnlocked) {
                    using (Pen pen = new Pen(Color.FromArgb(190, 120, 220, 255), 1.5f * s)) {
                        pen.DashStyle = DashStyle.Dash;
                        g.DrawRectangle(pen, 2f * s, 2f * s, _w - 4f * s, _h - 4f * s);
                    }
                }
            }
            return _bmp;
        }

        private void DrawRightCluster(Graphics g, float s, IslandVisualModel m) {
            int slots = m.MaxSlots == 6 ? 6 : 4;
            float pitch = (slots == 6 ? 8.2f : 9.4f) * s;
            float dw = (slots == 6 ? 5.2f : 6.0f) * s;
            float dh = (slots == 6 ? 7.6f : 8.6f) * s;
            float rightEdge = _w - 13f * s;
            float topY = _h * 0.5f - 6.5f * s;
            string tag = (m.TargetSide == 0 ? "1P" : "2P") + (m.UsingWallClock ? "·练" : "");
            DrawShadowText(g, tag, "Segoe UI", 8.2f * s, FontStyle.Bold,
                Color.FromArgb(205, 214, 226, 242), rightEdge, topY, true);

            Color litCol = Color.FromArgb(255, 118, 226, 255);
            if (m.BeanColorKind == 1) litCol = Color.FromArgb(255, 255, 212, 74);
            else if (m.BeanColorKind == 2) litCol = Color.FromArgb(255, 255, 118, 72);
            else if (m.BeanColorKind == 3) litCol = Color.FromArgb(255, 228, 120, 255);

            float beanY = _h * 0.5f + 6.5f * s;
            float startX = rightEdge - (slots - 1) * pitch - dw * 0.5f;
            for (int i = 0; i < slots; i++) {
                float cx = startX + i * pitch;
                bool lit = i < m.BeanCount;
                PointF[] pts = new PointF[] {
                    new PointF(cx, beanY - dh * 0.5f),
                    new PointF(cx + dw * 0.5f, beanY),
                    new PointF(cx, beanY + dh * 0.5f),
                    new PointF(cx - dw * 0.5f, beanY)
                };
                using (SolidBrush br = new SolidBrush(lit ? litCol : Color.FromArgb(115, 28, 38, 58)))
                    g.FillPolygon(br, pts);
                using (Pen pen = new Pen(lit ? Color.FromArgb(220, 255, 255, 255) : Color.FromArgb(120, 125, 155, 195), 0.9f * s))
                    g.DrawPolygon(pen, pts);
            }
        }

        private static void DrawShadowText(Graphics g, string text, string family, float pxSize, FontStyle style, Color col, float x, float cy, bool alignRight) {
            using (Font f = new Font(family, pxSize, style, GraphicsUnit.Pixel)) {
                SizeF sz = g.MeasureString(text, f, 400, StringFormat.GenericTypographic);
                float tx = alignRight ? (x - sz.Width) : x;
                float ty = cy - sz.Height * 0.5f;
                // Crisp subtle multi-point dark halo so text stays razor-sharp even at 35% ultra-clear glass!
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(195, 0, 0, 0))) {
                    g.DrawString(text, f, sh, tx + 1.0f, ty + 1.3f, StringFormat.GenericTypographic);
                    g.DrawString(text, f, sh, tx - 0.8f, ty + 0.6f, StringFormat.GenericTypographic);
                    g.DrawString(text, f, sh, tx + 0.4f, ty - 0.6f, StringFormat.GenericTypographic);
                }
                using (SolidBrush br = new SolidBrush(col))
                    g.DrawString(text, f, br, tx, ty, StringFormat.GenericTypographic);
            }
        }

        public void Dispose() {
            if (_bmp != null) { _bmp.Dispose(); _bmp = null; }
        }
    }
}
