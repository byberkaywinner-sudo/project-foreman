using System;
using System.Collections.Generic;

namespace ProjectForeman.App.Presentation.ViewModels
{
    public enum TokenKind
    {
        Plain,
        Keyword,
        String,
        Comment,
        Number,
        TypeName
    }

    public struct SyntaxToken
    {
        public SyntaxToken(int start, int length, TokenKind kind)
        {
            Start = start;
            Length = length;
            Kind = kind;
        }

        public int Start { get; }
        public int Length { get; }
        public TokenKind Kind { get; }
    }

    /// <summary>
    /// Yalnızca görsel renklendirme için hafif belirteç ayırıcı (C#/SQL). Ayrıştırıcı değildir. Belirteçler metni
    /// boşluksuz ve örtüşmesiz kapsar; birleştirildiklerinde girdinin aynısı elde edilir (ForemanAppTests doğrular).
    /// </summary>
    public static class SyntaxTokenizer
    {
        private static readonly HashSet<string> CSharpKeywords = new HashSet<string>
        {
            "abstract","as","base","bool","break","byte","case","catch","char","checked","class","const","continue","decimal","default",
            "delegate","do","double","else","enum","event","explicit","extern","false","finally","fixed","float","for","foreach","get","goto",
            "if","implicit","in","init","int","interface","internal","is","lock","long","namespace","new","null","object","operator","out",
            "override","params","private","protected","public","readonly","record","ref","return","sbyte","sealed","set","short","sizeof",
            "stackalloc","static","string","struct","switch","this","throw","true","try","typeof","uint","ulong","unchecked","unsafe","ushort",
            "using","var","virtual","void","volatile","while","async","await","nameof","when","where","yield","value"
        };

        private static readonly HashSet<string> SqlKeywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CREATE","TABLE","PRIMARY","KEY","FOREIGN","REFERENCES","NOT","NULL","IDENTITY","UNIQUE","CHECK","DEFAULT","CONSTRAINT","INDEX",
            "INT","BIGINT","SMALLINT","TINYINT","BIT","DECIMAL","NUMERIC","MONEY","FLOAT","REAL","NVARCHAR","VARCHAR","NCHAR","CHAR","TEXT",
            "DATETIME","DATETIME2","DATE","TIME","UNIQUEIDENTIFIER","VARBINARY","MAX","IF","EXISTS","ON","DELETE","CASCADE","AND","OR",
            "INSERT","INTO","VALUES","SELECT","FROM","WHERE","ALTER","ADD","DROP","GO","AS","VIEW","PROCEDURE"
        };

        public static List<SyntaxToken> Tokenize(string? text, CodeKind kind)
        {
            var tokens = new List<SyntaxToken>();
            if (string.IsNullOrEmpty(text)) return tokens;
            int i = 0;
            int n = text.Length;
            int plainStart = -1;

            void FlushPlain(int end)
            {
                if (plainStart >= 0 && end > plainStart) tokens.Add(new SyntaxToken(plainStart, end - plainStart, TokenKind.Plain));
                plainStart = -1;
            }

            while (i < n)
            {
                char ch = text[i];
                int start = i;
                TokenKind k = TokenKind.Plain;

                bool lineComment = kind == CodeKind.CSharp ? (ch == '/' && i + 1 < n && text[i + 1] == '/') : (ch == '-' && i + 1 < n && text[i + 1] == '-');
                if (lineComment)
                {
                    while (i < n && text[i] != '\n') i++;
                    k = TokenKind.Comment;
                }
                else if (ch == '/' && i + 1 < n && text[i + 1] == '*')
                {
                    i += 2;
                    while (i < n && !(text[i] == '*' && i + 1 < n && text[i + 1] == '/')) i++;
                    i = Math.Min(n, i + 2);
                    k = TokenKind.Comment;
                }
                else if (ch == '"' || ch == '\'')
                {
                    char q = ch;
                    i++;
                    while (i < n && text[i] != q && text[i] != '\n')
                    {
                        if (kind == CodeKind.CSharp && text[i] == '\\' && i + 1 < n && text[i + 1] != '\n') i++;
                        i++;
                    }

                    if (i < n && text[i] == q) i++;
                    k = TokenKind.String;
                }
                else if (char.IsDigit(ch))
                {
                    while (i < n && (char.IsLetterOrDigit(text[i]) || text[i] == '.' || text[i] == '_')) i++;
                    k = TokenKind.Number;
                }
                else if (char.IsLetter(ch) || ch == '_' || ch == '@')
                {
                    while (i < n && (char.IsLetterOrDigit(text[i]) || text[i] == '_' || text[i] == '@')) i++;
                    string word = text.Substring(start, i - start);
                    if (kind == CodeKind.CSharp)
                    {
                        if (CSharpKeywords.Contains(word)) k = TokenKind.Keyword;
                        else if (char.IsUpper(word[0]) && IsAfterTypeKeyword(text, start)) k = TokenKind.TypeName;
                    }
                    else if (SqlKeywords.Contains(word))
                    {
                        k = TokenKind.Keyword;
                    }
                }
                else
                {
                    i++;
                }

                if (k == TokenKind.Plain)
                {
                    if (plainStart < 0) plainStart = start;
                }
                else
                {
                    FlushPlain(start);
                    tokens.Add(new SyntaxToken(start, i - start, k));
                }
            }

            FlushPlain(n);
            return tokens;
        }

        private static bool IsAfterTypeKeyword(string text, int pos)
        {
            int j = pos - 1;
            while (j >= 0 && text[j] == ' ') j--;
            int end = j + 1;
            while (j >= 0 && char.IsLetter(text[j])) j--;
            string prev = text.Substring(j + 1, end - j - 1);
            return prev == "class" || prev == "record" || prev == "struct" || prev == "interface" || prev == "enum" || prev == "new";
        }
    }
}
