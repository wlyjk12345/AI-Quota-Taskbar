using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AIQuotaTaskbar
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Any(x => x == "--probe"))
            {
                PrintProbe(Providers.Codex());
                PrintProbe(Providers.Antigravity("Gemini"));
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new QuotaForm(args.Any(x => x == "--demo")));
        }

        private static void PrintProbe(QuotaSnapshot data)
        {
            Console.WriteLine(data.Provider + ": " + (data.Error ?? "OK"));
            foreach (QuotaWindow window in data.Windows)
                Console.WriteLine("  " + window.Name + ": " + window.Remaining.ToString("0.##") + "% remaining" + (window.Reset.HasValue ? ", reset " + window.Reset.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : ""));
        }
    }

    internal sealed class AppSettings
    {
        internal int Offset = 205;
        internal bool Visible = true;
        internal string Group = "Gemini";
        internal static string FilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AIQuotaTaskbar", "settings.txt"); } }
        internal static AppSettings Load()
        {
            var settings = new AppSettings();
            try
            {
                foreach (string line in System.IO.File.ReadAllLines(FilePath))
                {
                    string[] pair = line.Split(new[] { '=' }, 2);
                    if (pair.Length != 2) continue;
                    int n;
                    if (pair[0] == "offset" && int.TryParse(pair[1], out n)) settings.Offset = Math.Max(0, n);
                    if (pair[0] == "visible") settings.Visible = pair[1] == "true";
                    if (pair[0] == "group") settings.Group = pair[1] == "Claude" ? "Claude" : "Gemini";
                }
            }
            catch { }
            return settings;
        }
        internal void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                System.IO.File.WriteAllLines(FilePath, new[] { "offset=" + Offset, "visible=" + Visible.ToString().ToLowerInvariant(), "group=" + Group });
            }
            catch { }
        }
    }

    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)] internal struct RECT { internal int Left, Top, Right, Bottom; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr FindWindow(string className, string windowName);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetWindowRect(IntPtr window, out RECT rect);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr window, uint command);
        internal const int WS_EX_TOOLWINDOW = 0x80;
        internal const int WS_EX_NOACTIVATE = 0x08000000;
        internal static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        internal const uint SWP_NOSIZE = 0x0001;
        internal const uint SWP_NOMOVE = 0x0002;
        internal const uint SWP_NOACTIVATE = 0x0010;
        internal const uint GW_HWNDPREV = 3;

        internal static bool IsAbove(IntPtr candidate, IntPtr window)
        {
            IntPtr current = GetWindow(window, GW_HWNDPREV);
            for (int i = 0; current != IntPtr.Zero && i < 512; i++)
            {
                if (current == candidate) return true;
                current = GetWindow(current, GW_HWNDPREV);
            }
            return false;
        }
    }

    internal sealed class QuotaForm : Form
    {
        private readonly AppSettings settings = AppSettings.Load();
        private readonly bool demo;
        private readonly NotifyIcon tray;
        private readonly DetailForm detail;
        private readonly Timer layoutTimer;
        private readonly Timer refreshTimer;
        private readonly uint taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        private QuotaSnapshot codex;
        private QuotaSnapshot antigravity;
        private bool polling;
        private bool dragging;
        private int dragStartX;
        private int formStartX;
        private bool aboveTaskbar;
        private bool taskbarLayerFallback;

        internal QuotaForm(bool demoMode)
        {
            demo = demoMode;
            Text = "AI Quota Taskbar";
            Width = 326; Height = 50;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = demo;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(25, 34, 48);
            DoubleBuffered = true;
            detail = new DetailForm();
            tray = new NotifyIcon();
            tray.Icon = CreateIcon();
            tray.Text = "AI Quota Taskbar";
            tray.Visible = true;
            tray.ContextMenuStrip = MakeMenu();
            tray.MouseClick += (sender, e) => { if (e.Button == MouseButtons.Left) ToggleVisible(); };
            MouseEnter += (sender, e) => ShowDetail();
            MouseLeave += (sender, e) => { if (!dragging) detail.Hide(); };
            MouseDown += OnDragStart;
            MouseMove += OnDragMove;
            MouseUp += OnDragEnd;
            DoubleClick += (sender, e) => RefreshNow();
            layoutTimer = new Timer { Interval = 2000 };
            layoutTimer.Tick += (sender, e) => { PositionWidget(); if (detail.Visible && !Bounds.Contains(Cursor.Position) && !detail.Bounds.Contains(Cursor.Position)) detail.Hide(); };
            layoutTimer.Start();
            refreshTimer = new Timer { Interval = 5 * 60 * 1000 };
            refreshTimer.Tick += (sender, e) => RefreshNow();
            refreshTimer.Start();
            Shown += (sender, e) => { PositionWidget(); if (demo) SetDemo(); else RefreshNow(); };
            FormClosed += (sender, e) => { tray.Visible = false; tray.Dispose(); detail.Close(); settings.Save(); };
        }

        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; if (!demo) p.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE; return p; }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if ((uint)m.Msg == taskbarCreated) PositionWidget();
        }

        private void SetDemo()
        {
            codex = new QuotaSnapshot { Provider = "Codex", Updated = DateTime.Now };
            codex.Windows.Add(new QuotaWindow { Name = "5h", Remaining = 72, Reset = DateTimeOffset.Now.AddHours(2) });
            codex.Windows.Add(new QuotaWindow { Name = "7d", Remaining = 85, Reset = DateTimeOffset.Now.AddDays(4) });
            antigravity = new QuotaSnapshot { Provider = "Antigravity", Detail = "Gemini Models", Updated = DateTime.Now };
            antigravity.Windows.Add(new QuotaWindow { Name = "5h", Remaining = 41, Reset = DateTimeOffset.Now.AddHours(4) });
            antigravity.Windows.Add(new QuotaWindow { Name = "7d", Remaining = 63, Reset = DateTimeOffset.Now.AddDays(5) });
            Invalidate();
        }

        private ContextMenuStrip MakeMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("立即刷新", null, (sender, e) => RefreshNow());
            menu.Items.Add("显示 / 隐藏", null, (sender, e) => ToggleVisible());
            var group = new ToolStripMenuItem("Antigravity 显示分组");
            group.DropDownItems.Add("Gemini Models", null, (sender, e) => { settings.Group = "Gemini"; settings.Save(); RefreshNow(); });
            group.DropDownItems.Add("Claude / GPT models", null, (sender, e) => { settings.Group = "Claude"; settings.Save(); RefreshNow(); });
            menu.Items.Add(group);
            menu.Items.Add("移回左侧默认位置", null, (sender, e) => { settings.Offset = 205; settings.Save(); PositionWidget(); });
            menu.Items.Add("开机启动", null, (sender, e) => ToggleStartup());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, (sender, e) => Close());
            return menu;
        }

        private void ToggleStartup()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    if (key.GetValue("AIQuotaTaskbar") != null) key.DeleteValue("AIQuotaTaskbar", false);
                    else key.SetValue("AIQuotaTaskbar", "\"" + Application.ExecutablePath + "\"");
                }
            }
            catch { }
        }

        private void ToggleVisible()
        {
            settings.Visible = !settings.Visible;
            settings.Save();
            PositionWidget();
        }

        private void RefreshNow()
        {
            if (demo) { SetDemo(); return; }
            if (polling) return;
            polling = true;
            System.Threading.Tasks.Task.Run(() =>
            {
                var first = Providers.Codex();
                var second = Providers.Antigravity(settings.Group);
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        codex = KeepOrReplace(codex, first);
                        antigravity = KeepOrReplace(antigravity, second);
                        polling = false;
                        Invalidate();
                        if (detail.Visible) detail.UpdateData(codex, antigravity);
                    }));
                }
                catch { }
            });
            Invalidate();
        }

        private static QuotaSnapshot KeepOrReplace(QuotaSnapshot old, QuotaSnapshot fresh)
        {
            if (fresh.Windows.Count > 0 || old == null || old.Windows.All(x => x.Reset.HasValue && x.Reset.Value < DateTimeOffset.Now)) return fresh;
            old.Error = "上次数据；" + fresh.Error;
            return old;
        }

        private void PositionWidget()
        {
            IntPtr taskbar = Native.FindWindow("Shell_TrayWnd", null);
            Native.RECT rect;
            if (taskbar == IntPtr.Zero || !Native.GetWindowRect(taskbar, out rect)) return;
            int barWidth = rect.Right - rect.Left;
            int barHeight = rect.Bottom - rect.Top;
            if (barWidth < 400 || barHeight < 36) { if (Visible) Hide(); return; }
            int alignment = 1;
            try { using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced")) { if (key != null && key.GetValue("TaskbarAl") != null) alignment = Convert.ToInt32(key.GetValue("TaskbarAl")); } } catch { }
            if (!taskbarLayerFallback && Visible && Native.IsAbove(taskbar, Handle)) taskbarLayerFallback = true;
            // The left side has no reserved widget slot. Leave a conservative gap
            // before centered app buttons, and avoid the Start button when left-aligned.
            aboveTaskbar = barWidth > barHeight &&
                (taskbarLayerFallback || alignment == 0 || settings.Offset + Width + 12 > barWidth / 2 - 300);
            int x = rect.Left + (aboveTaskbar ? 8 : settings.Offset);
            x = Math.Max(rect.Left + 4, Math.Min(x, rect.Right - Width - 4));
            int y = aboveTaskbar ? rect.Top - Height - 4 : rect.Top + Math.Max(0, (barHeight - Height) / 2);
            if (Location.X != x || Location.Y != y) Location = new Point(x, y);
            if (settings.Visible && !Visible) Show();
            if (!settings.Visible && Visible) Hide();
            // Explorer can put its taskbar above other topmost windows when focus changes.
            // Restore this widget's place without moving it or taking keyboard focus.
            if (settings.Visible && Visible)
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            if (detail.Visible) detail.Location = new Point(Left, Top - detail.Height - 7);
        }

        private void OnDragStart(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            dragging = true; dragStartX = Cursor.Position.X; formStartX = Left; detail.Hide();
        }
        private void OnDragMove(object sender, MouseEventArgs e)
        {
            if (!dragging || aboveTaskbar) return;
            Left = formStartX + Cursor.Position.X - dragStartX;
        }
        private void OnDragEnd(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            Native.RECT rect;
            if (Native.GetWindowRect(Native.FindWindow("Shell_TrayWnd", null), out rect)) settings.Offset = Math.Max(0, Left - rect.Left);
            settings.Save();
            PositionWidget();
        }

        private void ShowDetail()
        {
            if (dragging) return;
            detail.UpdateData(codex, antigravity);
            detail.Location = new Point(Left, Top - detail.Height - 7);
            detail.Show();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Color.FromArgb(27, 36, 50))) e.Graphics.FillRectangle(bg, ClientRectangle);
            DrawCard(e.Graphics, 4, "Codex", codex, Color.FromArgb(40, 199, 231));
            DrawCard(e.Graphics, 165, "Antigravity", antigravity, Color.FromArgb(151, 92, 230));
        }

        private void DrawCard(Graphics g, int x, string label, QuotaSnapshot data, Color accent)
        {
            var box = new Rectangle(x, 3, 156, 44);
            using (var path = RoundRect(box, 9))
            using (var fill = new SolidBrush(Color.FromArgb(38, 49, 63)))
            using (var stroke = new Pen(Color.FromArgb(65, 76, 92))) { g.FillPath(fill, path); g.DrawPath(stroke, path); }
            using (var font = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (var brush = new SolidBrush(Color.White)) g.DrawString(label, font, brush, x + 10, 7);
            QuotaWindow quota = data == null ? null : data.Headline;
            string value = quota == null ? (polling && data == null ? "···" : "--") : Math.Round(quota.Remaining).ToString("0") + "%";
            using (var font = new Font("Segoe UI", 9f, FontStyle.Regular))
            using (var brush = new SolidBrush(Color.FromArgb(224, 230, 237)))
            using (var format = new StringFormat { Alignment = StringAlignment.Far }) g.DrawString(value + (data != null && data.Error != null && quota != null ? "*" : ""), font, brush, new RectangleF(x + 100, 7, 46, 18), format);
            using (var back = new SolidBrush(Color.FromArgb(70, 82, 96))) g.FillRectangle(back, x + 10, 33, 136, 5);
            if (quota != null)
            {
                using (var front = new SolidBrush(accent)) g.FillRectangle(front, x + 10, 33, (int)Math.Round(136 * Math.Min(100, Math.Max(0, quota.Remaining)) / 100), 5);
            }
        }

        internal static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private static Icon CreateIcon()
        {
            using (var bitmap = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(Color.FromArgb(45, 129, 214))) g.FillEllipse(b, 1, 1, 30, 30);
                using (var f = new Font("Segoe UI", 15, FontStyle.Bold))
                using (var b = new SolidBrush(Color.White)) g.DrawString("Q", f, b, 6, 2);
                return (Icon)Icon.FromHandle(bitmap.GetHicon()).Clone();
            }
        }
    }

    internal sealed class DetailForm : Form
    {
        private QuotaSnapshot codex;
        private QuotaSnapshot antigravity;
        internal DetailForm()
        {
            Width = 326; Height = 124;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
        }
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE; return p; } }
        protected override bool ShowWithoutActivation { get { return true; } }
        internal void UpdateData(QuotaSnapshot first, QuotaSnapshot second) { codex = first; antigravity = second; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = QuotaForm.RoundRect(new Rectangle(1, 1, Width - 3, Height - 3), 11))
            using (var bg = new SolidBrush(Color.FromArgb(28, 38, 53)))
            using (var border = new Pen(Color.FromArgb(81, 96, 113))) { e.Graphics.FillPath(bg, path); e.Graphics.DrawPath(border, path); }
            DrawLines(e.Graphics, "Codex", codex, 12);
            using (var pen = new Pen(Color.FromArgb(70, 83, 99))) e.Graphics.DrawLine(pen, 14, 61, Width - 14, 61);
            DrawLines(e.Graphics, "Antigravity", antigravity, 68);
        }
        private static void DrawLines(Graphics g, string name, QuotaSnapshot data, int y)
        {
            using (var title = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (var normal = new Font("Segoe UI", 8.5f))
            using (var white = new SolidBrush(Color.White))
            using (var muted = new SolidBrush(Color.FromArgb(195, 207, 220)))
            {
                g.DrawString(name, title, white, 14, y);
                if (data == null) { g.DrawString("读取中…", normal, muted, 112, y); return; }
                var head = data.Headline;
                if (head == null) { g.DrawString(data.Error ?? "额度不可用", normal, muted, 112, y); return; }
                g.DrawString(head.Name + "  " + Math.Round(head.Remaining).ToString("0") + "% 剩余", normal, muted, 112, y);
                g.DrawString(head.Reset.HasValue ? "重置 " + head.Reset.Value.ToLocalTime().ToString("MM-dd HH:mm") : "重置时间未提供", normal, muted, 217, y);
                QuotaWindow second = data.Windows.FirstOrDefault(x => x != head);
                string sub = second == null ? (data.Detail ?? "") : second.Name + "  " + Math.Round(second.Remaining).ToString("0") + "% 剩余";
                if (data.Error != null) sub += " · 数据可能已过期";
                g.DrawString(sub, normal, muted, 14, y + 26);
            }
        }
    }
}
