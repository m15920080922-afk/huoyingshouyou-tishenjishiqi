using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HuoyingJishiqi {
    internal sealed class TrayHelper : IDisposable {
        private readonly NotifyIcon _ni;
        private readonly Icon _icon;

        public TrayHelper(Action onShowCenter, Action onRightClickMenu, Action onExit) {
            _icon = CreateDiamondIcon();
            _ni = new NotifyIcon();
            _ni.Icon = _icon;
            _ni.Text = "火影替身灵动岛 (左键显隐 / 右键菜单)";
            _ni.Visible = true;
            _ni.MouseClick += delegate(object sender, MouseEventArgs e) {
                if (e.Button == MouseButtons.Left) {
                    if (onShowCenter != null) onShowCenter();
                } else if (e.Button == MouseButtons.Right) {
                    if (onRightClickMenu != null) onRightClickMenu();
                }
            };
        }

        public void ShowStartupTip(string msg) {
            try {
                _ni.BalloonTipTitle = "火影替身灵动岛";
                _ni.BalloonTipText = msg;
                _ni.ShowBalloonTip(2200);
            } catch { }
        }

        private static Icon CreateDiamondIcon() {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp)) {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(235, 16, 24, 38)))
                    g.FillEllipse(bg, 1, 1, 30, 30);
                using (Pen rim = new Pen(Color.FromArgb(220, 74, 222, 128), 2f))
                    g.DrawEllipse(rim, 2, 2, 28, 28);
                PointF[] d = new PointF[] {
                    new PointF(16, 6), new PointF(24, 16), new PointF(16, 26), new PointF(8, 16)
                };
                using (SolidBrush br = new SolidBrush(Color.FromArgb(255, 74, 222, 128)))
                    g.FillPolygon(br, d);
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        public void Dispose() {
            try { _ni.Visible = false; _ni.Dispose(); } catch { }
            try { if (_icon != null) _icon.Dispose(); } catch { }
        }
    }
}
