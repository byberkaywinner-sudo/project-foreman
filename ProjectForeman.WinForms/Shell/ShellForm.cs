using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.WinForms.Controls;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Shell
{
    /// <summary>
    /// Ana pencere kabuğu: kenar çubuğu, başlık, içerik alanı. Yalnızca görünüm modellerini alır; pipeline'ı
    /// bilmez. Uygulama mantığı <c>Services.AppHost</c> içindedir.
    /// </summary>
    public sealed class ShellForm : Form
    {
        private readonly Sidebar _sidebar;
        private readonly HeaderBar _header;
        private readonly Panel _host;
        private readonly Dictionary<AppPage, PageView> _pages = new Dictionary<AppPage, PageView>();
        private readonly Timer _clock = new Timer { Interval = 1000 };
        private RunBadgeViewModel _badge = RunBadgeViewModel.Idle();

        public ShellForm()
        {
            Text = Branding.WindowTitle;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            Font = UiFonts.Body;
            BackColor = Palette.Window;
            ForeColor = Palette.Text;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1360, 860);
            MinimumSize = new Size(1080, 740);
            DoubleBuffered = true;
            KeyPreview = true;

            _host = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window, Padding = new Padding(28, 4, 28, 22) };
            _header = new HeaderBar { Dock = DockStyle.Top, Height = 78 };
            var content = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window };
            content.Controls.Add(_host);
            content.Controls.Add(_header);

            _sidebar = new Sidebar { Dock = DockStyle.Left, Width = 236 };
            _sidebar.NavigateRequested += (s, page) => Navigate(page);

            Controls.Add(content);
            Controls.Add(_sidebar);

            _clock.Tick += (s, e) => _header.RefreshElapsed(_badge);
        }

        public AppPage CurrentPage { get; private set; } = AppPage.Dashboard;

        public event EventHandler<AppPage>? PageChanged;

        /// <summary>Kapatma onayı (ör. görev çalışırken). Null veya true = kapatılabilir.</summary>
        public Func<bool>? ConfirmClose { get; set; }

        public void RegisterPage(AppPage page, PageView view)
        {
            _pages[page] = view;
            view.Visible = false;
            _host.Controls.Add(view);
        }

        public PageView? GetPage(AppPage page)
        {
            PageView? v;
            return _pages.TryGetValue(page, out v) ? v : null;
        }

        public void Navigate(AppPage page)
        {
            PageView? target;
            if (!_pages.TryGetValue(page, out target)) return;
            SuspendLayout();
            foreach (var kv in _pages) kv.Value.Visible = kv.Key == page;
            ResumeLayout(true);
            CurrentPage = page;
            _sidebar.Select(page);
            _header.SetTitle(target.Title, target.Subtitle);
            target.OnShown();
            PageChanged?.Invoke(this, page);
        }

        public void SetRunBadge(RunBadgeViewModel badge)
        {
            _badge = badge ?? RunBadgeViewModel.Idle();
            _header.RefreshElapsed(_badge);
            _clock.Enabled = _badge.IsRunning;
            _sidebar.SetIndicator(AppPage.Workflow, _badge.IsRunning ? Palette.Running : (Color?)null);
        }

        public void SetConnection(ConnectionViewModel vm)
        {
            _sidebar.SetConnection(vm);
        }

        /// <summary>Başlıkta birkaç saniye görünen kısa bilgi (ör. "Panoya kopyalandı").</summary>
        public void ShowToast(string message)
        {
            _header.ShowToast(message);
        }

        public void SetCoreVersion(CoreVersionViewModel vm)
        {
            _sidebar.SetCoreVersion(vm);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeTheme.ApplyDarkTitleBar(this);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (ConfirmClose != null && !ConfirmClose())
            {
                e.Cancel = true;
                return;
            }

            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _clock.Dispose();
            base.Dispose(disposing);
        }

        // ------------------------------------------------------------------ başlık

        private sealed class HeaderBar : Control
        {
            private string _title = string.Empty;
            private string _subtitle = string.Empty;
            private readonly StatusBadge _badge = new StatusBadge { AutoSize = false };
            private readonly Timer _toastTimer = new Timer { Interval = 3500 };
            private string _toast = string.Empty;

            public HeaderBar()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Palette.Window;
                _badge.Set(StatusKind.Neutral, "Hazır");
                Controls.Add(_badge);
                _toastTimer.Tick += (s, e) => { _toastTimer.Stop(); _toast = string.Empty; Invalidate(); };
            }

            public void ShowToast(string message)
            {
                _toast = message ?? string.Empty;
                _toastTimer.Stop();
                _toastTimer.Start();
                Invalidate();
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) _toastTimer.Dispose();
                base.Dispose(disposing);
            }

            public void SetTitle(string title, string subtitle)
            {
                _title = title;
                _subtitle = subtitle;
                AccessibleName = title;
                Invalidate();
            }

            public void RefreshElapsed(RunBadgeViewModel vm)
            {
                string text = vm.Text;
                if (vm.IsRunning && vm.StartedUtc.HasValue)
                {
                    TimeSpan t = DateTime.UtcNow - vm.StartedUtc.Value;
                    text = $"{vm.Text} · {(int)t.TotalMinutes:00}:{t.Seconds:00}";
                }

                _badge.Set(vm.Kind, text);
                LayoutBadge();
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                LayoutBadge();
            }

            private void LayoutBadge()
            {
                int w = _badge.PreferredWidth();
                int h = Dpi.Scale(this, 28);
                _badge.Bounds = new Rectangle(Width - w - Dpi.Scale(this, 28), Dpi.Scale(this, 26), w, h);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Palette.Window);
                int left = Dpi.Scale(this, 28);
                int right = _badge.Left - Dpi.Scale(this, 16);
                TextRenderer.DrawText(g, _title, UiFonts.Title, new Rectangle(left, Dpi.Scale(this, 14), Math.Max(10, right - left), Dpi.Scale(this, 34)), Palette.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, _subtitle, UiFonts.Body, new Rectangle(left, Dpi.Scale(this, 48), Math.Max(10, right - left), Dpi.Scale(this, 20)), Palette.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (!string.IsNullOrEmpty(_toast))
                {
                    var tr = new Rectangle(left, Dpi.Scale(this, 26), Math.Max(10, right - left), Dpi.Scale(this, 28));
                    TextRenderer.DrawText(g, _toast, UiFonts.SmallStrong, tr, Palette.Accent, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }
        }

        // ------------------------------------------------------------------ kenar çubuğu

        private sealed class Sidebar : Control
        {
            private readonly List<(string? Section, AppPage Page, SidebarButton Button)> _items = new List<(string?, AppPage, SidebarButton)>();
            private readonly SidebarButton? _settings;
            private readonly SignatureBadge _signature = new SignatureBadge { Compact = true, Backdrop = Palette.Sidebar };
            private ConnectionViewModel _connection = new ConnectionViewModel();
            private CoreVersionViewModel _core = new CoreVersionViewModel();

            public event EventHandler<AppPage>? NavigateRequested;

            public Sidebar()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Palette.Sidebar;
                SuspendLayout();

                Add("GENEL", AppPage.Dashboard, "Genel Bakış", IconKind.Dashboard);
                Add(null, AppPage.NewTask, "Yeni Görev", IconKind.NewTask);
                Add("ÇALIŞMA", AppPage.Workflow, "Ajan Akışı", IconKind.Workflow);
                Add("ÇIKTILAR", AppPage.CSharpOutput, "C# Çıktısı", IconKind.CSharp);
                Add(null, AppPage.SqlOutput, "SQL Şeması", IconKind.Sql);
                Add("DOĞRULAMA", AppPage.BuildValidation, "Derleme Doğrulama", IconKind.Build);
                Add(null, AppPage.SecurityAudit, "Güvenlik Denetimi", IconKind.Shield);

                _settings = new SidebarButton("Ayarlar", IconKind.Settings);
                _settings.Click += (s, e) => NavigateRequested?.Invoke(this, AppPage.Settings);
                Controls.Add(_settings);
                Controls.Add(_signature);
                ResumeLayout(true);
            }

            private void Add(string? section, AppPage page, string text, IconKind icon)
            {
                var b = new SidebarButton(text, icon);
                b.Click += (s, e) => NavigateRequested?.Invoke(this, page);
                _items.Add((section, page, b));
                Controls.Add(b);
            }

            public void Select(AppPage page)
            {
                foreach (var it in _items) it.Button.Selected = it.Page == page;
                if (_settings != null) _settings.Selected = page == AppPage.Settings;
            }

            public void SetIndicator(AppPage page, Color? color)
            {
                foreach (var it in _items)
                {
                    if (it.Page == page) it.Button.SetIndicator(color);
                }
            }

            public void SetConnection(ConnectionViewModel vm)
            {
                _connection = vm ?? new ConnectionViewModel();
                Invalidate();
            }

            public void SetCoreVersion(CoreVersionViewModel vm)
            {
                _core = vm ?? new CoreVersionViewModel();
                Invalidate();
            }

            private int BrandHeight => Dpi.Scale(this, 84);
            private int SectionHeight => Dpi.Scale(this, 30);
            private int FooterHeight => Dpi.Scale(this, 82);
            private int SignatureHeight => Dpi.Scale(this, 76);
            private int SignatureBlock => SignatureHeight + Dpi.Scale(this, 14);

            protected override void OnLayout(LayoutEventArgs levent)
            {
                base.OnLayout(levent);
                int y = BrandHeight;
                int bh = Dpi.Scale(this, 38);
                foreach (var it in _items)
                {
                    if (it.Section != null) y += SectionHeight;
                    it.Button.Bounds = new Rectangle(0, y, Width - 1, bh);
                    y += bh + Dpi.Scale(this, 2);
                }

                int sx = Dpi.Scale(this, 14);
                _signature.Bounds = new Rectangle(sx, Height - FooterHeight - SignatureBlock + Dpi.Scale(this, 2), Width - 1 - sx * 2, SignatureHeight);
                if (_settings != null) _settings.Bounds = new Rectangle(0, Height - FooterHeight - SignatureBlock - bh - Dpi.Scale(this, 6), Width - 1, bh);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Palette.Sidebar);
                Draw.Smooth(g);

                // marka
                int pad = Dpi.Scale(this, 20);
                float mark = Dpi.Scale(this, 34f);
                var markRect = new RectangleF(pad, Dpi.Scale(this, 24f), mark, mark);
                Draw.FillRounded(g, Palette.Accent, markRect, Dpi.Scale(this, 8f));
                TextRenderer.DrawText(g, "PF", UiFonts.BodyStrong, Rectangle.Round(markRect), Palette.AccentText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                int tx = (int)(markRect.Right + Dpi.Scale(this, 12f));
                TextRenderer.DrawText(g, "Project Foreman", UiFonts.Brand, new Rectangle(tx, (int)markRect.Y - Dpi.Scale(this, 2), Width - tx - pad, Dpi.Scale(this, 22)), Palette.Text, TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, "DevSecOps · Çok Ajanlı", UiFonts.Small, new Rectangle(tx, (int)markRect.Y + Dpi.Scale(this, 19), Width - tx - pad, Dpi.Scale(this, 18)), Palette.TextFaint, TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

                // bölüm başlıkları
                foreach (var it in _items)
                {
                    if (it.Section == null) continue;
                    var r = new Rectangle(pad + Dpi.Scale(this, 2), it.Button.Top - SectionHeight + Dpi.Scale(this, 8), Width - pad * 2, SectionHeight - Dpi.Scale(this, 8));
                    TextRenderer.DrawText(g, it.Section, UiFonts.Caption, r, Palette.TextFaint, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }

                // sağ kenar çizgisi
                using (var pen = new Pen(Palette.Border))
                {
                    g.DrawLine(pen, Width - 1, 0, Width - 1, Height);
                    int fy = Height - FooterHeight;
                    g.DrawLine(pen, pad, fy, Width - pad, fy);
                }

                // alt bilgi: bağlantı ve çekirdek sürümü
                int y0 = Height - FooterHeight + Dpi.Scale(this, 14);
                Color dot;
                switch (_connection.State)
                {
                    case ConnectionState.Connected: dot = Palette.Success; break;
                    case ConnectionState.Unreachable: dot = Palette.Danger; break;
                    case ConnectionState.Checking: dot = Palette.Running; break;
                    default: dot = Palette.NotRun; break;
                }

                float d = Dpi.Scale(this, 8f);
                using (var b = new SolidBrush(dot)) g.FillEllipse(b, pad, y0 + Dpi.Scale(this, 5), d, d);
                TextRenderer.DrawText(g, _connection.Text, UiFonts.Small, new Rectangle(pad + Dpi.Scale(this, 16), y0, Width - pad * 2 - Dpi.Scale(this, 16), Dpi.Scale(this, 18)), Palette.TextMuted, TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

                int y1 = y0 + Dpi.Scale(this, 24);
                Color coreColor = string.IsNullOrEmpty(_core.Label) ? Palette.TextFaint : (_core.IsExpected ? Palette.TextFaint : Palette.Danger);
                TextRenderer.DrawText(g, "Çekirdek", UiFonts.Caption, new Rectangle(pad, y1, Width - pad * 2, Dpi.Scale(this, 16)), Palette.TextFaint, TextFormatFlags.Left | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, string.IsNullOrEmpty(_core.Label) ? "—" : _core.Label, UiFonts.Small, new Rectangle(pad, y1 + Dpi.Scale(this, 15), Width - pad * 2, Dpi.Scale(this, 18)), coreColor, TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
