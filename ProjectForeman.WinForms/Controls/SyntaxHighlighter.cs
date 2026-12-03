using System;
using System.Drawing;
using System.Text;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Controls
{
    /// <summary>
    /// Yalnızca görsel renklendirme: App'teki SyntaxTokenizer belirteçlerinden RTF üretir. Metin değiştirilmez;
    /// kopyalama her zaman özgün düz metinden yapılır (CodeView).
    /// </summary>
    public static class SyntaxHighlighter
    {
        private static readonly Color[] Colors =
        {
            Palette.CodeText,                     // 1 Plain
            Color.FromArgb(0x7A, 0xA2, 0xF7),     // 2 Keyword
            Color.FromArgb(0xD9, 0xA0, 0x6E),     // 3 String
            Color.FromArgb(0x6B, 0x74, 0x82),     // 4 Comment
            Color.FromArgb(0xA8, 0xD0, 0x8D),     // 5 Number
            Color.FromArgb(0x5F, 0xC9, 0xB5)      // 6 TypeName
        };

        public static string ToRtf(string text, CodeKind kind, string fontName, float fontSize)
        {
            text = text ?? string.Empty;
            var sb = new StringBuilder(text.Length * 2 + 256);
            sb.Append(@"{\rtf1\ansi\deff0{\fonttbl{\f0\fmodern ");
            AppendEscaped(sb, fontName, 0, fontName.Length);
            sb.Append(@";}}{\colortbl ;");
            foreach (Color c in Colors) sb.Append(@"\red").Append(c.R).Append(@"\green").Append(c.G).Append(@"\blue").Append(c.B).Append(';');
            sb.Append(@"}\f0\fs").Append((int)Math.Round(fontSize * 2)).Append(@"\cf1 ");

            foreach (SyntaxToken t in SyntaxTokenizer.Tokenize(text, kind))
            {
                int color = (int)t.Kind + 1;
                if (color != 1) sb.Append(@"\cf").Append(color).Append(' ');
                AppendEscaped(sb, text, t.Start, t.Length);
                if (color != 1) sb.Append(@"\cf1 ");
            }

            sb.Append('}');
            return sb.ToString();
        }

        private static void AppendEscaped(StringBuilder sb, string s, int start, int len)
        {
            for (int k = start; k < start + len; k++)
            {
                char c = s[k];
                switch (c)
                {
                    case '\\': sb.Append(@"\\"); break;
                    case '{': sb.Append(@"\{"); break;
                    case '}': sb.Append(@"\}"); break;
                    case '\r': break;
                    case '\n': sb.Append(@"\par").Append('\n'); break;
                    case '\t': sb.Append(@"\tab "); break;
                    default:
                        if (c < 128) sb.Append(c);
                        else sb.Append(@"\u").Append((int)(short)c).Append('?');
                        break;
                }
            }
        }
    }
}
