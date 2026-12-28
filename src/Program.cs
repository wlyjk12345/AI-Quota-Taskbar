using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AIQuotaTaskbar
{
    internal static class Program
    {
        private const string SingleInstanceMutexName = @"Local\AIQuotaTaskbar.SingleInstance";

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Any(x => x == "--probe"))
            {
                RunProbe();
                return;
            }

            bool demoMode = args.Any(x => x == "--demo");
            if (demoMode)
            {
                RunApp(true);
                return;
            }

            bool createdNew;
            using (var mutex = new Mutex(true, SingleInstanceMutexName, out createdNew))
            {
                if (!createdNew) return;
                RunApp(false);
            }
        }

        private static void RunApp(bool demoMode)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new TrayAppContext(demoMode));
        }

        private static void RunProbe()
        {
            using (var cts = new CancellationTokenSource())
            {
                Task<QuotaSnapshot> codexTask = Task.Run(() => Providers.Codex(cts.Token));
                Task<QuotaSnapshot> agyTask = Task.Run(() => Providers.Antigravity("Gemini", cts.Token));
                Task.WaitAll(codexTask, agyTask);
                PrintProbe(codexTask.Result);
                PrintProbe(agyTask.Result);
            }
        }

        private static void PrintProbe(QuotaSnapshot data)
        {
            Console.WriteLine(data.Provider + ": " + (data.Error ?? "OK"));
            foreach (QuotaWindow window in data.Windows)
            {
                Console.WriteLine(
                    "  " + window.Name + ": " + window.Remaining.ToString("0.##") + "% remaining"
                    + (window.Reset.HasValue ? ", reset " + window.Reset.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : ""));
            }
        }
    }

    internal static class Native
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyIcon(IntPtr hIcon);
    }

    internal static class SystemTheme
    {
        internal static bool IsLightTaskbar()
        {
            return ReadPersonalizeFlag("SystemUsesLightTheme", false);
        }

        internal static bool IsLightApp()
        {
            return ReadPersonalizeFlag("AppsUseLightTheme", false);
        }

        private static bool ReadPersonalizeFlag(string valueName, bool fallback)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key == null) return fallback;
                    object raw = key.GetValue(valueName);
                    if (raw == null) return fallback;
                    return Convert.ToInt32(raw) != 0;
                }
            }
            catch
            {
                return fallback;
            }
        }
    }

    internal sealed class AppSettings
    {
        internal string Group = "Gemini";

        internal static string FilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "AIQuotaTaskbar", "settings.txt");
            }
        }

        internal static AppSettings Load()
        {
            var settings = new AppSettings();
            try
            {
                if (!File.Exists(FilePath)) return settings;
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    string[] pair = line.Split(new[] { '=' }, 2);
                    if (pair.Length != 2) continue;
                    if (pair[0] == "group")
                    {
                        settings.Group = pair[1] == "Claude" ? "Claude" : "Gemini";
                    }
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
                File.WriteAllLines(FilePath, new[] { "group=" + Group });
            }
            catch { }
        }
    }

    internal static class TrayIconRenderer
    {
        internal static Color AccentColor(bool isCodex, bool lightSurface)
        {
            if (isCodex) return lightSurface ? Color.FromArgb(2, 132, 199) : Color.FromArgb(40, 199, 231);
            return lightSurface ? Color.FromArgb(124, 58, 237) : Color.FromArgb(151, 92, 230);
        }

        internal static Color StatusColor(double remaining, Color baseAccent)
        {
            if (remaining <= 15) return Color.FromArgb(239, 68, 68);
            if (remaining <= 30) return Color.FromArgb(245, 158, 11);
            return baseAccent;
        }

        internal static Icon RenderNumericIcon(QuotaSnapshot data, bool loading, bool isCodex, bool lightTaskbar)
        {
            int size = Math.Max(32, SystemInformation.SmallIconSize.Width);
            float s = size / 32f;
            QuotaWindow head = data == null ? null : data.Headline;
            bool isStale = data != null && data.Error != null && head != null;

            string text;
            if (head != null)
            {
                int pct = (int)Math.Round(Math.Min(100, Math.Max(0, head.Remaining)));
                text = pct.ToString();
            }
            else
            {
                text = loading ? "··" : "--";
            }

            Color textColor = lightTaskbar
                ? (isStale ? Color.FromArgb(200, 30, 41, 59) : Color.FromArgb(255, 15, 23, 42))
                : (isStale ? Color.FromArgb(205, 226, 232, 240) : Color.FromArgb(255, 248, 250, 252));

            Color trackColor = lightTaskbar
                ? Color.FromArgb(55, 15, 23, 42)
                : Color.FromArgb(65, 255, 255, 255);

            Color baseAccent = AccentColor(isCodex, lightTaskbar);
            Color fillColor = head != null
                ? StatusColor(head.Remaining, baseAccent)
                : Color.FromArgb(135, 148, 163, 184);

            using (var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                float fontPx = text.Length >= 3 ? 14.5f * s : 19.5f * s;
                using (var font = new Font("Segoe UI", fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var brush = new SolidBrush(textColor))
                using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(text, font, brush, new RectangleF(-1f * s, 0f, size + 2f * s, 24f * s), format);
                }

                // Bottom progress indicator bar
                float barX = 2f * s;
                float barY = 25f * s;
                float barW = 28f * s;
                float barH = 5f * s;
                using (var trackPath = CreateRoundRect(barX, barY, barW, barH, 2.2f * s))
                using (var trackBrush = new SolidBrush(trackColor))
                {
                    g.FillPath(trackBrush, trackPath);
                }

                float fillW;
                if (head != null)
                {
                    double clamped = Math.Min(100, Math.Max(0, head.Remaining));
                    fillW = clamped <= 0 ? 0f : Math.Max(4f * s, (float)(barW * clamped / 100.0));
                }
                else
                {
                    fillW = barW * 0.35f;
                }

                if (fillW > 0f)
                {
                    using (var fillPath = CreateRoundRect(barX, barY, fillW, barH, 2.2f * s))
                    using (var fillBrush = new SolidBrush(fillColor))
                    {
                        g.FillPath(fillBrush, fillPath);
                    }
                }

                // Subtle stale indicator dot at top-right when displaying cached value
                if (isStale)
                {
                    using (var dotBrush = new SolidBrush(Color.FromArgb(245, 158, 11)))
                    {
                        g.FillEllipse(dotBrush, 25f * s, 1f * s, 5.5f * s, 5.5f * s);
                    }
                }

                IntPtr hIcon = bitmap.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    Native.DestroyIcon(hIcon);
                }
            }
        }

        internal static GraphicsPath CreateRoundRect(float x, float y, float w, float h, float radius)
        {
            float r = Math.Min(radius, Math.Min(w / 2f, h / 2f));
            float d = r * 2f;
            var path = new GraphicsPath();
            if (d <= 0.1f)
            {
                path.AddRectangle(new RectangleF(x, y, w, h));
                return path;
            }
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class TrayAppContext : ApplicationContext
    {
        private readonly AppSettings settings = AppSettings.Load();
        private readonly bool demo;
        private readonly CancellationTokenSource shutdownCts = new CancellationTokenSource();
        private readonly Control uiInvoker;
        private readonly ContextMenuStrip menu;
        private readonly ToolStripMenuItem geminiMenuItem;
        private readonly ToolStripMenuItem claudeMenuItem;
        private readonly NotifyIcon codexTray;
        private readonly NotifyIcon antigravityTray;
        private readonly DetailFlyoutForm flyout;
        private readonly System.Windows.Forms.Timer refreshTimer;
        private readonly System.Windows.Forms.Timer resumeTimer;
        private readonly System.Windows.Forms.Timer startupRetryTimer;

        private QuotaSnapshot codex;
        private QuotaSnapshot antigravity;
        private bool pollingCodex;
        private bool pollingAntigravity;
        private bool codexRetryUsed;
        private bool antigravityRetryUsed;
        private bool lightTaskbar;
        private bool lightApp;
        private bool disposed;

        internal TrayAppContext(bool demoMode)
        {
            demo = demoMode;
            lightTaskbar = SystemTheme.IsLightTaskbar();
            lightApp = SystemTheme.IsLightApp();

            uiInvoker = new Control();
            IntPtr handle = uiInvoker.Handle;
            if (handle == IntPtr.Zero) throw new InvalidOperationException("Failed to initialize UI invoker.");

            menu = new ContextMenuStrip();
            menu.Items.Add("立即刷新", null, (s, e) => RefreshAll());
            menu.Items.Add("显示详情", null, (s, e) => ShowFlyout(Cursor.Position));

            var groupMenu = new ToolStripMenuItem("Antigravity 显示分组");
            geminiMenuItem = new ToolStripMenuItem("Gemini Models", null, (s, e) => SetAntigravityGroup("Gemini"));
            claudeMenuItem = new ToolStripMenuItem("Claude / GPT models", null, (s, e) => SetAntigravityGroup("Claude"));
            groupMenu.DropDownItems.Add(geminiMenuItem);
            groupMenu.DropDownItems.Add(claudeMenuItem);
            menu.Items.Add(groupMenu);
            menu.Items.Add("打开启动文件夹", null, (s, e) => OpenStartupFolder());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => ExitThread());
            UpdateGroupMenuChecks();

            flyout = new DetailFlyoutForm(RefreshAll);
            flyout.ApplyTheme(lightApp);

            // Create Antigravity tray icon first, then Codex, so Codex appears cleanly alongside it.
            codexTray = CreateTrayIcon();
            antigravityTray = CreateTrayIcon();

            refreshTimer = new System.Windows.Forms.Timer { Interval = 5 * 60 * 1000 };
            refreshTimer.Tick += (s, e) => RefreshAll();

            resumeTimer = new System.Windows.Forms.Timer { Interval = 8000 };
            resumeTimer.Tick += (s, e) => { resumeTimer.Stop(); RefreshAll(); };

            startupRetryTimer = new System.Windows.Forms.Timer { Interval = 20000 };
            startupRetryTimer.Tick += OnStartupRetryTick;

            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;

            if (demo)
            {
                SetDemo();
                flyout.ShowNear(Screen.PrimaryScreen.WorkingArea.Right - 16, Screen.PrimaryScreen.WorkingArea.Bottom);
            }
            else
            {
                UpdateTrayVisuals();
                refreshTimer.Start();
                RefreshAll();
            }
        }

        private NotifyIcon CreateTrayIcon()
        {
            var icon = new NotifyIcon();
            icon.ContextMenuStrip = menu;
            icon.MouseUp += OnTrayMouseUp;
            icon.Visible = true;
            return icon;
        }

        private void OnTrayMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            flyout.ToggleNear(Cursor.Position);
        }

        private void ShowFlyout(Point anchor)
        {
            flyout.UpdateData(codex, antigravity, pollingCodex, pollingAntigravity);
            flyout.ShowNear(anchor.X, anchor.Y);
        }

        private void SetAntigravityGroup(string group)
        {
            if (settings.Group == group) return;
            settings.Group = group;
            settings.Save();
            UpdateGroupMenuChecks();
            if (demo) SetDemo();
            else RefreshAntigravity();
        }

        private void UpdateGroupMenuChecks()
        {
            geminiMenuItem.Checked = settings.Group == "Gemini";
            claudeMenuItem.Checked = settings.Group == "Claude";
        }

        private void SetDemo()
        {
            codex = new QuotaSnapshot { Provider = "Codex", Updated = DateTime.Now };
            codex.Windows.Add(new QuotaWindow { Name = "5h", Remaining = 72, Reset = DateTimeOffset.Now.AddHours(2) });
            codex.Windows.Add(new QuotaWindow { Name = "7d", Remaining = 85, Reset = DateTimeOffset.Now.AddDays(4) });

            antigravity = new QuotaSnapshot
            {
                Provider = "Antigravity",
                Detail = settings.Group == "Claude" ? "Claude / GPT models" : "Gemini Models",
                Updated = DateTime.Now
            };
            antigravity.Windows.Add(new QuotaWindow { Name = "5h", Remaining = 41, Reset = DateTimeOffset.Now.AddHours(4) });
            antigravity.Windows.Add(new QuotaWindow { Name = "7d", Remaining = 63, Reset = DateTimeOffset.Now.AddDays(5) });
            UpdateTrayVisuals();
        }

        private void RefreshAll()
        {
            if (demo) { SetDemo(); return; }
            RefreshCodex();
            RefreshAntigravity();
        }

        private static void OpenStartupFolder()
        {
            try
            {
                string startupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                if (!Directory.Exists(startupDir)) return;
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + startupDir + "\"") { UseShellExecute = true });
            }
            catch { }
        }

        private void ScheduleStartupRetry()
        {
            if (demo || disposed) return;
            if (!startupRetryTimer.Enabled) startupRetryTimer.Start();
        }

        private void OnStartupRetryTick(object sender, EventArgs e)
        {
            startupRetryTimer.Stop();
            if (demo || disposed) return;
            if (codex == null || codex.Windows.Count == 0) RefreshCodex();
            if (antigravity == null || antigravity.Windows.Count == 0) RefreshAntigravity();
        }

        private static bool ShouldRetryAtStartup(QuotaSnapshot fresh)
        {
            if (fresh == null || fresh.Windows.Count > 0) return false;
            if (!string.IsNullOrEmpty(fresh.Error) && fresh.Error.StartsWith("找不到", StringComparison.Ordinal)) return false;
            return true;
        }

        private void RefreshCodex()
        {
            if (pollingCodex || disposed) return;
            pollingCodex = true;
            UpdateTrayVisuals();
            CancellationToken token = shutdownCts.Token;

            Task.Run(() =>
            {
                QuotaSnapshot fresh = Providers.Codex(token);
                PostToUi(() =>
                {
                    codex = KeepOrReplace(codex, fresh);
                    pollingCodex = false;
                    if (!codexRetryUsed)
                    {
                        codexRetryUsed = true;
                        if (ShouldRetryAtStartup(fresh)) ScheduleStartupRetry();
                    }
                    UpdateTrayVisuals();
                });
            });
        }

        private void RefreshAntigravity()
        {
            if (pollingAntigravity || disposed) return;
            pollingAntigravity = true;
            string group = settings.Group;
            UpdateTrayVisuals();
            CancellationToken token = shutdownCts.Token;

            Task.Run(() =>
            {
                QuotaSnapshot fresh = Providers.Antigravity(group, token);
                PostToUi(() =>
                {
                    antigravity = KeepOrReplace(antigravity, fresh);
                    pollingAntigravity = false;
                    if (!antigravityRetryUsed)
                    {
                        antigravityRetryUsed = true;
                        if (ShouldRetryAtStartup(fresh)) ScheduleStartupRetry();
                    }
                    UpdateTrayVisuals();
                });
            });
        }

        private static QuotaSnapshot KeepOrReplace(QuotaSnapshot old, QuotaSnapshot fresh)
        {
            if (fresh.Windows.Count > 0
                || old == null
                || old.Windows.All(x => x.Reset.HasValue && x.Reset.Value < DateTimeOffset.Now))
            {
                return fresh;
            }
            old.Error = "上次数据；" + fresh.Error;
            return old;
        }

        private void UpdateTrayVisuals()
        {
            if (disposed) return;
            ReplaceIcon(codexTray, TrayIconRenderer.RenderNumericIcon(codex, pollingCodex, true, lightTaskbar));
            ReplaceIcon(antigravityTray, TrayIconRenderer.RenderNumericIcon(antigravity, pollingAntigravity, false, lightTaskbar));
            codexTray.Text = FormatTooltip("Codex", codex, pollingCodex);
            antigravityTray.Text = FormatTooltip("Antigravity", antigravity, pollingAntigravity);
            flyout.UpdateData(codex, antigravity, pollingCodex, pollingAntigravity);
        }

        private static void ReplaceIcon(NotifyIcon tray, Icon next)
        {
            Icon old = tray.Icon;
            tray.Icon = next;
            if (old != null) old.Dispose();
        }

        private static string FormatTooltip(string name, QuotaSnapshot data, bool loading)
        {
            string text;
            QuotaWindow head = data == null ? null : data.Headline;
            if (head != null)
            {
                string pct = Math.Round(head.Remaining).ToString("0") + "%";
                string stale = data.Error != null ? "*" : "";
                QuotaWindow second = data.Windows.FirstOrDefault(w => w != head);
                if (second != null)
                {
                    string secPct = Math.Round(second.Remaining).ToString("0") + "%";
                    string secReset = second.Reset.HasValue
                        ? " (" + DetailFlyoutForm.FormatCountdown(second.Reset.Value) + ")"
                        : "";
                    text = name + " · " + head.Name + " " + pct + stale + " | " + second.Name + " " + secPct + secReset;
                }
                else
                {
                    string reset = head.Reset.HasValue
                        ? " (重置 " + head.Reset.Value.ToLocalTime().ToString("HH:mm") + ")"
                        : "";
                    text = name + " · " + head.Name + " " + pct + stale + reset;
                }
            }
            else if (loading)
            {
                text = name + " · 正在读取额度…";
            }
            else
            {
                text = name + " · 暂不可用 (点击查看详情)";
            }

            // NotifyIcon.Text in .NET Framework throws if longer than 63 chars.
            if (text.Length > 63) text = text.Substring(0, 62) + "…";
            return text;
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color) return;
            PostToUi(() =>
            {
                bool nextTaskbar = SystemTheme.IsLightTaskbar();
                bool nextApp = SystemTheme.IsLightApp();
                if (nextTaskbar == lightTaskbar && nextApp == lightApp) return;
                lightTaskbar = nextTaskbar;
                lightApp = nextApp;
                flyout.ApplyTheme(lightApp);
                UpdateTrayVisuals();
            });
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (demo || e.Mode != PowerModes.Resume) return;
            PostToUi(() =>
            {
                resumeTimer.Stop();
                resumeTimer.Start();
            });
        }

        private void PostToUi(Action action)
        {
            if (disposed) return;
            try
            {
                if (uiInvoker.IsHandleCreated && !uiInvoker.IsDisposed)
                {
                    uiInvoker.BeginInvoke((Action)(() =>
                    {
                        if (!disposed) action();
                    }));
                }
            }
            catch { }
        }

        protected override void ExitThreadCore()
        {
            Cleanup();
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Cleanup();
            base.Dispose(disposing);
        }

        private void Cleanup()
        {
            if (disposed) return;
            disposed = true;

            try { shutdownCts.Cancel(); } catch { }
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;

            refreshTimer.Stop();
            refreshTimer.Dispose();
            resumeTimer.Stop();
            resumeTimer.Dispose();
            startupRetryTimer.Stop();
            startupRetryTimer.Dispose();

            DisposeTray(codexTray);
            DisposeTray(antigravityTray);

            flyout.Close();
            flyout.Dispose();
            menu.Dispose();
            uiInvoker.Dispose();
            settings.Save();
            shutdownCts.Dispose();
        }

        private static void DisposeTray(NotifyIcon tray)
        {
            if (tray == null) return;
            tray.Visible = false;
            Icon old = tray.Icon;
            tray.Icon = null;
            if (old != null) old.Dispose();
            tray.Dispose();
        }
    }

    internal sealed class DetailFlyoutForm : Form
    {
        private readonly Action onRefreshRequested;
        private QuotaSnapshot codex;
        private QuotaSnapshot antigravity;
        private bool pollingCodex;
        private bool pollingAntigravity;
        private bool lightTheme;
        private DateTime lastDeactivatedUtc = DateTime.MinValue;
        private RectangleF refreshButtonRect = RectangleF.Empty;
        private bool hoverRefresh;

        internal DetailFlyoutForm(Action refreshAction)
        {
            onRefreshRequested = refreshAction;
            Text = "AI Quota Taskbar";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            KeyPreview = true;

            Deactivate += (s, e) =>
            {
                lastDeactivatedUtc = DateTime.UtcNow;
                Hide();
            };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) Hide();
            };
            MouseMove += (s, e) =>
            {
                bool hit = refreshButtonRect.Contains(e.Location);
                if (hit != hoverRefresh)
                {
                    hoverRefresh = hit;
                    Cursor = hit ? Cursors.Hand : Cursors.Default;
                    Invalidate();
                }
            };
            MouseLeave += (s, e) =>
            {
                if (hoverRefresh)
                {
                    hoverRefresh = false;
                    Cursor = Cursors.Default;
                    Invalidate();
                }
            };
            MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left && refreshButtonRect.Contains(e.Location))
                {
                    onRefreshRequested();
                }
            };
            DoubleClick += (s, e) => onRefreshRequested();
        }

        internal void ApplyTheme(bool light)
        {
            lightTheme = light;
            Invalidate();
        }

        internal void UpdateData(QuotaSnapshot first, QuotaSnapshot second, bool loadingFirst, bool loadingSecond)
        {
            codex = first;
            antigravity = second;
            pollingCodex = loadingFirst;
            pollingAntigravity = loadingSecond;
            Invalidate();
        }

        internal void ToggleNear(Point cursor)
        {
            if (Visible)
            {
                Hide();
                return;
            }
            // Clicking the tray icon while the flyout is open triggers Deactivate first;
            // suppress immediate reopen so one click cleanly toggles closed.
            if ((DateTime.UtcNow - lastDeactivatedUtc).TotalMilliseconds < 250) return;
            ShowNear(cursor.X, cursor.Y);
        }

        internal void ShowNear(int anchorX, int anchorY)
        {
            Screen screen = Screen.FromPoint(new Point(anchorX, anchorY));
            Rectangle work = screen.WorkingArea;
            float scale = GetDpiScale();
            int width = (int)Math.Round(372 * scale);
            int height = (int)Math.Round(186 * scale);
            Size = new Size(width, height);

            int margin = (int)Math.Round(10 * scale);
            int x = anchorX - width / 2;
            x = Math.Max(work.Left + margin, Math.Min(x, work.Right - width - margin));
            int y = work.Bottom - height - margin;
            if (y < work.Top + margin) y = work.Top + margin;

            Location = new Point(x, y);
            Show();
            Activate();
            Invalidate();
        }

        private float GetDpiScale()
        {
            using (Graphics g = CreateGraphics())
            {
                return Math.Max(1f, g.DpiX / 96f);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float s = Math.Max(1f, g.DpiX / 96f);

            Color bg = lightTheme ? Color.FromArgb(248, 250, 252) : Color.FromArgb(28, 38, 53);
            Color border = lightTheme ? Color.FromArgb(203, 213, 225) : Color.FromArgb(74, 90, 110);
            Color divider = lightTheme ? Color.FromArgb(226, 232, 240) : Color.FromArgb(56, 70, 88);
            Color titleColor = lightTheme ? Color.FromArgb(15, 23, 42) : Color.FromArgb(248, 250, 252);
            Color mutedColor = lightTheme ? Color.FromArgb(100, 116, 139) : Color.FromArgb(186, 200, 216);
            Color trackColor = lightTheme ? Color.FromArgb(226, 232, 240) : Color.FromArgb(55, 68, 86);

            using (var bgBrush = new SolidBrush(bg))
            using (var borderPen = new Pen(border, Math.Max(1f, s)))
            {
                g.FillRectangle(bgBrush, ClientRectangle);
                g.DrawRectangle(borderPen, 0.5f, 0.5f, Width - 1f, Height - 1f);
            }

            float pad = 14f * s;
            float contentW = Width - pad * 2f;

            DrawProviderSection(g, s, pad, 12f * s, contentW, "Codex", codex, pollingCodex, true, titleColor, mutedColor, trackColor);
            using (var pen = new Pen(divider, Math.Max(1f, s)))
            {
                g.DrawLine(pen, pad, 80f * s, Width - pad, 80f * s);
            }
            DrawProviderSection(g, s, pad, 88f * s, contentW, "Antigravity", antigravity, pollingAntigravity, false, titleColor, mutedColor, trackColor);

            using (var pen = new Pen(divider, Math.Max(1f, s)))
            {
                g.DrawLine(pen, pad, 154f * s, Width - pad, 154f * s);
            }

            // Footer: last update time + clickable Refresh button
            string footer = FormatFooter();
            using (var footerFont = new Font("Segoe UI", 11.5f * s, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var mutedBrush = new SolidBrush(mutedColor))
            {
                g.DrawString(footer, footerFont, mutedBrush, new RectangleF(pad, 161f * s, contentW - 64f * s, 20f * s));
            }

            refreshButtonRect = new RectangleF(Width - pad - 58f * s, 159f * s, 58f * s, 21f * s);
            Color btnBg = hoverRefresh
                ? (lightTheme ? Color.FromArgb(226, 232, 240) : Color.FromArgb(52, 66, 86))
                : Color.Transparent;
            if (btnBg != Color.Transparent)
            {
                using (var path = TrayIconRenderer.CreateRoundRect(refreshButtonRect.X, refreshButtonRect.Y, refreshButtonRect.Width, refreshButtonRect.Height, 5f * s))
                using (var brush = new SolidBrush(btnBg))
                {
                    g.FillPath(brush, path);
                }
            }
            using (var btnFont = new Font("Segoe UI", 11.5f * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var btnBrush = new SolidBrush(TrayIconRenderer.AccentColor(true, lightTheme)))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                string label = (pollingCodex || pollingAntigravity) ? "刷新中…" : "立即刷新";
                g.DrawString(label, btnFont, btnBrush, refreshButtonRect, center);
            }
        }

        internal static string FormatCountdown(DateTimeOffset reset)
        {
            TimeSpan delta = reset - DateTimeOffset.Now;
            if (delta.TotalMinutes < 1) return "即将重置";
            if (delta.TotalDays >= 1) return ((int)delta.TotalDays) + "天" + delta.Hours + "时";
            if (delta.TotalHours >= 1) return delta.Hours + "时" + delta.Minutes + "分";
            return Math.Max(1, (int)Math.Ceiling(delta.TotalMinutes)) + "分";
        }

        private static string ShortGroupLabel(string detail)
        {
            if (string.IsNullOrEmpty(detail)) return null;
            if (detail.IndexOf("Gemini", StringComparison.OrdinalIgnoreCase) >= 0) return "Gemini";
            if (detail.IndexOf("Claude", StringComparison.OrdinalIgnoreCase) >= 0) return "Claude/GPT";
            return detail;
        }

        private void DrawProviderSection(
            Graphics g, float s, float x, float y, float width,
            string name, QuotaSnapshot data, bool loading, bool isCodex,
            Color titleColor, Color mutedColor, Color trackColor)
        {
            QuotaWindow head = data == null ? null : data.Headline;
            Color accent = TrayIconRenderer.AccentColor(isCodex, lightTheme);

            using (var titleFont = new Font("Segoe UI", 13f * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var bodyFont = new Font("Segoe UI", 12f * s, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var subFont = new Font("Segoe UI", 11.5f * s, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var titleBrush = new SolidBrush(titleColor))
            using (var mutedBrush = new SolidBrush(mutedColor))
            using (var rightAlign = new StringFormat { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var leftClip = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                string groupTag = data == null ? null : ShortGroupLabel(data.Detail);
                string heading = string.IsNullOrEmpty(groupTag) ? name : (name + " · " + groupTag);
                g.DrawString(heading, titleFont, titleBrush, new RectangleF(x, y, 162f * s, 20f * s), leftClip);

                string rightText;
                if (head != null)
                {
                    string pct = head.Name + " " + Math.Round(head.Remaining).ToString("0") + "%";
                    if (data.Error != null) pct += "*";
                    string reset = head.Reset.HasValue ? " · 重置 " + head.Reset.Value.ToLocalTime().ToString("MM-dd HH:mm") : "";
                    rightText = pct + reset;
                }
                else
                {
                    rightText = loading ? "读取中…" : "不可用";
                }
                g.DrawString(rightText, bodyFont, mutedBrush, new RectangleF(x + 164f * s, y + 1f * s, width - 164f * s, 18f * s), rightAlign);

                // Progress bar
                float barY = y + 24f * s;
                float barH = 6f * s;
                using (var trackPath = TrayIconRenderer.CreateRoundRect(x, barY, width, barH, 3f * s))
                using (var trackBrush = new SolidBrush(trackColor))
                {
                    g.FillPath(trackBrush, trackPath);
                }

                if (head != null)
                {
                    double clamped = Math.Min(100, Math.Max(0, head.Remaining));
                    float fillW = (float)(width * clamped / 100.0);
                    if (fillW > 0.5f)
                    {
                        using (var fillPath = TrayIconRenderer.CreateRoundRect(x, barY, Math.Max(barH, fillW), barH, 3f * s))
                        using (var fillBrush = new SolidBrush(TrayIconRenderer.StatusColor(head.Remaining, accent)))
                        {
                            g.FillPath(fillBrush, fillPath);
                        }
                    }
                }

                // Secondary line (7d quota + exact reset date/time & countdown, or error description)
                if (head == null)
                {
                    string errText = loading ? "正在查询官方 CLI…" : (data != null && !string.IsNullOrEmpty(data.Error) ? data.Error : "未返回额度数据");
                    g.DrawString(errText, subFont, mutedBrush, new RectangleF(x, y + 36f * s, width, 18f * s), leftClip);
                }
                else
                {
                    QuotaWindow second = data.Windows.FirstOrDefault(w => w != head);
                    if (second != null)
                    {
                        string leftSub = second.Name + " " + Math.Round(second.Remaining).ToString("0") + "% 剩余";
                        string rightSub = "";
                        if (second.Reset.HasValue)
                        {
                            string prefix = data.Error != null ? "缓存 · 重置 " : "重置 ";
                            rightSub = prefix + second.Reset.Value.ToLocalTime().ToString("MM-dd HH:mm")
                                + " (" + FormatCountdown(second.Reset.Value) + ")";
                        }
                        else if (data.Error != null)
                        {
                            rightSub = data.Error;
                        }
                        else if (second.Remaining >= 100)
                        {
                            rightSub = "满额";
                        }

                        g.DrawString(leftSub, subFont, mutedBrush, new RectangleF(x, y + 36f * s, 118f * s, 18f * s), leftClip);
                        if (!string.IsNullOrEmpty(rightSub))
                        {
                            g.DrawString(rightSub, subFont, mutedBrush, new RectangleF(x + 114f * s, y + 36f * s, width - 114f * s, 18f * s), rightAlign);
                        }
                    }
                    else if (data.Error != null)
                    {
                        g.DrawString(data.Error, subFont, mutedBrush, new RectangleF(x, y + 36f * s, width, 18f * s), leftClip);
                    }
                }
            }
        }

        private string FormatFooter()
        {
            DateTime? latest = null;
            if (codex != null) latest = codex.Updated;
            if (antigravity != null && (!latest.HasValue || antigravity.Updated > latest.Value)) latest = antigravity.Updated;
            if (!latest.HasValue) return "首次读取中…";
            return "更新于 " + latest.Value.ToString("HH:mm:ss") + " · 每 5 分钟自动刷新";
        }
    }
}
