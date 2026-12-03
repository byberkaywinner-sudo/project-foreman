using ProjectForeman;

namespace ProjectForeman.App.Presentation
{
    /// <summary>
    /// Developer çıktısını C# ve SQL bölümlerine ayırır. Çekirdeğin kendi CodeFenceParser'ını kullanır
    /// (FileGenerator ve BuildValidator ile aynı ayrıştırma). Salt okunur gösterim içindir.
    /// </summary>
    public sealed class CodeSections
    {
        public string CSharp { get; private set; } = string.Empty;
        public string Sql { get; private set; } = string.Empty;
        public string Other { get; private set; } = string.Empty;
        public int BlockCount { get; private set; }
        public bool HasUnclosedFence { get; private set; }

        public bool IsEmpty
        {
            get { return CSharp.Length == 0 && Sql.Length == 0 && Other.Length == 0; }
        }

        public static CodeSections From(string? developerOutput)
        {
            var s = new CodeSections();
            if (string.IsNullOrWhiteSpace(developerOutput)) return s;

            FenceParseResult r = CodeFenceParser.Parse(developerOutput);
            s.CSharp = r.JoinKind("csharp");
            s.Sql = r.JoinKind("sql");
            s.Other = r.JoinKind("other");
            s.BlockCount = r.Blocks.Count;
            s.HasUnclosedFence = r.HasUnclosedFence;
            return s;
        }
    }
}
