using System;
using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Controls
{
    /// <summary>
    /// Salt okunur, eş aralıklı metin görünümü (kod veya günlük) + üst çubukta başlık, etiket ve Kopyala düğmesi.
    /// Metin seçilebilir ve kopyalanabilir; düzenlenemez. İsteğe bağlı uyarı şeridi (ör. "ONAYLANMAMIŞ").
    /// </summary>
    public sealed class CodeView : Panel
    {
        private readonly RichTextBox _text;
        private readonly Label _title;
        private readonly Label _tag;
        private readonly FlatButton _copy;
        private readonly Panel _banner;
        private readonly Label _bannerText;
        private readonly Panel _bar;
        private int _maxChars;
        private string _plain = string.Empty;
        private bool _isLog;
        private CodeKind? _pendingKind;
        private bool _highlightApplied;

        public CodeView(string title)
        {
            BackColor = Palette.CodeBackground;
            Padding = new Padding(1);

            _text = new RichTextBox
            {
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Palette.CodeBackground,
                ForeColor = Palette.CodeText,
                Font = UiFonts.Code,
                Dock = DockStyle.Fill,
                WordWrap = false,
                DetectUrls = false,
                ScrollBars = RichTextBoxScrollBars.Both,
                HideSelection = false,
                ShortcutsEnabled = true
            };
            NativeTheme.ApplyDarkScrollBars(_text);
            // Renklendirme, metin kutusunun pencere tutamacı oluştuktan sonra uygulanır (gizli ekranlarda kaybolmasın)
            _text.HandleCreated += (s, e) => ApplyPendingHighlight();
            _text.VisibleChanged += (s, e) => { if (_text.Visible) ApplyPendingHighlight(); };

            var textHost = new Panel { Dock = DockStyle.Fill, BackColor = Palette.CodeBackground, Padding = new Padding(14, 10, 4, 4) };
            textHost.Controls.Add(_text);

            _bar = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Palette.SurfaceRaised, Padding = new Padding(14, 0, 8, 0) };
            _title = new Label { Text = title, AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Palette.Text, Font = UiFonts.BodyStrong, BackColor = Palette.SurfaceRaised };
            _tag = new Label { Text = string.Empty, AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Right, Width = 150, TextAlign = ContentAlignment.MiddleRight, ForeColor = Palette.TextFaint, Font = UiFonts.Small, BackColor = Palette.SurfaceRaised };
            _copy = new FlatButton("Kopyala", FlatButtonStyle.Ghost, IconKind.Copy) { Dock = DockStyle.Right, Width = 108, Height = 32 };
            _copy.Click += (s, e) => CopyAll();
            var copyHost = new Panel { Dock = DockStyle.Right, Width = 116, BackColor = Palette.SurfaceRaised, Padding = new Padding(4, 5, 0, 5) };
            copyHost.Controls.Add(_copy);
            _tag.Visible = false;
            _bar.Controls.Add(_title);
            _bar.Controls.Add(_tag);
            _bar.Controls.Add(copyHost);

            _banner = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Palette.Tint(Palette.Danger, 0.22), Visible = false, Padding = new Padding(14, 0, 8, 0) };
            _bannerText = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Palette.Blend(Palette.Danger, Palette.Text, 0.5), Font = UiFonts.SmallStrong, BackColor = Color.Transparent };
            _banner.Controls.Add(_bannerText);

            Controls.Add(textHost);
            Controls.Add(_banner);
            Controls.Add(_bar);
        }

        public event EventHandler<string>? Copied;

        /// <summary>Günlük modunda en fazla bu kadar karakter tutulur (baştan kırpılır). 0 = sınırsız.</summary>
        public int MaxChars
        {
            get { return _maxChars; }
            set { _maxChars = Math.Max(0, value); }
        }

        public string Title
        {
            get { return _title.Text; }
            set { _title.Text = value; }
        }

        public string Tag2
        {
            get { return _tag.Text; }
            set
            {
                _tag.Text = value ?? string.Empty;
                _tag.Visible = _tag.Text.Length > 0;
            }
        }

        /// <summary>Kopyalanan metnin başına eklenir (ör. onaysız kod uyarısı). Ekranda gösterilmez.</summary>
        public string CopyPrefix { get; set; } = string.Empty;

        /// <summary>Özgün düz metin (renklendirmeden bağımsız).</summary>
        public string Content
        {
            get { return _isLog ? _text.Text : _plain; }
        }

        public void SetText(string? text)
        {
            SetCode(text, null);
        }

        /// <summary>Kodu gösterir; <paramref name="kind"/> verilirse yalnızca görsel renklendirme uygulanır (metin değişmez).</summary>
        public void SetCode(string? text, CodeKind? kind)
        {
            _isLog = false;
            _plain = text ?? string.Empty;
            _pendingKind = kind.HasValue && _plain.Length > 0 && _plain.Length < 300_000 ? kind : null;
            _highlightApplied = false;
            _text.Text = _plain;
            if (_text.IsHandleCreated && _text.Visible) ApplyPendingHighlight();
            _text.SelectionStart = 0;
            _text.ScrollToCaret();
            _copy.Enabled = _plain.Length > 0;
        }

        private void ApplyPendingHighlight()
        {
            // Renklendirme her görünür olmada yeniden uygulanır (bazı ortamlarda görünür olma biçimlendirmeyi sıfırlar);
            // metin aynı kalır, işlem idempotenttir.
            if (!_pendingKind.HasValue || _isLog || !_text.IsHandleCreated) return;
            CodeKind kind = _pendingKind.Value;
            try
            {
                int sel = _highlightApplied ? _text.SelectionStart : 0;
                _text.Rtf = SyntaxHighlighter.ToRtf(_plain, kind, UiFonts.Code.Name, UiFonts.Code.SizeInPoints);
                _text.SelectionStart = Math.Min(sel, _text.TextLength);
                _text.SelectionLength = 0;
                if (!_highlightApplied) _text.ScrollToCaret();
                _highlightApplied = true;
            }
            catch (Exception)
            {
                // Renklendirme yalnızca görseldir; başarısız olursa düz metin kalır
                _pendingKind = null;
                _text.Text = _plain;
            }
        }

        /// <summary>Günlük için: sona ekler ve en alta kaydırır (kullanıcı yukarıda geziniyorsa da sona gider).</summary>
        public void Append(string chunk)
        {
            if (string.IsNullOrEmpty(chunk)) return;
            _isLog = true;
            if (_maxChars > 0 && _text.TextLength + chunk.Length > _maxChars)
            {
                string all = _text.Text + chunk;
                int cut = all.Length - _maxChars;
                int nl = all.IndexOf('\n', cut);
                _text.Text = "[… günlüğün başı ekranda kısaltıldı; tamamı 'Kaydet' ile alınabilir …]\n" + all.Substring(nl >= 0 ? nl + 1 : cut);
            }
            else
            {
                _text.AppendText(chunk);
            }

            _text.SelectionStart = _text.TextLength;
            _text.ScrollToCaret();
            _copy.Enabled = true;
        }

        public void Clear()
        {
            _text.Clear();
            _plain = string.Empty;
            _pendingKind = null;
            _copy.Enabled = false;
        }

        public void SetBanner(string? text)
        {
            _banner.Visible = !string.IsNullOrEmpty(text);
            _bannerText.Text = text ?? string.Empty;
        }

        public void AddBarButton(FlatButton button)
        {
            var host = new Panel { Dock = DockStyle.Right, Width = button.Width + 8, BackColor = Palette.SurfaceRaised, Padding = new Padding(4, 5, 0, 5) };
            button.Dock = DockStyle.Right;
            host.Controls.Add(button);
            _bar.Controls.Add(host);
            host.BringToFront();
            _title.BringToFront();
        }

        private void CopyAll()
        {
            string content = Content;
            if (content.Length == 0) return;
            try
            {
                Clipboard.SetText(CopyPrefix + content);
                Copied?.Invoke(this, CopyPrefix.Length > 0 ? "Panoya kopyalandı (başına ONAYLANMAMIŞ uyarısı eklendi)." : "Panoya kopyalandı.");
            }
            catch (Exception ex)
            {
                Copied?.Invoke(this, "Kopyalanamadı: " + ex.Message);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Palette.Border);
        }
    }
}
