using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Shell
{
    public enum AppPage
    {
        Dashboard,
        NewTask,
        Workflow,
        CSharpOutput,
        SqlOutput,
        BuildValidation,
        SecurityAudit,
        Settings
    }

    /// <summary>İçerik alanında gösterilen ekranların temel sınıfı.</summary>
    public class PageView : UserControl
    {
        public PageView(string title, string subtitle)
        {
            Title = title;
            Subtitle = subtitle;
            BackColor = Palette.Window;
            ForeColor = Palette.Text;
            Font = UiFonts.Body;
            Dock = DockStyle.Fill;
            AutoScaleMode = AutoScaleMode.Inherit;
            DoubleBuffered = true;
        }

        public string Title { get; protected set; }
        public string Subtitle { get; protected set; }

        /// <summary>Ekran görünür hâle geldiğinde çağrılır (verileri tazelemek için).</summary>
        public virtual void OnShown()
        {
        }
    }
}
