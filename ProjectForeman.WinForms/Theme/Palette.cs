using System.Drawing;
using ProjectForeman.App.Presentation.ViewModels;

namespace ProjectForeman.WinForms.Theme
{
    /// <summary>
    /// Koyu tema renkleri. Tek marka rengi "şantiye amberi" (Foreman = şantiye şefi); durum renkleri ondan ayrıdır
    /// ve hiçbir zaman tek başına anlam taşımaz (rozetlerde her zaman metin de vardır).
    /// </summary>
    public static class Palette
    {
        public static readonly Color Window = Hex(0x0E1014);
        public static readonly Color Sidebar = Hex(0x12151B);
        public static readonly Color Surface = Hex(0x171B22);
        public static readonly Color SurfaceRaised = Hex(0x1D222B);
        public static readonly Color SurfaceHover = Hex(0x232933);
        public static readonly Color Border = Hex(0x262C36);
        public static readonly Color BorderStrong = Hex(0x343B48);

        public static readonly Color Text = Hex(0xE7E9EE);
        public static readonly Color TextMuted = Hex(0x9AA3B2);
        public static readonly Color TextFaint = Hex(0x6B7482);

        public static readonly Color Accent = Hex(0xF2A93B);
        public static readonly Color AccentHover = Hex(0xF7BA5C);
        public static readonly Color AccentText = Hex(0x1B1407);

        public static readonly Color Success = Hex(0x3FB97A);
        public static readonly Color Danger = Hex(0xF0565B);
        public static readonly Color Warning = Hex(0xF0883E);
        public static readonly Color Running = Hex(0x58A6FF);
        public static readonly Color NotRun = Hex(0x5C6573);

        public static readonly Color CodeBackground = Hex(0x0B0D11);
        public static readonly Color CodeText = Hex(0xD6DAE2);
        public static readonly Color Selection = Hex(0x2B3442);

        public static Color For(StatusKind kind)
        {
            switch (kind)
            {
                case StatusKind.Success: return Success;
                case StatusKind.Danger: return Danger;
                case StatusKind.Warning: return Warning;
                case StatusKind.Running: return Running;
                case StatusKind.NotRun: return NotRun;
                case StatusKind.Accent: return Accent;
                default: return TextMuted;
            }
        }

        /// <summary>Rozet zemini: durum renginin koyu zemine karışmış hâli.</summary>
        public static Color Tint(Color c, double amount)
        {
            return Blend(Surface, c, amount);
        }

        public static Color Blend(Color a, Color b, double t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        private static Color Hex(int rgb)
        {
            return Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }
    }
}
