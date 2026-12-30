using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace HardwareHub
{
    // A separate message loop keeps the card moving while WinUI or WPF initializes.
    internal static class StartupCard
    {
        private static volatile bool dismissed;

        internal static void Start(bool forSetup)
        {
            var thread = new Thread(() =>
            {
                try
                {
                    using var card = new Card(forSetup);
                    if (!dismissed) Application.Run(card);
                }
                catch (Exception ex)
                {
                    // A splash failure must not prevent startup.
                    Debug.WriteLine(ex);
                }
            }) { IsBackground = true, Name = "Startup card" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        internal static void Dismiss() => dismissed = true;

        private sealed class Card : Form
        {
            private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 25 };
            private readonly Stopwatch clock = Stopwatch.StartNew();
            private readonly Font title = new Font("Microsoft YaHei UI", 21, FontStyle.Bold, GraphicsUnit.Pixel);
            private readonly Font subtitle = new Font("Microsoft YaHei UI", 13, GraphicsUnit.Pixel);
            private readonly Font caption = new Font("Consolas", 12, FontStyle.Bold, GraphicsUnit.Pixel);
            private readonly Bitmap icon;
            private readonly float scale;
            private readonly bool animate = SystemInformation.IsMenuAnimationEnabled;

            private readonly bool forSetup;

            public Card(bool forSetup)
            {
                this.forSetup = forSetup;
                using var stream = typeof(StartupCard).Assembly.GetManifestResourceStream("HardwareHub.AppLogo.png")
                    ?? throw new InvalidOperationException("Missing startup icon.");
                using var source = Image.FromStream(stream);
                icon = new Bitmap(source);
                Text = forSetup ? "正在准备安装驱动管理器" : "驱动管理器 · 正在启动中";
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.CenterScreen;
                ShowInTaskbar = false;
                AutoScaleMode = AutoScaleMode.None;
                DoubleBuffered = true;
                BackColor = Color.FromArgb(25, 27, 28);
                using var screen = Graphics.FromHwnd(IntPtr.Zero);
                scale = screen.DpiX / 96f;
                ClientSize = new Size((int)(396 * scale), (int)(154 * scale));
                timer.Tick += (_, _) =>
                {
                    if (dismissed || clock.Elapsed.TotalSeconds >= 45) Close();
                    else if (animate) Invalidate();
                };
                timer.Start();
            }

            protected override bool ShowWithoutActivation => true;

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.ScaleTransform(scale, scale);
                using var signal = new SolidBrush(Color.FromArgb(242, 226, 0));
                using var muted = new SolidBrush(Color.FromArgb(184, 190, 187));
                using var track = new SolidBrush(Color.FromArgb(60, 65, 65));
                using var stripe = new Pen(track, 2);
                g.FillRectangle(signal, 0, 0, 48, 3);
                g.FillRectangle(muted, 48, 0, 12, 3);
                g.FillRectangle(track, 60, 0, 12, 3);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                for (int x = 310; x < 362; x += 7) g.DrawLine(stripe, x, 31, x + 9, 22);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(icon, 26, 49, 56, 56);
                g.DrawString(forSetup ? "// DRIVER MANAGER   /   SETUP" : "// DRIVER MANAGER   /   STARTUP",
                    caption, signal, 24, 20);
                g.DrawString(forSetup ? "正在准备安装程序" : "正在启动中", title, Brushes.WhiteSmoke, 98, 48);
                g.DrawString(forSetup ? "驱动管理器加载中，请稍等…" : "驱动管理器   /   请稍候…", subtitle, muted, 100, 85);

                g.SetClip(new Rectangle(26, 125, 344, 5));
                g.FillRectangle(track, 26, 125, 344, 5);
                double phase = clock.Elapsed.TotalSeconds / 1.45;
                int left = animate ? 26 + (int)(242 * (1 - Math.Cos(phase * Math.PI * 2)) / 2) : 147;
                g.FillRectangle(signal, left, 125, 78, 5);
                g.FillRectangle(signal, left + 82, 125, 10, 5);
                g.FillRectangle(signal, left + 96, 125, 6, 5);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    timer.Dispose();
                    icon.Dispose();
                    caption.Dispose();
                    title.Dispose();
                    subtitle.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
