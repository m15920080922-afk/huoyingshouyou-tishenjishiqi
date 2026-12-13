using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace HuoyingJishiqi {
    // Full virtual-screen drag-to-select overlay for ANY emulator, ultrawide black bars, or secondary monitor.
    internal sealed class RegionSelectOverlay : Form {
        private bool _dragging;
        private Point _startLocal;
        private Point _curLocal;
        private Rectangle _virtBounds;

        public Rectangle SelectedScreenRect { get; private set; }
        public bool Confirmed { get; private set; }

        public RegionSelectOverlay() {
            _virtBounds = SystemInformation.VirtualScreen;
            StartPosition = FormStartPosition.Manual;
            Bounds = _virtBounds;
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(14, 18, 28);
            Opacity = 0.34;
            Cursor = Cursors.Cross;
            DoubleBuffered = true;
            KeyPreview = true;

            KeyDown += delegate(object s, KeyEventArgs e) {
                if (e.KeyCode == Keys.Escape) {
                    Confirmed = false;
                    Close();
                }
            };
            MouseDown += delegate(object s, MouseEventArgs e) {
                if (e.Button == MouseButtons.Right) { Confirmed = false; Close(); return; }
                if (e.Button != MouseButtons.Left) return;
                _dragging = true;
                _startLocal = e.Location;
                _curLocal = e.Location;
                Invalidate();
            };
            MouseMove += delegate(object s, MouseEventArgs e) {
                if (!_dragging) return;
                _curLocal = e.Location;
                Invalidate();
            };
            MouseUp += delegate(object s, MouseEventArgs e) {
                if (!_dragging || e.Button != MouseButtons.Left) return;
                _dragging = false;
                Rectangle r = GetLocalRect();
                if (r.Width >= 320 && r.Height >= 180) {
                    SelectedScreenRect = new Rectangle(_virtBounds.Left + r.Left, _virtBounds.Top + r.Top, r.Width, r.Height);
                    Confirmed = true;
                    Close();
                } else {
                    Invalidate();
                }
            };
        }

        private Rectangle GetLocalRect() {
            int x = Math.Min(_startLocal.X, _curLocal.X);
            int y = Math.Min(_startLocal.Y, _curLocal.Y);
            int w = Math.Abs(_curLocal.X - _startLocal.X);
            int h = Math.Abs(_curLocal.Y - _startLocal.Y);
            return new Rectangle(x, y, w, h);
        }

        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Top banner on primary monitor
            Rectangle prim = Screen.PrimaryScreen.Bounds;
            int bx = prim.Left - _virtBounds.Left + (prim.Width - 760) / 2;
            int by = prim.Top - _virtBounds.Top + 34;
            using (SolidBrush br = new SolidBrush(Color.FromArgb(220, 12, 16, 26)))
                g.FillRectangle(br, bx, by, 760, 56);
            using (Pen pen = new Pen(Color.FromArgb(200, 74, 222, 128), 1.5f))
                g.DrawRectangle(pen, bx, by, 760, 56);
            using (Font f = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold, GraphicsUnit.Point))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) {
                g.DrawString("按住左键拖拽框选【纯游戏画面】（不含模拟器边框/黑边） · Esc 或右键取消",
                    f, Brushes.White, new RectangleF(bx, by, 760, 56), sf);
            }

            if (_dragging) {
                Rectangle r = GetLocalRect();
                if (r.Width > 4 && r.Height > 4) {
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(55, 74, 222, 128)))
                        g.FillRectangle(fill, r);
                    using (Pen border = new Pen(Color.FromArgb(255, 74, 222, 128), 2.5f))
                        g.DrawRectangle(border, r);
                    float aspect = (float)r.Width / Math.Max(1, r.Height);
                    string info = string.Format(CultureInfo.InvariantCulture, "{0} × {1}  ({2:0.00}:1)", r.Width, r.Height, aspect);
                    using (Font f2 = new Font("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Point)) {
                        SizeF sz = g.MeasureString(info, f2);
                        int tx = r.Left + 8, ty = Math.Max(8, r.Top - (int)sz.Height - 10);
                        using (SolidBrush tb = new SolidBrush(Color.FromArgb(225, 10, 14, 22)))
                            g.FillRectangle(tb, tx - 6, ty - 3, sz.Width + 12, sz.Height + 6);
                        g.DrawString(info, f2, Brushes.LightGreen, tx, ty);
                    }
                }
            }
        }
    }
}
