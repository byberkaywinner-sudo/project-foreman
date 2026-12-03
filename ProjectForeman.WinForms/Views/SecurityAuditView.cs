using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.WinForms.Controls;
using ProjectForeman.WinForms.Shell;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Views
{
    /// <summary>
    /// Güvenlik Denetimi: deneme bazında SAST bulguları, Security raporu, Reviewer ham çıktısı, karar kapısı gerekçeleri
    /// ve çekirdeğin yazdığı Security_Audit_Report.md (salt okunur). Hiçbir veri bu ekranda üretilmez veya değiştirilmez.
    /// </summary>
    public sealed class SecurityAuditView : PageView
    {
        private const string AuditKey = "audit";

        private readonly Panel _empty;
        private readonly Label _emptyText;
        private readonly Panel _body;
        private readonly StatusBadge _final;
        private readonly Label _finalReasons;
        private readonly SegmentedControl _selector;
        private readonly Panel _attemptPanel;
        private readonly Panel _auditPanel;

        private readonly Label _sastSummary;
        private readonly DataGridView _findings;
        private readonly Label _sastNotes;
        private readonly StatusBadge _gate;
        private readonly Label _gateReasons;
        private readonly StatusBadge _reviewer;
        private readonly Label _reviewerRaw;
        private readonly CodeView _security;

        private readonly Label _auditInfo;
        private readonly CodeView _auditText;
        private SecurityAuditViewModel _vm = new SecurityAuditViewModel();

        public SecurityAuditView()
            : base("Güvenlik Denetimi", "SAST · Security · Reviewer · karar kapısı · Security_Audit_Report.md")
        {
            _empty = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window };
            var emptyCard = new CardPanel { Title = "Denetim sonucu yok", Dock = DockStyle.Top, Height = 110 };
            _emptyText = new Label { Dock = DockStyle.Fill, ForeColor = Palette.TextMuted, BackColor = Palette.Surface };
            emptyCard.Controls.Add(_emptyText);
            _empty.Controls.Add(emptyCard);

            _body = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window, Visible = false };

            // ---------------- üst: nihai karar + seçici
            var head = new CardPanel { Title = "Nihai karar", Hint = "SecurityGate · fail-closed", Dock = DockStyle.Top, Height = 176 };
            var badgeRow = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Palette.Surface };
            _final = new StatusBadge { Dock = DockStyle.Left, Width = 220 };
            badgeRow.Controls.Add(_final);
            _finalReasons = new Label { Dock = DockStyle.Fill, ForeColor = Palette.Text, Font = UiFonts.CodeSmall, BackColor = Palette.Surface, Padding = new Padding(0, 8, 0, 0), AutoEllipsis = true };
            var selRow = new Panel { Dock = DockStyle.Bottom, Height = 36, BackColor = Palette.Surface };
            _selector = new SegmentedControl { Dock = DockStyle.Left };
            _selector.SelectionChanged += (s, key) => Show(key);
            selRow.Controls.Add(_selector);
            head.Controls.Add(_finalReasons);
            head.Controls.Add(badgeRow);
            head.Controls.Add(selRow);

            // ---------------- deneme paneli
            _attemptPanel = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window };
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Palette.Window };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f));

            var sastCard = new CardPanel { Title = "SAST bulguları", Hint = "kural tabanlı tarayıcı · kod parçaları maskelenir", Dock = DockStyle.Fill, Margin = new Padding(0, 0, 14, 0) };
            _sastSummary = new Label { Dock = DockStyle.Top, Height = 26, ForeColor = Palette.Text, Font = UiFonts.Body, BackColor = Palette.Surface };
            _findings = GridStyle.Create();
            _findings.Columns.Add(GridStyle.Column("CWE", 100, mono: true));
            _findings.Columns.Add(GridStyle.Column("ÖNEM", 64));
            _findings.Columns.Add(GridStyle.Column("CVSS", 48, mono: true));
            _findings.Columns.Add(GridStyle.Column("ENGEL", 54));
            _findings.Columns.Add(GridStyle.Column("BAŞLIK / KONUM", 100, fill: true));
            _findings.Columns.Add(GridStyle.Column("KOD PARÇASI", 190, mono: true));
            _sastNotes = new Label { Dock = DockStyle.Bottom, Height = 54, ForeColor = Palette.TextFaint, Font = UiFonts.Small, BackColor = Palette.Surface, AutoEllipsis = true, Padding = new Padding(0, 6, 0, 0) };
            sastCard.Controls.Add(_findings);
            sastCard.Controls.Add(_sastNotes);
            sastCard.Controls.Add(_sastSummary);

            var right = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window };
            var gateCard = new CardPanel { Title = "Karar kapısı", Dock = DockStyle.Top, Height = 168 };
            var gateRow = new Panel { Dock = DockStyle.Top, Height = 32, BackColor = Palette.Surface };
            _gate = new StatusBadge { Dock = DockStyle.Left, Width = 200 };
            gateRow.Controls.Add(_gate);
            _gateReasons = new Label { Dock = DockStyle.Fill, ForeColor = Palette.Text, Font = UiFonts.Small, BackColor = Palette.Surface, Padding = new Padding(0, 6, 0, 0), AutoEllipsis = true };
            gateCard.Controls.Add(_gateReasons);
            gateCard.Controls.Add(gateRow);

            var reviewerCard = new CardPanel { Title = "Reviewer", Hint = "modelin ham çıktısı", Dock = DockStyle.Top, Height = 112 };
            var revRow = new Panel { Dock = DockStyle.Top, Height = 32, BackColor = Palette.Surface };
            _reviewer = new StatusBadge { Dock = DockStyle.Left, Width = 200 };
            revRow.Controls.Add(_reviewer);
            _reviewerRaw = new Label { Dock = DockStyle.Fill, ForeColor = Palette.CodeText, Font = UiFonts.CodeSmall, BackColor = Palette.Surface, AutoEllipsis = true, Padding = new Padding(0, 4, 0, 0) };
            reviewerCard.Controls.Add(_reviewerRaw);
            reviewerCard.Controls.Add(revRow);

            _security = new CodeView("Security raporu") { Dock = DockStyle.Fill };
            _security.Tag2 = "normalize edilmiş";

            right.Controls.Add(_security);
            right.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Palette.Window });
            right.Controls.Add(reviewerCard);
            right.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Palette.Window });
            right.Controls.Add(gateCard);

            grid.Controls.Add(sastCard, 0, 0);
            grid.Controls.Add(right, 1, 0);
            _attemptPanel.Controls.Add(grid);

            // ---------------- denetim raporu paneli
            _auditPanel = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window, Visible = false };
            var auditHead = new CardPanel { Title = "Security_Audit_Report.md", Hint = "çekirdek yazar · arayüz yalnızca okur", Dock = DockStyle.Top, Height = 158 };
            _auditInfo = new Label { Dock = DockStyle.Fill, ForeColor = Palette.TextMuted, Font = UiFonts.Small, BackColor = Palette.Surface };
            var auditButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 38, BackColor = Palette.Surface, WrapContents = false };
            var open = new FlatButton("Klasörde aç", FlatButtonStyle.Secondary, IconKind.Folder) { Height = 32 };
            open.Width = open.PreferredWidth();
            open.Click += (s, e) => OpenFolderRequested?.Invoke(this, _vm.Audit.Path);
            var reload = new FlatButton("Yeniden oku", FlatButtonStyle.Ghost) { Height = 32 };
            reload.Width = reload.PreferredWidth();
            reload.Click += (s, e) => ReloadRequested?.Invoke(this, EventArgs.Empty);
            auditButtons.Controls.Add(open);
            auditButtons.Controls.Add(reload);
            auditHead.Controls.Add(_auditInfo);
            auditHead.Controls.Add(auditButtons);
            _auditText = new CodeView("Rapor içeriği (Markdown)") { Dock = DockStyle.Fill };
            _auditText.Copied += (s, msg) => StatusMessage?.Invoke(this, msg);
            _auditPanel.Controls.Add(_auditText);
            _auditPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Palette.Window });
            _auditPanel.Controls.Add(auditHead);

            _security.Copied += (s, msg) => StatusMessage?.Invoke(this, msg);

            _body.Controls.Add(_attemptPanel);
            _body.Controls.Add(_auditPanel);
            _body.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Palette.Window });
            _body.Controls.Add(head);

            Controls.Add(_body);
            Controls.Add(_empty);
        }

        public event EventHandler<string>? OpenFolderRequested;
        public event EventHandler? ReloadRequested;
        public event EventHandler<string>? StatusMessage;

        public void Render(SecurityAuditViewModel vm)
        {
            _vm = vm ?? new SecurityAuditViewModel();
            bool has = _vm.Attempts.Count > 0 || _vm.Audit.Exists;
            _empty.Visible = !has;
            _body.Visible = has;
            if (!has)
            {
                _emptyText.Text = string.IsNullOrEmpty(_vm.Message) ? "Henüz bir görev çalıştırılmadı." : _vm.Message;
                return;
            }

            if (_vm.Attempts.Count > 0)
            {
                _final.Set(_vm.FinalKind, _vm.FinalText);
                _finalReasons.Text = string.Join("\n", _vm.FinalReasons.Take(5).Select(FormatReason)) +
                                     (_vm.FinalReasons.Count > 5 ? $"\n… (+{_vm.FinalReasons.Count - 5})" : string.Empty);
            }
            else
            {
                _final.Set(StatusKind.NotRun, "Karar yok");
                _finalReasons.Text = _vm.Message;
            }

            _final.Width = Math.Min(_final.PreferredWidth(), 260);
            var items = _vm.Attempts.Select(a => (a.Key, a.Label, a.Kind)).ToList();
            items.Add((AuditKey, "Denetim raporu", _vm.Audit.Exists ? StatusKind.Accent : StatusKind.NotRun));
            string keep = items.Any(i => i.Key == _selector.SelectedKey) ? _selector.SelectedKey : (string.IsNullOrEmpty(_vm.DefaultKey) ? AuditKey : _vm.DefaultKey);
            _selector.SetItems(items, keep);
            Show(_selector.SelectedKey);
        }

        private static string FormatReason(ReasonRowViewModel r)
        {
            return string.IsNullOrEmpty(r.Tag) ? r.Text : $"[{r.Tag}] {r.Text}";
        }

        private void Show(string key)
        {
            bool audit = key == AuditKey;
            _auditPanel.Visible = audit;
            _attemptPanel.Visible = !audit;
            if (audit)
            {
                AuditFileViewModel a = _vm.Audit;
                _auditInfo.Text = (string.IsNullOrEmpty(a.Path) ? "—" : a.Path) + "\n" + a.Info + (string.IsNullOrEmpty(a.Note) ? string.Empty : "\n" + a.Note);
                _auditText.SetCode(a.Exists ? a.Content : "(rapor dosyası yok)", null);
                return;
            }

            SecurityAttemptViewModel? v = _vm.Attempts.FirstOrDefault(x => x.Key == key);
            if (v == null) return;

            _sastSummary.Text = v.SastSummary;
            _sastSummary.ForeColor = Palette.Blend(Palette.For(v.SastKind), Palette.Text, 0.5);
            _findings.Rows.Clear();
            foreach (FindingRowViewModel f in v.Findings)
            {
                int i = _findings.Rows.Add(f.Cwe, f.Severity, f.Cvss, f.Blocking ? "Evet" : "Hayır", f.Title + (string.IsNullOrEmpty(f.Location) ? string.Empty : "\n" + f.Location), f.Snippet);
                _findings.Rows[i].Cells[3].Style.ForeColor = f.Blocking ? Palette.Danger : Palette.TextMuted;
                _findings.Rows[i].Cells[1].Style.ForeColor = f.Blocking ? Palette.Danger : Palette.Warning;
            }

            _findings.ClearSelection();
            _findings.Visible = v.Findings.Count > 0;
            _sastNotes.Text = v.Findings.Count == 0 && v.SastNotes.Count == 0
                ? "Bulgu yok. (Bulgu olmaması güvenlik kanıtı değildir; tarayıcı kural tabanlıdır.)"
                : string.Join("\n", v.SastNotes.Take(3)) + (v.SastNotes.Count > 3 ? $"\n… (+{v.SastNotes.Count - 3} not)" : string.Empty);

            _gate.Set(v.GateKind, v.GateText);
            _gate.Width = Math.Min(_gate.PreferredWidth(), 240);
            _gateReasons.Text = string.Join("\n", v.GateReasons.Take(5).Select(r => FormatReason(r) + (string.IsNullOrEmpty(r.Explanation) ? string.Empty : "  — " + r.Explanation)));
            if (!string.IsNullOrEmpty(v.StepError)) _gateReasons.Text = v.StepError + "\n" + _gateReasons.Text;

            _reviewer.Set(v.ReviewerKind, v.ReviewerVerdict);
            _reviewer.Width = Math.Min(_reviewer.PreferredWidth(), 240);
            _reviewerRaw.Text = v.ReviewerRan ? v.ReviewerRaw : "Reviewer bu denemede çalışmadı.";

            _security.Tag2 = v.SecurityRan ? "normalize edilmiş" : string.Empty;
            _security.SetCode(v.SecurityRan ? v.SecurityReport : v.SecurityNote, null);
        }
    }
}
