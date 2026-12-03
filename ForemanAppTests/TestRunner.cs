using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ProjectForeman;
using ProjectForeman.App.AppGen;
using ProjectForeman.App.Events;
using ProjectForeman.App.History;
using ProjectForeman.App.Logging;
using ProjectForeman.App.Orchestration;
using ProjectForeman.App.Presentation;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.App.Settings;

namespace ForemanAppTests
{
    internal sealed class SyncProgress : IProgress<PipelineEvent>
    {
        public List<PipelineEvent> Events { get; } = new List<PipelineEvent>();
        public void Report(PipelineEvent value) { lock (Events) { Events.Add(value); } }
    }

    public static class TestRunner
    {
        private static int _passed;
        private static int _failed;
        private static readonly List<string> Failures = new List<string>();
        private static TextWriter _realOut = Console.Out;
        private static string _root = string.Empty;

        public static int Main(string[] args)
        {
            _realOut = Console.Out;
            Console.OutputEncoding = Encoding.UTF8;
            _root = FindRepoRoot();
            _realOut.WriteLine("ForemanAppTests — depo: " + _root);

            // Test çıktı kökü, ÜRETİMDEKİ AYNI güvenlik kuralıyla (OutputDirectoryPolicy) doğrulanarak seçilir.
            // Kural gevşetilmez; geçerli kök bulunamazsa testler başlamaz (zincirleme yanıltıcı hatalar yerine tek açık hata).
            Fx.TestRootResult rootResult = Fx.InitTestRoot();
            _realOut.WriteLine("Test çıktı kökü: " + (rootResult.Ok ? rootResult.Root : "(yok)"));
            foreach (string note in rootResult.Notes) _realOut.WriteLine("  " + note);
            _realOut.WriteLine();
            T("ENV-0: test çıktı kökü üretimdeki çıktı klasörü kuralını geçiyor (proje/çözüm klasörlerinin dışında, yazılabilir)", () =>
            {
                True(rootResult.Ok, "geçerli test kökü bulunamadı:\n      " + string.Join("\n      ", rootResult.Notes));
                True(OutputDirectoryPolicy.Check(Fx.TempDir()).Ok, "örnek test klasörü kuralı geçmeli");
            });
            if (!rootResult.Ok)
            {
                _realOut.WriteLine();
                _realOut.WriteLine($"Toplam: {_passed + _failed} | Geçen: {_passed} | Kalan: {_failed}");
                _realOut.WriteLine("Testler durduruldu: geçerli bir test çıktı kökü yok (yukarıdaki nedenlere bakın).");
                return 1;
            }

            // Çalışma dizinine yazan bir hata (ör. yayın klasörünün düşmesi) depoya dosya bırakamasın
            Directory.SetCurrentDirectory(Fx.TempDir());

            VersionTests();
            ArchitectureTests();
            LayerTests();
            OrchestratorTests();
            PresentationTests();
            WorkflowTests();
            CoordinatorTests();
            OutputTests();
            AuditTests();
            DashboardTests();
            OutputFolderTests();
            PresentationExtrasTests();
            AppGenTests();
            ProcessEquivalenceTests();
            T("Z-1: test çalıştırması depo klasörlerine Generated_* veya denetim raporu bırakmadı", () =>
            {
                var stray = new List<string>();
                foreach (string pat in new[] { "Generated_Library.cs", "Generated_Database.sql", "Security_Audit_Report.md" })
                    foreach (string f in Directory.GetFiles(_root, pat, SearchOption.AllDirectories))
                    {
                        string rel = Rel(f);
                        if (rel.StartsWith("results/") || rel.Contains("/bin/") || rel.Contains("/obj/")) continue;
                        stray.Add(rel);
                    }
                True(stray.Count == 0, "depoda üretilmiş dosya: " + string.Join(", ", stray));
            });

            _realOut.WriteLine();
            // Atlama mekanizması yoktur: çalışamayan test KALDI sayılır.
            _realOut.WriteLine($"Toplam: {_passed + _failed} | Geçen: {_passed} | Kalan: {_failed}");
            foreach (string f in Failures) _realOut.WriteLine("  [KALDI] " + f);
            Directory.SetCurrentDirectory(_root);
            string cleanup = Fx.CleanupTestRoot();
            if (cleanup.Length > 0) _realOut.WriteLine(cleanup);
            return _failed == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------ altyapı

        private static void T(string name, Action body)
        {
            TextWriter quiet = new StringWriter();
            Console.SetOut(quiet);
            try
            {
                ProjectMemory.History.Clear();
                body();
                _passed++;
                _realOut.WriteLine("[GEÇTİ] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                string msg = ex is AssertException ? ex.Message : ex.ToString();
                Failures.Add(name + ": " + msg);
                _realOut.WriteLine("[KALDI] " + name + "\n    " + msg);
            }
            finally
            {
                Console.SetOut(_realOut);
                ProjectMemory.History.Clear();
            }
        }

        private sealed class AssertException : Exception { public AssertException(string m) : base(m) { } }

        private static void True(bool c, string msg) { if (!c) throw new AssertException(msg); }
        private static void Eq<TV>(TV expected, TV actual, string msg)
        {
            if (!EqualityComparer<TV>.Default.Equals(expected, actual))
                throw new AssertException($"{msg}: beklenen <{expected}>, gelen <{actual}>");
        }
        private static void SameText(string expected, string actual, string msg)
        {
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
                throw new AssertException(msg + "\n    ilk fark " + Fx.FirstDiff(expected, actual));
        }

        private static T Run<T>(Task<T> t) => t.GetAwaiter().GetResult();

        private static string FindRepoRoot()
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null)
            {
                if (File.Exists(Path.Combine(d.FullName, "ProjectForeman", "Program.cs")) &&
                    Directory.Exists(Path.Combine(d.FullName, "ProjectForeman.App")))
                    return d.FullName;
                d = d.Parent;
            }

            throw new InvalidOperationException("Depo kökü bulunamadı (ProjectForeman/Program.cs + ProjectForeman.App).");
        }

        private sealed class Scenario
        {
            public List<string> Log { get; } = new List<string>();
            public FakeAgent Foreman { get; }
            public FakeAgent Planner { get; }
            public FakeAgent Developer { get; }
            public FakeAgent Security { get; }
            public FakeAgent Reviewer { get; }

            public Scenario(string[] foreman, string[] planner, string[] developer, string[] security, string[] reviewer)
            {
                Foreman = new FakeAgent("Foreman", Log, foreman);
                Planner = new FakeAgent("Planner", Log, planner);
                Developer = new FakeAgent("Developer", Log, developer);
                Security = new FakeAgent("Security", Log, security);
                Reviewer = new FakeAgent("Reviewer", Log, reviewer);
            }

            public ForemanAgents Agents => new ForemanAgents(Foreman, Planner, Developer, Security, Reviewer);

            public static Scenario Pass() => new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.Good }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass });
        }

        private const string TaskText = "  Bana kullanıcı girişi olan bir bankacılık sistemi yaz.  ";
        private const string TaskTrim = "Bana kullanıcı girişi olan bir bankacılık sistemi yaz.";

        private static string ExpectedPlannerInput => $"[KULLANICI GÖREVİ]\n{TaskTrim}\n\n[FOREMAN ANALİZİ]\n{Fx.ForemanOut}";
        private static string ExpectedDeveloperInput => $"[KULLANICI GÖREVİ]\n{TaskTrim}\n\n[PLAN]\n{Fx.PlannerOut}";

        // ------------------------------------------------------------ V: sürüm kilidi

        private static void VersionTests()
        {
            T("V-1: App, A paketi + BuildValidator çekirdeğine bağlı (gömülü Program.cs SHA-256 = 7595cba0…)", () =>
            {
                Eq(CoreInfo.ExpectedProgramSha256, CoreInfo.ProgramSha256, "çekirdek hash");
                True(CoreInfo.IsExpectedVersion, "IsExpectedVersion");
                True(CoreInfo.HasBuildValidator, "BuildValidator işaretleri");
                True(CoreInfo.HasPromptAPackage, "A paketi görev aktarımı işaretleri");
            });
            T("V-2: gömülü kaynak, diskteki ../ProjectForeman/Program.cs ile bayt bayt aynı (derlenen çekirdek ile gösterilen sürüm aynı)", () =>
            {
                byte[] disk = File.ReadAllBytes(Path.Combine(_root, "ProjectForeman", "Program.cs"));
                Eq(CoreInfo.ProgramSource, Encoding.UTF8.GetString(disk), "kaynak");
            });
            T("V-3: Ayarlar ekranında gösterilen salt okunur değerler çekirdekteki sabitlerle aynı", () =>
            {
                string s = CoreInfo.ProgramSource;
                True(s.Contains($"private const string ApiEndpoint = \"{CoreInfo.ApiEndpoint}\";"), "ApiEndpoint");
                True(s.Contains($"private const int TimeoutSeconds = {CoreInfo.TimeoutSeconds};"), "TimeoutSeconds");
                True(s.Contains($"model = \"{CoreInfo.ModelName}\""), "model");
                True(s.Contains("temperature = 0.2") && CoreInfo.Temperature == 0.2, "temperature");
                True(s.Contains("RunQualityLoopAsync(developer, security, reviewer, developerTaskInput, 2,") && CoreInfo.MaxAttempts == 2 && ForemanOrchestrator.MaxAttempts == 2, "maxAttempts");
            });
            T("V-4: çekirdek derlemesi (ProjectForeman.dll) mevcut ForemanTests projesinin derlediği kaynağın aynısından üretilir (ProjectReference yolu)", () =>
            {
                string csproj = File.ReadAllText(Path.Combine(_root, "ProjectForeman.App", "ProjectForeman.App.csproj"));
                True(csproj.Contains("<ProjectReference Include=\"../ProjectForeman/ProjectForeman.csproj\" />"), "App → çekirdek ProjectReference");
                True(!Regex.IsMatch(csproj, @"<Compile\s+Include"), "App çekirdeği Compile Include ile almamalı");
                string tests = File.ReadAllText(Path.Combine(_root, "ForemanTests", "ForemanTests.csproj"));
                True(tests.Contains("<Compile Include=\"../ProjectForeman/Program.cs\" />"), "ForemanTests aynı Program.cs'i derler");
            });
        }

        // ------------------------------------------------------------ A: mimari / kapı atlatılamaz

        private static IEnumerable<string> UiSourceFiles()
        {
            foreach (string proj in new[] { "ProjectForeman.App", "ProjectForeman.WinForms" })
            {
                string dir = Path.Combine(_root, proj);
                if (!Directory.Exists(dir)) continue;
                foreach (string f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(_root, f).Replace('\\', '/');
                    if (rel.Contains("/obj/") || rel.Contains("/bin/")) continue;
                    yield return f;
                }
            }
        }

        private static string Rel(string f) => Path.GetRelativePath(_root, f).Replace('\\', '/');

        /// <summary>Kaynak metni, tam satır yorumları (// ve ///) çıkarılmış olarak okur; yorumdaki adlar çağrı sayılmaz.</summary>
        private static string Code(string f) => Regex.Replace(File.ReadAllText(f), @"(?m)^\s*//.*$", string.Empty);

        private static void ArchitectureTests()
        {
            T("A-1: GateDecision'ın public kurucusu yok ve çekirdek InternalsVisibleTo vermiyor (App/arayüz kapı kararı üretemez)", () =>
            {
                Eq(0, typeof(GateDecision).GetConstructors(BindingFlags.Public | BindingFlags.Instance).Length, "public ctor");
                bool ivt = typeof(GateDecision).Assembly.GetCustomAttributes<InternalsVisibleToAttribute>().Any();
                True(!ivt, "InternalsVisibleTo olmamalı");
                True(typeof(GateDecision).Assembly != typeof(ForemanOrchestrator).Assembly, "çekirdek ayrı derleme olmalı");
            });
            T("A-2: App/WinForms kaynaklarında kapı ve yayın yolunu atlatan hiçbir çağrı yok", () =>
            {
                string[] forbidden =
                {
                    "SecurityGate.", "PublishApprovedCode", "new GateDecision", "GateDecision.Error(",
                    "ProjectMemory.History", "buildValidator: null", "scanner: null",
                    "BindingFlags.NonPublic", "GetConstructor", "Activator.CreateInstance", "InternalsVisibleTo",
                    "SchemaConsistencyChecker.", "StaticVulnerabilityScanner.Scan(", "BuildValidator.Validate("
                };
                string[] forbiddenPatterns =
                {
                    @"\bnew\s+(?:[\w\.]+\.)?GateDecision\s*\(", @"\bGateDecision\s*\.\s*Error\s*\(", @"\bSecurityGate\s*\.",
                    @"\bFileGenerator\s*\.\s*PublishApprovedCode", @"\bProjectMemory\s*\.\s*History"
                };
                var hits = new List<string>();
                foreach (string f in UiSourceFiles())
                {
                    string text = Code(f);
                    foreach (string tok in forbidden)
                        if (text.Contains(tok)) hits.Add($"{Rel(f)}: {tok}");
                    foreach (string pat in forbiddenPatterns)
                        if (Regex.IsMatch(text, pat)) hits.Add($"{Rel(f)}: /{pat}/");
                }

                True(hits.Count == 0, "yasak çağrılar: " + string.Join(", ", hits));
            });
            T("A-3: kalite döngüsü, yayın ve denetim yalnızca orkestratörde ve tam bir kez çağrılır; BuildValidator ve SAST her zaman gerçek fonksiyonlardır", () =>
            {
                var where = new Dictionary<string, List<string>>
                {
                    ["RunQualityLoopAsync("] = new List<string>(),
                    ["QualityPipeline.PublishIfApproved("] = new List<string>(),
                    ["FileGenerator."] = new List<string>(),
                    ["RunAgentWithRetryAsync("] = new List<string>()
                };
                foreach (string f in UiSourceFiles())
                {
                    string text = Code(f);
                    foreach (var kv in where)
                    {
                        int n = Regex.Matches(text, Regex.Escape(kv.Key)).Count;
                        for (int i = 0; i < n; i++) kv.Value.Add(Rel(f));
                    }
                }

                const string orch = "ProjectForeman.App/Orchestration/ForemanOrchestrator.cs";
                True(where["RunQualityLoopAsync("].SequenceEqual(new[] { orch }), "RunQualityLoopAsync: " + string.Join(",", where["RunQualityLoopAsync("]));
                True(where["QualityPipeline.PublishIfApproved("].SequenceEqual(new[] { orch }), "PublishIfApproved: " + string.Join(",", where["QualityPipeline.PublishIfApproved("]));
                True(where["FileGenerator."].SequenceEqual(new[] { orch }), "FileGenerator: " + string.Join(",", where["FileGenerator."]));
                True(where["RunAgentWithRetryAsync("].SequenceEqual(new[] { orch, orch }), "RunAgentWithRetryAsync yalnızca Foreman+Planner: " + string.Join(",", where["RunAgentWithRetryAsync("]));

                string o = Code(Path.Combine(_root, orch));
                True(o.Contains("FileGenerator.SaveAuditReport(userTask, pipeline, publish, dir);"), "denetim çağrısı");
                True(o.Contains("scanner: observer.WrapScanner(StaticVulnerabilityScanner.Scan),"), "SAST gerçek fonksiyon");
                True(o.Contains("buildValidator: observer.WrapBuildValidator(BuildValidator.Validate));"), "BuildValidator gerçek fonksiyon");
                True(o.Contains("developerTaskInput, MaxAttempts,"), "maxAttempts sabiti");
            });
            T("A-4: App/WinForms dosya yazımı yalnızca kendi geçmiş/ayar/günlük dosyalarıyla sınırlı (Generated_* ve denetim raporu yalnızca çekirdek tarafından yazılır)", () =>
            {
                // Ad alanı önekli yazımlar da yakalanır (System.IO.File.WriteAllText, new System.IO.FileStream(...))
                var writeApis = new (string Name, string Pattern, bool CheckMode)[]
                {
                    ("File.Write*/Append*/Create/Delete/Move/Copy/Replace", @"\bFile\s*\.\s*(WriteAll\w*|AppendAll\w*|AppendText|Create\w*|Delete|Move|Copy|Replace|OpenWrite)\s*\(", false),
                    ("File.Open", @"\bFile\s*\.\s*Open\s*\(", true),
                    ("new FileStream", @"\bnew\s+(?:[\w\.]+\.)?FileStream\s*\(", true),
                    ("new StreamWriter", @"\bnew\s+(?:[\w\.]+\.)?StreamWriter\s*\(", false),
                    ("FileInfo yazma", @"\.\s*(OpenWrite|CreateText)\s*\(", false),
                    ("Directory.Delete/Move", @"\bDirectory\s*\.\s*(Delete|Move)\s*\(", false)
                };
                var allowed = new HashSet<string>
                {
                    "ProjectForeman.App/History/RunHistoryStore.cs",
                    "ProjectForeman.App/Settings/AppSettings.cs",
                    "ProjectForeman.App/Logging/RunLogWriter.cs",
                    // Otomatik arayüz paketi: yalnızca <çıktı>\Uygulama_Paketi\<yeni klasör> altına, üzerine yazmadan (AG-7 sınırları doğrular)
                    "ProjectForeman.App/AppGen/GeneratedAppProjectWriter.cs"
                };
                var hits = new List<string>();
                foreach (string f in UiSourceFiles())
                {
                    string text = Code(f);
                    bool fileWrites = false;
                    foreach (var api in writeApis)
                    {
                        var calls = Regex.Matches(text, api.Pattern);
                        if (calls.Count == 0) continue;
                        if (api.CheckMode)
                        {
                            // Salt okuma amaçlı FileStream/File.Open serbesttir (yazma kipi içermeyen çağrı)
                            bool writes = false;
                            foreach (Match m in calls)
                            {
                                int end = text.IndexOf(';', m.Index);
                                string stmt = end < 0 ? text.Substring(m.Index) : text.Substring(m.Index, end - m.Index);
                                if (Regex.IsMatch(stmt, @"FileAccess\s*\.\s*(Write|ReadWrite)|FileMode\s*\.\s*(Create|CreateNew|Append|OpenOrCreate|Truncate)")) writes = true;
                            }

                            if (!writes) continue;
                        }

                        fileWrites = true;
                        if (!allowed.Contains(Rel(f))) hits.Add($"{Rel(f)}: {api.Name}");
                    }

                    // Üretilen dosya adlarını içeren ve yazma API'si kullanan dosya yasak (izinli dosyalar bu adları yalnızca
                    // REDDETMEK için içerir; bu davranışı W-9 doğrular). Salt okuyan dosyalar (ör. OutputPresenter) serbest.
                    if (fileWrites && !allowed.Contains(Rel(f)) && Regex.IsMatch(text, "\"(Generated_Library\\.cs|Generated_Database\\.sql|Security_Audit_Report\\.md)\"")) hits.Add($"{Rel(f)}: Generated_* yolu");
                }

                True(hits.Count == 0, "izinsiz dosya yazımı: " + string.Join(", ", hits));
            });
            T("A-5: çekirdekte ajanlara yönelik tür kontrolü yalnızca Reviewer ham çıktısı için var; gözlemci gerçek ReviewerAgent türünü korur", () =>
            {
                var typeChecks = Regex.Matches(CoreInfo.ProgramSource, @"\b(as|is)\s+(Foreman|Planner|Developer|Security|Reviewer)Agent\b").Select(m => m.Value).ToList();
                True(typeChecks.SequenceEqual(new[] { "as ReviewerAgent" }), "çekirdek tür kontrolleri değişti, sarmalayıcılar gözden geçirilmeli: " + string.Join(",", typeChecks));
                True(CoreInfo.ProgramSource.Contains("record.RawReviewerOutput = (reviewer as ReviewerAgent)?.LastRawOutput ?? rev.Output;"), "ham çıktı satırı");
                var obs = new StepObserver(null);
                IAgent wrappedReviewer = obs.Wrap(new ReviewerAgent(), PipelineStage.Reviewer);
                True(wrappedReviewer is ReviewerAgent, "sarılmış gerçek Reviewer, ReviewerAgent türünde kalmalı");
                IAgent wrappedFake = obs.Wrap(new FakeAgent("x", null, "y"), PipelineStage.Reviewer);
                True(!(wrappedFake is ReviewerAgent), "sahte ajan ReviewerAgent'a dönüştürülmemeli");
            });
        }

        private static void LayerTests()
        {
            T("A-6: WinForms çekirdeğe doğrudan bağlanmaz: 'using ProjectForeman;' yok, csproj yalnızca App'e referans verir, NuGet paketi yok", () =>
            {
                string dir = Path.Combine(_root, "ProjectForeman.WinForms");
                True(Directory.Exists(dir), "WinForms projesi var");
                var hits = new List<string>();
                foreach (string f in UiSourceFiles().Where(x => Rel(x).StartsWith("ProjectForeman.WinForms/")))
                    if (Regex.IsMatch(File.ReadAllText(f), @"(?m)^\s*using\s+ProjectForeman\s*;")) hits.Add(Rel(f));
                True(hits.Count == 0, "çekirdek ad alanı kullanımı: " + string.Join(", ", hits));
                string csproj = File.ReadAllText(Path.Combine(dir, "ProjectForeman.WinForms.csproj"));
                var refs = Regex.Matches(csproj, "<ProjectReference Include=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
                True(refs.SequenceEqual(new[] { "../ProjectForeman.App/ProjectForeman.App.csproj" }), "ProjectReference: " + string.Join(",", refs));
                True(!csproj.Contains("PackageReference"), "WinForms NuGet paketi kullanmamalı");
                True(csproj.Contains("<TargetFramework>net8.0-windows</TargetFramework>") && csproj.Contains("<UseWindowsForms>true</UseWindowsForms>"), ".NET 8 WinForms");
            });
            T("A-7: görünüm modelleri bağımsız: Presentation/ViewModels yalnızca System ad alanlarını kullanır", () =>
            {
                var hits = new List<string>();
                foreach (string f in Directory.GetFiles(Path.Combine(_root, "ProjectForeman.App", "Presentation", "ViewModels"), "*.cs"))
                    foreach (Match m in Regex.Matches(File.ReadAllText(f), @"(?m)^\s*using\s+([\w\.]+)\s*;"))
                        if (!m.Groups[1].Value.StartsWith("System")) hits.Add(Rel(f) + ": " + m.Groups[1].Value);
                True(hits.Count == 0, "bağımlılık: " + string.Join(", ", hits));
            });
            T("A-8: arayüzde iptal/durdurma düğmesi yok (çekirdekte gerçek iptal desteği bulunmuyor)", () =>
            {
                var hits = new List<string>();
                foreach (string f in UiSourceFiles().Where(x => Rel(x).StartsWith("ProjectForeman.WinForms/")))
                {
                    string text = Code(f);
                    // Düğme kurucusu (ad alanı önekli olabilir) ve Text ataması
                    foreach (Match m in Regex.Matches(text, "new\\s+(?:[\\w\\.]+\\.)?(?:FlatButton|Button|ToolStripButton|ToolStripMenuItem)\\s*\\(\\s*\"([^\"]*)\""))
                        if (Regex.IsMatch(m.Groups[1].Value, "(?i)([iİ]ptal|durdur|cancel|stop)")) hits.Add(Rel(f) + ": " + m.Groups[1].Value);
                    foreach (Match m in Regex.Matches(text, "\\bText\\s*=\\s*\"([^\"]*)\""))
                        if (Regex.IsMatch(m.Groups[1].Value, "(?i)^\\W*([iİ]ptal|durdur|cancel|stop)\\b")) hits.Add(Rel(f) + ": Text=" + m.Groups[1].Value);
                    if (text.Contains("CancellationTokenSource")) hits.Add(Rel(f) + ": CancellationTokenSource");
                }

                True(hits.Count == 0, "iptal öğesi: " + string.Join(", ", hits));
            });
            T("P-7: kabuk görünüm modelleri — bağlantı metni yalnızca sunucunun bildirdiği model kimliğini gösterir; çekirdek sürüm etiketi doğru", () =>
            {
                var down = new ProbeResult { Reachable = false, Message = "Bağlantı kurulamadı" };
                Eq(ConnectionState.Unreachable, ShellPresenter.Connection(down).State, "ulaşılamıyor");
                var none = new ProbeResult { Reachable = true };
                Eq(ConnectionState.Unreachable, ShellPresenter.Connection(none).State, "model yok = hazır değil");
                var ok = new ProbeResult { Reachable = true };
                ok.ModelIds.Add("llama-3.2-3b-instruct");
                Eq("LM Studio · llama-3.2-3b-instruct", ShellPresenter.Connection(ok).Text, "metin");
                Eq(ConnectionState.Connected, ShellPresenter.Connection(ok).State, "bağlı");
                CoreVersionViewModel v = ShellPresenter.CoreVersion();
                True(v.IsExpected && v.Label.StartsWith("A paketi + BuildValidator (7595cba0"), "sürüm etiketi: " + v.Label);
            });
            T("P-8: LmStudioProbe — sahte sunucuya karşı model listesini okur; kapalı porta karşı ulaşılamıyor döner (model çağrısı yapmaz)", () =>
            {
                var l = new System.Net.HttpListener();
                int port = 0;
                for (int p = 47231; p < 47260 && port == 0; p++)
                {
                    try { l = new System.Net.HttpListener(); l.Prefixes.Add($"http://localhost:{p}/"); l.Start(); port = p; } catch { }
                }

                True(port != 0, "boş port");
                var served = Task.Run(async () =>
                {
                    var ctx = await l.GetContextAsync();
                    byte[] b = Encoding.UTF8.GetBytes("{\"data\":[{\"id\":\"llama-3.2-3b-instruct\"},{\"id\":\"text-embedding\"}]}");
                    ctx.Response.ContentType = "application/json"; ctx.Response.OutputStream.Write(b, 0, b.Length); ctx.Response.Close();
                    return ctx.Request.HttpMethod + " " + ctx.Request.Url!.AbsolutePath;
                });
                ProbeResult r = Run(LmStudioProbe.CheckAsync($"http://localhost:{port}/v1/models", TimeSpan.FromSeconds(5)));
                Eq("GET /v1/models", Run(served), "istek");
                True(r.Reachable && r.ModelIds.SequenceEqual(new[] { "llama-3.2-3b-instruct", "text-embedding" }), "modeller: " + string.Join(",", r.ModelIds));
                l.Stop();
                ProbeResult down = Run(LmStudioProbe.CheckAsync($"http://localhost:{port}/v1/models", TimeSpan.FromSeconds(3)));
                True(!down.Reachable, "kapalı port: " + down.Message);
            });
        }

        // ------------------------------------------------------------ O: orkestratör davranışı (sahte ajanlar)

        private static RunOutcome RunOrch(Scenario sc, string input, string dir, IProgress<PipelineEvent>? p = null)
        {
            return Run(new ForemanOrchestrator(sc.Agents).RunAsync(input, dir, p));
        }

        /// <summary>Main'in 3. adımının birebir aynısı: aynı ajanlarla doğrudan çekirdek çağrısı.</summary>
        private static PipelineResult RunReferenceLoop(Scenario sc)
        {
            return Run(QualityPipeline.RunQualityLoopAsync(sc.Developer, sc.Security, sc.Reviewer, ExpectedDeveloperInput, 2,
                buildValidator: BuildValidator.Validate));
        }

        private static Scenario Clone(Func<Scenario> make) => make();

        private static void AssertLoopEquivalent(Func<Scenario> make, string label)
        {
            Scenario a = make();
            string dir = Fx.TempDir();
            RunOutcome o = RunOrch(a, TaskText, dir);
            Eq(RunStatus.Completed, o.Status, label + " durum (" + o.ErrorMessage + ")");

            Scenario b = make();
            PipelineResult refP = RunReferenceLoop(b);

            SameText(Fx.Signature(refP), Fx.Signature(o.Pipeline!), label + ": PipelineResult/AttemptRecord alanları");
            True(a.Developer.Inputs.SequenceEqual(b.Developer.Inputs), label + ": Developer girdileri (retry/düzeltme girdileri dahil)");
            True(a.Security.Inputs.SequenceEqual(b.Security.Inputs), label + ": Security girdileri");
            True(a.Reviewer.Inputs.SequenceEqual(b.Reviewer.Inputs), label + ": Reviewer girdileri");
            True(a.Log.Skip(2).SequenceEqual(b.Log), label + ": döngü içi ajan çağrı sırası: " + string.Join(">", a.Log) + " / " + string.Join(">", b.Log));
            True(a.Log.Take(2).SequenceEqual(new[] { "Foreman", "Planner" }), label + ": Foreman → Planner önce");
        }

        private static void OrchestratorTests()
        {
            T("O-1: PASS akışı — ajan sırası, Foreman/Planner/Developer girdileri Main ile birebir; dosyalar ve denetim yazılır", () =>
            {
                Scenario sc = Scenario.Pass();
                string dir = Fx.TempDir();
                RunOutcome o = RunOrch(sc, TaskText, dir);
                Eq(RunStatus.Completed, o.Status, "durum");
                Eq(GateStatus.Pass, o.FinalGate, "nihai karar");
                True(sc.Log.SequenceEqual(new[] { "Foreman", "Planner", "Developer", "Security", "Reviewer" }), "sıra: " + string.Join(">", sc.Log));
                Eq(TaskTrim, sc.Foreman.Inputs.Single(), "Foreman girdisi (Trim, Main ile aynı)");
                Eq(ExpectedPlannerInput, sc.Planner.Inputs.Single(), "Planner girdisi");
                Eq(ExpectedDeveloperInput, sc.Developer.Inputs.Single(), "Developer girdisi");
                True(o.Publish!.Written, "yayın: " + o.Publish.Reason);
                True(File.Exists(Path.Combine(dir, "Generated_Library.cs")) && File.Exists(Path.Combine(dir, "Generated_Database.sql")), "üretilen dosyalar");
                True(File.Exists(o.AuditReportPath) && File.ReadAllText(o.AuditReportPath).Contains("## Görev #1"), "denetim raporu");
                Eq(Path.Combine(dir, "Security_Audit_Report.md"), o.AuditReportPath, "rapor yolu");
            });
            T("O-2: ProjectMemory kayıtları Main ile aynı metin ve sırada (model isteklerindeki hafıza bağlamı aynı kalır)", () =>
            {
                Scenario sc = Scenario.Pass();
                RunOrch(sc, TaskText, Fx.TempDir());
                var h = ProjectMemory.History.Select(x => Regex.Replace(x, @"^\[\d{2}:\d{2}:\d{2}\] ", "")).ToList();
                Eq($"[Foreman] Görev: \"{TaskTrim}\" -> Analiz: {Fx.ForemanOut}", h[0], "1. kayıt");
                Eq($"[Planner] Alt Görev Listesi: {Fx.PlannerOut}", h[1], "2. kayıt");
                True(h.Count >= 3 && h[2].StartsWith("[Developer] Deneme 1 Kod Çıktısı: "), "3. kayıt çekirdekten (Developer)");
            });
            T("O-3: kalite döngüsü eşdeğerliği — PASS: orkestratör ile Main'in doğrudan çekirdek çağrısı aynı kayıtları ve ajan girdilerini üretir", () =>
                AssertLoopEquivalent(Scenario.Pass, "PASS"));
            T("O-4: eşdeğerlik — derleme hatası [B1] sonra düzeltme: Security/Reviewer 1. denemede atlanır, 2. deneme girdisi aynı", () =>
                AssertLoopEquivalent(() => new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.BuildBroken, Fx.Good }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), "B1→PASS"));
            T("O-5: eşdeğerlik — SAST engelleyici bulgu (iki denemede de) → FAIL", () =>
                AssertLoopEquivalent(() => new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.Sqli, Fx.Sqli }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), "SAST"));
            T("O-6: eşdeğerlik — Reviewer iki kez FAIL → FAIL, deneme sınırı 2", () =>
                AssertLoopEquivalent(() => new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.Good, Fx.Good }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerFail }), "Reviewer FAIL"));
            T("O-7: eşdeğerlik — Developer iki kez hata (retry dahil) → ERROR, döngü erken biter", () =>
                AssertLoopEquivalent(() => new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { "Hata: model yok", "Hata: model yok" }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), "Developer ERROR"));
            T("O-8: eşdeğerlik — Security iki kez hata → ERROR", () =>
                AssertLoopEquivalent(() => new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.Good }, new[] { "Hata: zaman aşımı", "Hata: zaman aşımı" }, new[] { Fx.ReviewerPass }), "Security ERROR"));
            T("O-8b: sarmalayıcılar ajan çıktısını hiç değiştirmez (baştaki/sondaki boşluk ve satır sonları dahil) — Planner/Developer girdileri ve kayıtlar aynı", () =>
            {
                const string fo = "\n  " + Fx.ForemanOut + "  \n\n";
                const string po = "\t" + Fx.PlannerOut + "\r\n ";
                string go = "\n\n" + Fx.Good + "\n   ";
                Func<Scenario> make = () => new Scenario(new[] { fo }, new[] { po }, new[] { go }, new[] { " " + Fx.SecurityOut + " \n" }, new[] { Fx.ReviewerPass + "\n" });
                Scenario sc = make();
                RunOutcome o = RunOrch(sc, TaskText, Fx.TempDir());
                Eq($"[KULLANICI GÖREVİ]\n{TaskTrim}\n\n[FOREMAN ANALİZİ]\n{fo}", sc.Planner.Inputs.Single(), "Planner girdisi (Foreman çıktısı aynen)");
                Eq($"[KULLANICI GÖREVİ]\n{TaskTrim}\n\n[PLAN]\n{po}", sc.Developer.Inputs.Single(), "Developer girdisi (Planner çıktısı aynen)");
                Eq(go, o.Pipeline!.Attempts[0].DeveloperOutput, "DeveloperOutput aynen");
                Eq(fo, o.ForemanAnalysis, "ForemanAnalysis aynen");
                Scenario b = make();
                b.Foreman.ExecuteTaskAsync(TaskTrim); b.Planner.ExecuteTaskAsync("x");
                PipelineResult r = Run(QualityPipeline.RunQualityLoopAsync(b.Developer, b.Security, b.Reviewer, $"[KULLANICI GÖREVİ]\n{TaskTrim}\n\n[PLAN]\n{po}", 2, buildValidator: BuildValidator.Validate));
                SameText(Fx.Signature(r), Fx.Signature(o.Pipeline!), "kayıtlar");
            });
            T("O-9: Foreman retry — 1. çağrı hata, 2. çağrı aynı girdiyle; olaylarda aynı adımın 2. çağrısı olarak görünür", () =>
            {
                var sc = new Scenario(new[] { "Hata: geçici", Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.Good }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass });
                var p = new SyncProgress();
                RunOutcome o = RunOrch(sc, TaskText, Fx.TempDir(), p);
                Eq(RunStatus.Completed, o.Status, "durum");
                Eq(2, sc.Foreman.Calls, "Foreman çağrı sayısı");
                True(sc.Foreman.Inputs.All(i => i == TaskTrim), "retry aynı girdi");
                var fe = p.Events.Where(e => e.Stage == PipelineStage.Foreman).ToList();
                True(fe.Count == 4 && fe[1].State == StageState.Failed && fe[1].Call == 1 && fe[2].State == StageState.Started && fe[2].Call == 2 && fe[3].State == StageState.Succeeded, "olaylar: " + string.Join(" | ", fe));
            });
            T("O-10: Foreman iki kez hata → görev biter: Planner/Developer çağrılmaz, dosya ve denetim kaydı YAZILMAZ (Main ile aynı), hafızaya yazılmaz", () =>
            {
                var sc = new Scenario(new[] { "Hata: a", "Hata: b" }, new[] { Fx.PlannerOut }, new[] { Fx.Good }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass });
                string dir = Fx.TempDir();
                RunOutcome o = RunOrch(sc, TaskText, dir);
                Eq(RunStatus.ForemanFailed, o.Status, "durum");
                Eq("Hata: b", o.ErrorMessage, "hata metni");
                Eq(0, sc.Planner.Calls + sc.Developer.Calls + sc.Security.Calls + sc.Reviewer.Calls, "sonraki ajanlar");
                Eq(0, Directory.GetFiles(dir).Length, "klasörde dosya olmamalı");
                Eq(0, ProjectMemory.History.Count, "hafıza");
                True(o.Pipeline == null && o.FinalGate == null, "kalite döngüsü yok");
            });
            T("O-11: Planner iki kez hata → Developer çağrılmaz, dosya/denetim yok; hafızada yalnızca Foreman kaydı", () =>
            {
                var sc = new Scenario(new[] { Fx.ForemanOut }, new[] { "Hata: x", "Hata: y" }, new[] { Fx.Good }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass });
                string dir = Fx.TempDir();
                RunOutcome o = RunOrch(sc, TaskText, dir);
                Eq(RunStatus.PlannerFailed, o.Status, "durum");
                Eq(2, sc.Planner.Calls, "Planner retry");
                True(sc.Planner.Inputs.All(i => i == ExpectedPlannerInput), "retry aynı girdi");
                Eq(0, sc.Developer.Calls, "Developer");
                Eq(0, Directory.GetFiles(dir).Length, "dosya yok");
                Eq(1, ProjectMemory.History.Count, "hafıza");
            });
            T("O-12: BuildValidator her denemede gerçekten çağrılır; derleme hatasında dosya yazılmaz, denetim [B1] içerir", () =>
            {
                var sc = new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.BuildBroken, Fx.BuildBroken }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass });
                var p = new SyncProgress();
                string dir = Fx.TempDir();
                RunOutcome o = RunOrch(sc, TaskText, dir, p);
                Eq(GateStatus.Fail, o.FinalGate, "karar");
                var bv = p.Events.Where(e => e.Stage == PipelineStage.BuildValidation && e.State == StageState.Started).Select(e => e.Attempt).ToList();
                True(bv.SequenceEqual(new[] { 1, 2 }), "doğrulayıcı çağrıları: " + string.Join(",", bv));
                True(o.Pipeline!.Attempts.All(a => a.BuildValidation != null && a.BuildValidation.Status == BuildValidationStatus.Failed), "kayıtlar");
                Eq(0, sc.Security.Calls + sc.Reviewer.Calls, "Security/Reviewer atlanır");
                True(!o.FilesWritten && !File.Exists(Path.Combine(dir, "Generated_Library.cs")), "dosya yazılmaz");
                True(File.ReadAllText(o.AuditReportPath).Contains("[B1]"), "denetim [B1]");
            });
            T("O-13: olay sırası (PASS) gerçek çağrı sırasını izler; kapı kararı yalnızca işlem sonunda (IsFinalResult) bildirilir", () =>
            {
                var p = new SyncProgress();
                RunOrch(Scenario.Pass(), TaskText, Fx.TempDir(), p);
                string seq = string.Join(" ", p.Events.Select(e => $"{e.Stage}:{e.State}:{e.Attempt}"));
                const string expected =
                    "Run:Started:0 Foreman:Started:0 Foreman:Succeeded:0 Planner:Started:0 Planner:Succeeded:0 " +
                    "Developer:Started:1 Developer:Succeeded:1 Sast:Started:1 Sast:Succeeded:1 BuildValidation:Started:1 BuildValidation:Succeeded:1 " +
                    "Security:Started:1 Security:Succeeded:1 Reviewer:Started:1 Reviewer:Succeeded:1 Gate:Succeeded:1 Publish:Succeeded:0 Audit:Succeeded:0 Run:Succeeded:0";
                Eq(expected, seq, "olay sırası");
                True(p.Events.Where(e => e.Stage == PipelineStage.Gate).All(e => e.IsFinalResult), "kapı olayları sonuç olayı");
                int gateIdx = p.Events.FindIndex(e => e.Stage == PipelineStage.Gate);
                int lastReviewer = p.Events.FindLastIndex(e => e.Stage == PipelineStage.Reviewer);
                True(gateIdx > lastReviewer, "kapı olayı döngüden sonra");
            });
            T("O-14: deneme numaraları — [B1] sonrası 2. deneme; Developer retry aynı denemede kalır (Call=2)", () =>
            {
                var p = new SyncProgress();
                var sc = new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { "Hata: geçici", Fx.BuildBroken, Fx.Good }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass });
                RunOutcome o = RunOrch(sc, TaskText, Fx.TempDir(), p);
                Eq(2, o.Pipeline!.AttemptsUsed, "deneme sayısı");
                var dev = p.Events.Where(e => e.Stage == PipelineStage.Developer && e.State != StageState.Started).Select(e => $"{e.State}:a{e.Attempt}:c{e.Call}").ToList();
                True(dev.SequenceEqual(new[] { "Failed:a1:c1", "Succeeded:a1:c2", "Succeeded:a2:c1" }), "Developer olayları: " + string.Join(",", dev));
                var gates = p.Events.Where(e => e.Stage == PipelineStage.Gate).Select(e => $"{e.State}:a{e.Attempt}").ToList();
                True(gates.SequenceEqual(new[] { "Failed:a1", "Succeeded:a2" }), "kapı olayları: " + string.Join(",", gates));
            });
            T("O-15: geçersiz girdi — boş, boşluk ve 'exit' hiçbir ajana gönderilmez (Main ile aynı)", () =>
            {
                foreach (string bad in new[] { "", "   ", "exit", "  EXIT " })
                {
                    Scenario sc = Scenario.Pass();
                    string dir = Fx.TempDir();
                    RunOutcome o = RunOrch(sc, bad, dir);
                    Eq(RunStatus.InvalidInput, o.Status, $"'{bad}'");
                    Eq(0, sc.Log.Count, $"'{bad}' ajan çağrısı");
                    Eq(0, Directory.GetFiles(dir).Length, $"'{bad}' dosya");
                }
            });
            T("O-16: çıktı klasörü bir proje klasörünün içindeyse (veya göreli yol) çalıştırma başlamaz, hiçbir dosya yazılmaz", () =>
            {
                string proj = Fx.TempDir();
                File.WriteAllText(Path.Combine(proj, "Herhangi.csproj"), "<Project />");
                string inside = Path.Combine(proj, "alt", "cikti");
                foreach (string d in new[] { proj, inside, "goreli/klasor", "" })
                {
                    Scenario sc = Scenario.Pass();
                    RunOutcome o = RunOrch(sc, TaskText, d);
                    Eq(RunStatus.InvalidOutputDirectory, o.Status, $"'{d}' ({o.ErrorMessage})");
                    Eq(0, sc.Log.Count, $"'{d}' ajan çağrısı");
                }

                True(!Directory.Exists(inside), "alt klasör oluşturulmamalı");
                Eq(1, Directory.GetFiles(proj).Length, "proje klasörüne dosya yazılmamalı");
                True(!OutputDirectoryPolicy.Check(Path.Combine(_root, "ProjectForeman")).Ok, "çekirdek proje klasörü reddedilir");
            });
            T("O-17: aynı anda ikinci çalıştırma reddedilir (Busy) ve hiçbir ajanı çağırmaz; ilk çalıştırma bitince kilit açılır", () =>
            {
                var gate = new TaskCompletionSource<string>();
                var sc1 = Scenario.Pass();
                var blocking = new FakeAgent("Foreman", sc1.Log).Then(_ => gate.Task);
                var agents1 = new ForemanAgents(blocking, sc1.Planner, sc1.Developer, sc1.Security, sc1.Reviewer);
                Task<RunOutcome> first = new ForemanOrchestrator(agents1).RunAsync(TaskText, Fx.TempDir());
                True(ForemanOrchestrator.IsRunning, "ilk çalıştırma sürüyor");
                Scenario sc2 = Scenario.Pass();
                RunOutcome second = RunOrch(sc2, TaskText, Fx.TempDir());
                Eq(RunStatus.Busy, second.Status, "ikinci çalıştırma");
                Eq(0, sc2.Log.Count, "ikinci çalıştırma ajan çağırmamalı");
                gate.SetResult(Fx.ForemanOut);
                Eq(RunStatus.Completed, Run(first).Status, "ilk çalıştırma tamamlanır");
                True(!ForemanOrchestrator.IsRunning, "kilit açıldı");
                Eq(RunStatus.Completed, RunOrch(Scenario.Pass(), TaskText, Fx.TempDir()).Status, "sonraki çalıştırma");
            });
            T("O-18: ajan istisnası programı kapatmaz → Crashed; denetim yazılmaz; kilit açılır; sarmalayıcı istisnayı değiştirmeden iletir", () =>
            {
                var sc = Scenario.Pass();
                var throwing = new FakeAgent("Developer", sc.Log).Then(_ => throw new InvalidOperationException("sahte çöküş"));
                var agents = new ForemanAgents(sc.Foreman, sc.Planner, throwing, sc.Security, sc.Reviewer);
                string dir = Fx.TempDir();
                var p = new SyncProgress();
                RunOutcome o = Run(new ForemanOrchestrator(agents).RunAsync(TaskText, dir, p));
                Eq(RunStatus.Crashed, o.Status, "durum");
                Eq("InvalidOperationException: sahte çöküş", o.ErrorMessage, "istisna türü ve mesajı korunur");
                Eq(0, Directory.GetFiles(dir).Length, "dosya yok");
                True(p.Events.Any(e => e.Stage == PipelineStage.Developer && e.State == StageState.Failed), "Developer Failed olayı");
                True(!ForemanOrchestrator.IsRunning, "kilit açıldı");
            });
            T("O-19: denetim raporu aynı klasörde ekleme yapar; önceki görev bölümü bayt bayt korunur", () =>
            {
                string dir = Fx.TempDir();
                RunOutcome o1 = RunOrch(Scenario.Pass(), TaskText, dir);
                string first = File.ReadAllText(o1.AuditReportPath);
                RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.Sqli, Fx.Sqli }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), TaskText, dir);
                string both = File.ReadAllText(o1.AuditReportPath);
                True(both.StartsWith(first, StringComparison.Ordinal), "ilk bölüm korunmalı");
                True(both.Contains("## Görev #1") && both.Contains("## Görev #2"), "iki görev");
            });
            T("O-20: FAIL sonrası önceden yazılmış onaylı dosyalar korunur (çekirdeğin davranışı orkestratörde de geçerli)", () =>
            {
                string dir = Fx.TempDir();
                RunOrch(Scenario.Pass(), TaskText, dir);
                byte[] cs = File.ReadAllBytes(Path.Combine(dir, "Generated_Library.cs"));
                RunOutcome o = RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.Sqli, Fx.Sqli }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), TaskText, dir);
                Eq(GateStatus.Fail, o.FinalGate, "karar");
                True(cs.SequenceEqual(File.ReadAllBytes(Path.Combine(dir, "Generated_Library.cs"))), "eski onaylı dosya değişmemeli");
            });
        }

        // ------------------------------------------------------------ P: sunum katmanı

        private static void PresentationTests()
        {
            T("P-1: AttemptSummary — kaydı olmayan adım 'Çalışmadı' (NotRun) gösterilir, asla 'Geçti' değil ([B1] denemesinde Security/Reviewer)", () =>
            {
                var sc = new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.BuildBroken, Fx.BuildBroken }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass });
                RunOutcome o = RunOrch(sc, TaskText, Fx.TempDir());
                AttemptSummary s = AttemptSummary.From(o.Pipeline!.Attempts[0]);
                Eq(StepOutcome.Failed, s.Steps.Single(x => x.Name == "BuildValidator").Outcome, "Build");
                Eq(StepOutcome.NotRun, s.Steps.Single(x => x.Name == "Security").Outcome, "Security");
                Eq(StepOutcome.NotRun, s.Steps.Single(x => x.Name == "Reviewer").Outcome, "Reviewer");
                Eq(StepOutcome.Failed, s.Steps.Single(x => x.Name == "Karar kapısı").Outcome, "Kapı");
                True(s.GateReasons.Any(r => r.StartsWith("[B1]")), "gerekçe");
            });
            T("P-2: AttemptSummary — BuildValidation kaydı yoksa NotRun; SAST engelleyici → Failed", () =>
            {
                var rec = new AttemptRecord { Attempt = 1, DeveloperOutput = "x" };
                Eq(StepOutcome.NotRun, AttemptSummary.From(rec).Steps.Single(x => x.Name == "BuildValidator").Outcome, "null build");
                Eq(StepOutcome.NotRun, AttemptSummary.From(rec).Steps.Single(x => x.Name == "SAST").Outcome, "null scan");
                var sc = new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.Sqli, Fx.Sqli }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass });
                RunOutcome o = RunOrch(sc, TaskText, Fx.TempDir());
                Eq(StepOutcome.Failed, AttemptSummary.From(o.Pipeline!.Attempts[0]).Steps.Single(x => x.Name == "SAST").Outcome, "SAST");
            });
            T("P-3: CodeSections çekirdeğin CodeFenceParser'ı ile C# ve SQL'i ayırır", () =>
            {
                CodeSections c = CodeSections.From(Fx.Good);
                Eq(Fx.BvCs.Trim(), c.CSharp, "C#");
                Eq(Fx.BvSql.Trim(), c.Sql, "SQL");
                Eq(2, c.BlockCount, "blok");
                True(CodeSections.From(null).IsEmpty && CodeSections.From("  ").IsEmpty, "boş");
            });
            T("P-4: RunHistoryStore — yalnızca ekleme; bozuk satır atlanır ve sayılır; Dashboard sayıları gerçek kayıtlardan", () =>
            {
                string path = Path.Combine(Fx.TempDir(), "h", "run_history.jsonl");
                var store = new RunHistoryStore(path);
                Eq(0, store.Load().Entries.Count, "boş");
                Eq(0, DashboardStats.From(store.Load().Entries).TotalRuns, "boş dashboard");
                Eq((double?)null, DashboardStats.From(store.Load().Entries).AverageDurationSeconds, "boş ortalama");

                RunOutcome pass = RunOrch(Scenario.Pass(), TaskText, Fx.TempDir());
                RunOutcome fail = RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.BuildBroken, Fx.BuildBroken }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), TaskText, Fx.TempDir());
                RunOutcome fore = RunOrch(new Scenario(new[] { "Hata: a", "Hata: b" }, new string[0], new string[0], new string[0], new string[0]), TaskText, Fx.TempDir());
                store.Append(RunHistoryEntry.From(pass, CoreInfo.ProgramSha256));
                File.AppendAllText(path, "{bozuk\n");
                store.Append(RunHistoryEntry.From(fail, CoreInfo.ProgramSha256));
                store.Append(RunHistoryEntry.From(fore, CoreInfo.ProgramSha256));
                HistoryLoadResult r = store.Load();
                Eq(3, r.Entries.Count, "kayıt");
                Eq(1, r.UnreadableLines, "bozuk satır");
                DashboardStats d = DashboardStats.From(r.Entries);
                Eq(3, d.TotalRuns, "toplam");
                Eq(2, d.CompletedRuns, "tamamlanan");
                Eq(1, d.Pass, "PASS");
                Eq(1, d.Fail, "FAIL");
                Eq(1, d.EarlyStops, "erken durma");
                Eq(1, d.FilesWritten, "yazılan");
                Eq(2, d.BuildFailures, "derleme hatası (2 deneme)");
                Eq(TaskTrim, r.Entries[0].Task, "görev metni (Türkçe karakterler)");
                Eq(CoreInfo.ExpectedProgramSha256, r.Entries[0].CoreSha256, "çekirdek hash kaydı");
            });
            T("P-5: ConsoleCapture — iş parçacıkları arasında kayıpsız; Drain yalnızca yeni metni verir", () =>
            {
                var cap = new ConsoleCapture();
                Parallel.For(0, 200, i => cap.WriteLine("satır " + i));
                string d1 = cap.Drain();
                Eq(200, d1.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length, "satır sayısı");
                Eq(string.Empty, cap.Drain(), "ikinci drain boş");
                cap.Write("ek");
                Eq("ek", cap.Drain(), "yeni metin");
                True(cap.GetAllText().EndsWith("ek"), "tüm metin");
            });
            T("P-6: AppSettings — bozuk ayar dosyası varsayılana döner ve dosyayı silmez; kayıt/yükleme Türkçe yol korunur", () =>
            {
                string dir = Fx.TempDir();
                string path = Path.Combine(dir, "settings.json");
                File.WriteAllText(path, "{{{");
                AppSettings s = AppSettings.Load(path);
                Eq(AppSettings.DefaultOutputDirectory(), s.OutputDirectory, "varsayılan");
                True(File.Exists(path), "bozuk dosya silinmemeli");
                s.OutputDirectory = Path.Combine(dir, "Çıktılar Şğü");
                s.Save(path);
                Eq(s.OutputDirectory, AppSettings.Load(path).OutputDirectory, "yeniden yükleme");
            });
        }

        // ------------------------------------------------------------ W: Ajan Akışı / Yeni Görev sunucuları

        private static (RunOutcome Outcome, List<PipelineEvent> Events) RunWithEvents(Scenario sc)
        {
            var p = new SyncProgress();
            RunOutcome o = RunOrch(sc, TaskText, Fx.TempDir(), p);
            return (o, p.Events.ToList());
        }

        private static RunSession Replay(List<PipelineEvent> events, int count, RunOutcome? outcome)
        {
            var s = new RunSession(TaskText, "/tmp/x");
            foreach (PipelineEvent e in events.Take(count)) s.Add(e);
            if (outcome != null) s.Complete(outcome);
            return s;
        }

        private static StepRowViewModel Row(WorkflowViewModel vm, string group, string name)
        {
            StepGroupViewModel g = vm.Groups.FirstOrDefault(x => x.Title.StartsWith(group)) ?? throw new AssertException("grup yok: " + group + " / " + string.Join(",", vm.Groups.Select(x => x.Title)));
            return g.Rows.FirstOrDefault(r => r.Name == name) ?? throw new AssertException("satır yok: " + group + "/" + name);
        }

        private static void WorkflowTests()
        {
            T("W-1: canlı akış — olayların HER ara noktasında kapı satırı sonuç göstermez (PASS/FAIL yok), çalışan adım 'Çalışıyor'", () =>
            {
                foreach (Func<Scenario> make in new Func<Scenario>[] { Scenario.Pass,
                    () => new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.BuildBroken, Fx.Good }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }) })
                {
                    var (o, ev) = RunWithEvents(make());
                    for (int k = 0; k <= ev.Count; k++)
                    {
                        WorkflowViewModel vm = WorkflowPresenter.Build(Replay(ev, k, null), DateTime.UtcNow);
                        True(vm.IsRunning && vm.OverallKind == StatusKind.Running, $"k={k}: çalışıyor");
                        foreach (StepGroupViewModel g in vm.Groups.Where(x => x.Title.StartsWith("Deneme")))
                        {
                            StepRowViewModel gate = g.Rows.Single(r => r.Name == "Karar kapısı");
                            True(gate.Phase == StepPhase.AwaitingResult && gate.StateText != "PASS" && gate.StateText != "FAIL", $"k={k} {g.Title}: kapı canlı sonuç göstermemeli ({gate.StateText})");
                        }

                        True(string.IsNullOrEmpty(vm.DecisionText) && vm.DecisionReasons.Count == 0, $"k={k}: karar metni yok");
                        True(vm.Groups.Last().Rows.All(r => r.Phase == StepPhase.Pending), $"k={k}: yayın/denetim bekliyor");
                    }
                }
            });
            T("W-2: canlı akış — Planner başladığında Foreman 'Tamamlandı', Planner 'Çalışıyor', deneme grubu henüz yok", () =>
            {
                var (o, ev) = RunWithEvents(Scenario.Pass());
                int k = ev.FindIndex(e => e.Stage == PipelineStage.Planner && e.State == StageState.Started) + 1;
                WorkflowViewModel vm = WorkflowPresenter.Build(Replay(ev, k, null), DateTime.UtcNow);
                Eq(StepPhase.Succeeded, Row(vm, "Hazırlık", "Foreman").Phase, "Foreman");
                Eq(StepPhase.Running, Row(vm, "Hazırlık", "Planner").Phase, "Planner");
                True(!vm.Groups.Any(g => g.Title.StartsWith("Deneme")), "deneme grubu olmamalı");
                int k2 = ev.FindIndex(e => e.Stage == PipelineStage.BuildValidation && e.State == StageState.Started) + 1;
                WorkflowViewModel vm2 = WorkflowPresenter.Build(Replay(ev, k2, null), DateTime.UtcNow);
                Eq(StepPhase.Succeeded, Row(vm2, "Deneme 1", "SAST").Phase, "SAST bitti");
                Eq(StepPhase.Running, Row(vm2, "Deneme 1", "BuildValidator").Phase, "BuildValidator çalışıyor");
                Eq(StepPhase.Pending, Row(vm2, "Deneme 1", "Security").Phase, "Security bekliyor");
            });
            T("W-3: bitmiş akış [B1]→PASS — 1. denemede Security/Reviewer 'Çalışmadı', kapı FAIL [B1]; 2. deneme PASS; dosyalar yazıldı, denetim eklendi", () =>
            {
                var (o, ev) = RunWithEvents(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.BuildBroken, Fx.Good }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }));
                WorkflowViewModel vm = WorkflowPresenter.Build(Replay(ev, ev.Count, o), DateTime.UtcNow);
                True(!vm.IsRunning, "bitti");
                Eq(StepPhase.Failed, Row(vm, "Deneme 1", "BuildValidator").Phase, "build");
                Eq(StepPhase.NotRun, Row(vm, "Deneme 1", "Security").Phase, "security");
                Eq("Çalışmadı", Row(vm, "Deneme 1", "Reviewer").StateText, "reviewer");
                StepRowViewModel g1 = Row(vm, "Deneme 1", "Karar kapısı");
                True(g1.StateText == "FAIL" && g1.Detail.Contains("[B1]"), "kapı 1: " + g1.StateText + " " + g1.Detail);
                Eq("PASS", Row(vm, "Deneme 2", "Karar kapısı").StateText, "kapı 2");
                Eq("PASS", Row(vm, "Deneme 2", "Reviewer").StateText, "reviewer 2");
                Eq("Yazıldı", Row(vm, "Sonuç", "Dosya yayını").StateText, "yayın");
                Eq("Eklendi", Row(vm, "Sonuç", "Denetim raporu").StateText, "denetim");
                Eq(StatusKind.Success, vm.OverallKind, "genel");
                True(vm.DecisionReasons.SequenceEqual(o.Pipeline!.FinalDecision.Reasons), "gerekçeler çekirdekten aynen");
                True(vm.Groups[1].Title == "Deneme 1 / 2" && vm.Groups[2].Title == "Deneme 2 / 2", "başlıklar: " + string.Join(",", vm.Groups.Select(g => g.Title)));
            });
            T("W-4: Foreman iki kez hata — Foreman 'Hata' (2 çağrı), Planner 'Çalışmadı', deneme grubu yok; denetim 'Yazılmadı' ve nedeni; çekirdeğin hata metni gösterilir", () =>
            {
                var (o, ev) = RunWithEvents(new Scenario(new[] { "Hata: Sunucu 500 kodu döndürdü.", "Hata: Sunucu 500 kodu döndürdü." }, new string[0], new string[0], new string[0], new string[0]));
                WorkflowViewModel vm = WorkflowPresenter.Build(Replay(ev, ev.Count, o), DateTime.UtcNow);
                StepRowViewModel f = Row(vm, "Hazırlık", "Foreman");
                True(f.Phase == StepPhase.Failed && f.Calls == 2, "Foreman: " + f.Phase + " " + f.Calls);
                Eq(StepPhase.NotRun, Row(vm, "Hazırlık", "Planner").Phase, "Planner");
                True(!vm.Groups.Any(g => g.Title.StartsWith("Deneme")), "deneme yok");
                StepRowViewModel a = Row(vm, "Sonuç", "Denetim raporu");
                True(a.StateText == "Yazılmadı" && a.Detail.Contains("konsol programıyla aynı"), "denetim: " + a.Detail);
                True(vm.Errors.Contains("Hata: Sunucu 500 kodu döndürdü."), "hata metni");
                Eq("Foreman adımı tamamlanamadı", vm.OverallText, "genel");
            });
            T("W-5: Developer retry — aynı denemede kalır; satır 'Tamamlandı' ve 'yeniden denendi' notu, çağrı sayısı 2", () =>
            {
                var (o, ev) = RunWithEvents(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { "Hata: geçici", Fx.Good }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }));
                WorkflowViewModel vm = WorkflowPresenter.Build(Replay(ev, ev.Count, o), DateTime.UtcNow);
                StepRowViewModel d = Row(vm, "Deneme 1", "Developer");
                True(d.Phase == StepPhase.Succeeded && d.Calls == 2 && d.Detail.Contains("yeniden denendi"), $"Developer: {d.Phase} {d.Calls} '{d.Detail}'");
                Eq(1, vm.Groups.Count(g => g.Title.StartsWith("Deneme")), "tek deneme");
            });
            T("W-6: bitmiş akışta kesin kaynak çekirdeğin kaydıdır — olaylar eksik olsa da satırlar AttemptRecord'dan gelir", () =>
            {
                var (o, ev) = RunWithEvents(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.Sqli, Fx.Sqli }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }));
                WorkflowViewModel vm = WorkflowPresenter.Build(Replay(ev, 0, o), DateTime.UtcNow);
                Eq(2, vm.Groups.Count(g => g.Title.StartsWith("Deneme")), "iki deneme (kayıttan)");
                Eq("Engelleyici bulgu", Row(vm, "Deneme 1", "SAST").StateText, "SAST");
                Eq(StatusKind.Danger, vm.OverallKind, "FAIL");
                Eq("Yazılmadı", Row(vm, "Sonuç", "Dosya yayını").StateText, "yayın");
            });
            T("W-7: rozet — çalışırken IsRunning ve başlangıç zamanı; bitince karar metni", () =>
            {
                var (o, ev) = RunWithEvents(Scenario.Pass());
                RunBadgeViewModel live = WorkflowPresenter.Badge(Replay(ev, 3, null));
                True(live.IsRunning && live.Kind == StatusKind.Running && live.StartedUtc.HasValue, "canlı rozet");
                RunBadgeViewModel done = WorkflowPresenter.Badge(Replay(ev, ev.Count, o));
                True(!done.IsRunning && done.Kind == StatusKind.Success && done.Text.StartsWith("PASS"), "bitmiş rozet: " + done.Text);
                Eq("Hazır", WorkflowPresenter.Badge(null).Text, "boş");
            });
            T("W-8: Yeni Görev kuralları — boş/exit/çalışırken/geçersiz klasörde çalıştırılamaz; geçerli klasör ve metinle çalıştırılabilir", () =>
            {
                OutputFolderViewModel ok = TaskPresenter.OutputFolder(Fx.TempDir());
                True(ok.IsValid, "geçerli klasör");
                string proj = Fx.TempDir();
                File.WriteAllText(Path.Combine(proj, "A.csproj"), "<Project />");
                OutputFolderViewModel bad = TaskPresenter.OutputFolder(Path.Combine(proj, "out"));
                True(!bad.IsValid && bad.Message.Contains("proje"), "proje içi: " + bad.Message);
                True(!TaskPresenter.CanRun("", ok, false).CanRun, "boş");
                True(!TaskPresenter.CanRun(" EXIT ", ok, false).CanRun, "exit");
                True(!TaskPresenter.CanRun("görev", ok, true).CanRun, "çalışırken");
                True(!TaskPresenter.CanRun("görev", bad, false).CanRun, "geçersiz klasör");
                True(TaskPresenter.CanRun("görev", ok, false).CanRun, "geçerli");
                RunConditionsViewModel c = TaskPresenter.RunConditions();
                True(c.Endpoint == CoreInfo.ApiEndpoint && c.Timeout.StartsWith("300") && c.MaxAttempts.StartsWith("2") && c.CoreIsExpected, "koşullar");
                Eq(3, SampleTasks.All.Count, "örnek görev");
                // Gerçek model testindeki (ForemanLlmRunner) görev metinlerinin aynısı
                string[] expectedTasks =
                {
                    "Bana bir kütüphane yönetim sistemi yap.",
                    "Bana kullanıcı girişi (login) olan ve hesaplar arası para transferi (EFT/Havale) yapan bir bankacılık veritabanı ve C# arka plan sistemi yaz.",
                    "Bana ürün, müşteri ve sipariş yönetimi olan basit bir e-ticaret veritabanı ve C# arka plan sistemi yaz."
                };
                True(SampleTasks.All.Select(t => t.Text).SequenceEqual(expectedTasks), "örnek görev metinleri");
                string runnerPath = Path.Combine(_root, "ForemanLlmRunner", "Program.cs");
                if (File.Exists(runnerPath))
                {
                    string runner = File.ReadAllText(runnerPath);
                    True(expectedTasks.All(runner.Contains), "koşturucudaki metinlerle aynı");
                }
            });
            T("W-9: RunLogWriter — üretilen dosya adlarına, .cs uzantısına ve proje klasörlerine yazmaz; geçerli yere yazar", () =>
            {
                string dir = Fx.TempDir();
                True(!RunLogWriter.Save(Path.Combine(dir, "Generated_Library.cs"), "x").Ok, "Generated_Library.cs");
                True(!RunLogWriter.Save(Path.Combine(dir, "Security_Audit_Report.md"), "x").Ok, "denetim raporu");
                True(!RunLogWriter.Save(Path.Combine(dir, "a.cs"), "x").Ok, ".cs");
                True(!RunLogWriter.Save(Path.Combine(_root, "ProjectForeman", "x.log"), "x").Ok, "proje klasörü");
                True(!File.Exists(Path.Combine(_root, "ProjectForeman", "x.log")), "dosya oluşmamalı");
                var r = RunLogWriter.Save(Path.Combine(dir, "çalışma ğüş.log"), "günlük");
                True(r.Ok && File.ReadAllText(Path.Combine(dir, "çalışma ğüş.log")) == "günlük", "geçerli kayıt: " + r.Message);
            });
        }

        // ------------------------------------------------------------ RC: RunCoordinator (arayüzün çalıştırma yöneticisi)

        private static void CoordinatorTests()
        {
            T("RC-1: RunCoordinator — çalıştırma tamamlanır, oturum biter, geçmişe 1 kayıt eklenir, ham günlük yeni çalıştırmada sıfırlanır", () =>
            {
                var cap = new ConsoleCapture();
                cap.Write("ÖNCEKİ ÇALIŞTIRMA");
                string hist = Path.Combine(Fx.TempDir(), "run_history.jsonl");
                var rc = new RunCoordinator(cap, new RunHistoryStore(hist), () => Scenario.Pass().Agents);
                int changed = 0;
                rc.Changed += (s, e) => System.Threading.Interlocked.Increment(ref changed);
                TextWriter prev = Console.Out;
                Console.SetOut(cap);
                RunOutcome? o;
                try { o = Run(rc.StartAsync(TaskText, Fx.TempDir())); }
                finally { Console.SetOut(prev); }
                Eq(RunStatus.Completed, o!.Status, "durum");
                True(rc.Current != null && rc.Current.IsFinished && !rc.IsRunning, "oturum bitti");
                True(!cap.GetAllText().Contains("ÖNCEKİ ÇALIŞTIRMA") && cap.GetAllText().Contains("Kullanıcı görevi Foreman'a gönderiliyor"), "günlük sıfırlandı ve yeni çıktı var");
                var h = new RunHistoryStore(hist).Load();
                True(h.Entries.Count == 1 && h.Entries[0].FinalGate == "PASS", "geçmiş");
                True(changed >= 3, "Changed bildirimi: " + changed);
            });
            T("RC-2: RunCoordinator — çalışırken ikinci başlatma null döner, hiçbir ajan çağrılmaz, mevcut oturum değişmez", () =>
            {
                var gate = new TaskCompletionSource<string>();
                Scenario first = Scenario.Pass();
                var blocking = new FakeAgent("Foreman", first.Log).Then(_ => gate.Task);
                var rc = new RunCoordinator(new ConsoleCapture(), new RunHistoryStore(Path.Combine(Fx.TempDir(), "h.jsonl")),
                    () => new ForemanAgents(blocking, first.Planner, first.Developer, first.Security, first.Reviewer));
                Task<RunOutcome?> t1 = rc.StartAsync(TaskText, Fx.TempDir());
                for (int i = 0; i < 200 && blocking.Calls == 0; i++) System.Threading.Thread.Sleep(10);
                True(rc.IsRunning, "çalışıyor");
                RunSession? s1 = rc.Current;
                RunOutcome? second = Run(rc.StartAsync("başka görev", Fx.TempDir()));
                True(second == null, "ikinci başlatma null");
                True(ReferenceEquals(s1, rc.Current), "oturum aynı");
                Eq(1, blocking.Calls, "ajan çağrısı");
                gate.SetResult(Fx.ForemanOut);
                Eq(RunStatus.Completed, Run(t1)!.Status, "ilk tamamlanır");
            });
            T("RC-3: RunCoordinator — pipeline çağıran iş parçacığında değil arka planda çalışır (arayüz kilitlenmez)", () =>
            {
                int caller = System.Threading.Thread.CurrentThread.ManagedThreadId;
                int agentThread = -1;
                Scenario sc = Scenario.Pass();
                var probe = new FakeAgent("Foreman", sc.Log).Then(_ => { agentThread = System.Threading.Thread.CurrentThread.ManagedThreadId; return Task.FromResult(Fx.ForemanOut); });
                var rc = new RunCoordinator(new ConsoleCapture(), new RunHistoryStore(Path.Combine(Fx.TempDir(), "h.jsonl")),
                    () => new ForemanAgents(probe, sc.Planner, sc.Developer, sc.Security, sc.Reviewer));
                Task<RunOutcome?> t = rc.StartAsync(TaskText, Fx.TempDir());
                True(!t.IsCompleted || agentThread != caller, "StartAsync çağıranı bloke etmemeli");
                Run(t);
                True(agentThread > 0 && agentThread != caller, $"ajan iş parçacığı {agentThread}, çağıran {caller}");
            });
            T("RC-4: RunCoordinator — geçmiş yazılamazsa HistoryError bildirilir, çalıştırma sonucu yine döner", () =>
            {
                string dirAsFile = Fx.TempDir();
                var rc = new RunCoordinator(new ConsoleCapture(), new RunHistoryStore(dirAsFile), () => Scenario.Pass().Agents);
                string? err = null;
                rc.HistoryError += (s, m) => err = m;
                RunOutcome? o = Run(rc.StartAsync(TaskText, Fx.TempDir()));
                Eq(RunStatus.Completed, o!.Status, "durum");
                True(err != null && err.StartsWith("Çalıştırma geçmişi kaydedilemedi"), "hata bildirimi: " + err);
            });
        }

        // ------------------------------------------------------------ OP: C#/SQL çıktı ekranları

        private static RunSession Finished(RunOutcome o)
        {
            var s = new RunSession(o.UserTask, o.OutputDirectory);
            s.Complete(o);
            return s;
        }

        private static void OutputTests()
        {
            T("OP-1: PASS — 'Onaylı' sürüm çekirdeğin YAZDIĞI dosyanın içeriğiyle birebir aynı (C# ve SQL); şerit yok; varsayılan seçim onaylı", () =>
            {
                RunOutcome o = RunOrch(Scenario.Pass(), TaskText, Fx.TempDir());
                foreach (CodeKind k in new[] { CodeKind.CSharp, CodeKind.Sql })
                {
                    CodeOutputViewModel vm = OutputPresenter.Build(Finished(o), k);
                    string file = Path.Combine(o.OutputDirectory, k == CodeKind.CSharp ? "Generated_Library.cs" : "Generated_Database.sql");
                    CodeVariantViewModel a = vm.Variants.Single(v => v.Key == "approved");
                    Eq(File.ReadAllText(file), a.Code, k + " içerik = diskteki dosya");
                    Eq(file, a.Source, k + " kaynak yolu");
                    True(a.IsApproved && a.Banner.Length == 0 && a.CopyHeader.Length == 0, k + " onaylı: şerit/başlık yok");
                    Eq("approved", vm.DefaultKey, k + " varsayılan");
                    True(vm.Variants.Single(v => v.Key == "attempt1").IsApproved, k + " PASS denemesi onaylı");
                }
            });
            T("OP-2: FAIL — onaylı sürüm YOK; tüm denemeler 'ONAYLANMAMIŞ' şeritli; kopyalama başlığı C#'ta // ve SQL'de -- ile başlar", () =>
            {
                RunOutcome o = RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.Sqli, Fx.Sqli }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), TaskText, Fx.TempDir());
                Eq(GateStatus.Fail, o.FinalGate, "karar");
                CodeOutputViewModel cs = OutputPresenter.Build(Finished(o), CodeKind.CSharp);
                True(cs.Variants.All(v => v.Key != "approved"), "onaylı yok");
                Eq(2, cs.Variants.Count, "iki deneme");
                True(cs.Variants.All(v => !v.IsApproved && v.Banner.StartsWith("ONAYLANMAMIŞ") && v.CopyHeader.StartsWith("// ONAYLANMAMIŞ KOD")), "şerit ve başlık");
                Eq("attempt2", cs.DefaultKey, "varsayılan son deneme");
                Eq(CodeSections.From(Fx.Sqli).CSharp, cs.Variants[0].Code, "deneme kodu Developer çıktısından");
                CodeOutputViewModel sql = OutputPresenter.Build(Finished(o), CodeKind.Sql);
                True(sql.Variants.All(v => v.CopyHeader.StartsWith("-- ONAYLANMAMIŞ KOD")), "SQL başlığı");
            });
            T("OP-3: [B1]→PASS — 1. deneme onaylanmamış (FAIL), 2. deneme ve 'Onaylı' sürüm onaylı", () =>
            {
                RunOutcome o = RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.BuildBroken, Fx.Good }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), TaskText, Fx.TempDir());
                CodeOutputViewModel vm = OutputPresenter.Build(Finished(o), CodeKind.CSharp);
                True(vm.Variants.Select(v => v.Key).SequenceEqual(new[] { "approved", "attempt1", "attempt2" }), "sürümler");
                True(!vm.Variants[1].IsApproved && vm.Variants[1].Banner.Contains("FAIL"), "deneme 1");
                True(vm.Variants[2].IsApproved && vm.Variants[2].Banner.Length == 0, "deneme 2");
            });
            T("OP-4: PASS ama dosya sonradan silinmiş — onaylı sürüm çekirdeğin onayladığı metinden gösterilir ve bu açıkça belirtilir", () =>
            {
                RunOutcome o = RunOrch(Scenario.Pass(), TaskText, Fx.TempDir());
                File.Delete(Path.Combine(o.OutputDirectory, "Generated_Library.cs"));
                CodeVariantViewModel a = OutputPresenter.Build(Finished(o), CodeKind.CSharp).Variants.Single(v => v.Key == "approved");
                Eq(CodeSections.From(o.Pipeline!.ApprovedCode).CSharp, a.Code, "onaylı metin");
                True(a.Source.Contains("dosya bulunamadı"), "kaynak notu: " + a.Source);
            });
            T("OP-5: kod yoksa açık mesaj — Developer hatası 'Kod üretilmedi' + çekirdeğin hata metni; Foreman hatasında sürüm yok; çalışırken bekleme mesajı", () =>
            {
                RunOutcome d = RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { "Hata: model yok", "Hata: model yok" }, new string[0], new string[0]), TaskText, Fx.TempDir());
                CodeVariantViewModel v = OutputPresenter.Build(Finished(d), CodeKind.CSharp).Variants.Single();
                True(v.Code.Length == 0 && v.StatusText == "Kod üretilmedi" && v.EmptyMessage.Contains("Hata: model yok"), "developer hatası: " + v.EmptyMessage);
                RunOutcome f = RunOrch(new Scenario(new[] { "Hata: a", "Hata: b" }, new string[0], new string[0], new string[0], new string[0]), TaskText, Fx.TempDir());
                CodeOutputViewModel fv = OutputPresenter.Build(Finished(f), CodeKind.Sql);
                True(fv.Variants.Count == 0 && fv.Message.Contains("Developer kod üretmedi"), "foreman: " + fv.Message);
                CodeOutputViewModel running = OutputPresenter.Build(new RunSession("x", "y"), CodeKind.CSharp);
                True(running.IsRunning && running.Variants.Count == 0, "çalışırken");
                Eq("Henüz bir görev çalıştırılmadı.", OutputPresenter.Build(null, CodeKind.CSharp).Message, "boş");
            });
            T("OP-6: kapsam notları — C#: BCL + List<T>, veritabanına bağlanmaz; SQL: yalnızca CREATE TABLE şeması, çalıştırılmaz", () =>
            {
                string c = OutputPresenter.Build(null, CodeKind.CSharp).ScopeNote;
                True(c.Contains("BCL") && c.Contains("List<T>") && c.Contains("veritabanına bağlanmaz") && c.Contains("4 varlık"), c);
                string q = OutputPresenter.Build(null, CodeKind.Sql).ScopeNote;
                True(q.Contains("CREATE TABLE") && q.Contains("çalıştırılmaz") && q.Contains("bağlantısı yoktur"), q);
            });
            T("TK-1: renklendirme belirteçleri metni boşluksuz/örtüşmesiz kapsar ve birleştirince girdinin AYNISI olur (CRLF, Türkçe, kapanmamış metin dahil)", () =>
            {
                string[] samples =
                {
                    Fx.BvCs, Fx.BvSql, CodeSections.From(Fx.Sqli).CSharp,
                    "class Ç { string s = \"kapanmamış\n int x = 0x1F; /* yorum\r\n devam */ // satır\r\n char c = '\\''; }",
                    "CREATE TABLE [Müşteri] ( Id INT -- açıklama\r\n, Ad NVARCHAR(200) DEFAULT 'a''b' );", "", "\n\n", "'", "/*"
                };
                foreach (string text in samples)
                    foreach (CodeKind k in new[] { CodeKind.CSharp, CodeKind.Sql })
                    {
                        var toks = SyntaxTokenizer.Tokenize(text, k);
                        int pos = 0;
                        var sb = new StringBuilder();
                        foreach (SyntaxToken t in toks)
                        {
                            True(t.Start == pos && t.Length > 0, $"boşluk/örtüşme: {t.Start} != {pos}");
                            sb.Append(text, t.Start, t.Length);
                            pos += t.Length;
                        }

                        Eq(text.Length, pos, "kapsam");
                        Eq(text, sb.ToString(), "birleştirme");
                    }

                var ct = SyntaxTokenizer.Tokenize("public class Hesap { // not\n string a = \"x\"; }", CodeKind.CSharp);
                True(ct.Any(t => t.Kind == TokenKind.Keyword) && ct.Any(t => t.Kind == TokenKind.Comment) && ct.Any(t => t.Kind == TokenKind.String) && ct.Any(t => t.Kind == TokenKind.TypeName), "sınıflandırma");
            });
        }

        // ------------------------------------------------------------ AU: Derleme Doğrulama / Güvenlik Denetimi

        private static string Sha(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(path)));
        }

        private static void AuditTests()
        {
            T("AU-1: Derleme Doğrulama [B1]→PASS — 1. deneme 'Başarısız', CS0103 tanısı konumuyla, açıklaması ve [B1] satırı; 2. deneme tutarlı, [B0]", () =>
            {
                RunOutcome o = RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.BuildBroken, Fx.Good }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), TaskText, Fx.TempDir());
                BuildValidationViewModel vm = AuditPresenter.Build(Finished(o));
                BuildAttemptViewModel a1 = vm.Attempts[0], a2 = vm.Attempts[1];
                True(a1.Kind == StatusKind.Danger && a1.StatusText == "Başarısız", "a1 durum");
                DiagnosticRowViewModel cs = a1.Diagnostics.First(d => d.Code == "CS0103");
                True(cs.IsError && cs.Category == "Derleme" && cs.Location.StartsWith("Generated_Library.cs:") && cs.Message.Contains("CombineHashAndPassword"), "CS0103 satırı: " + cs.Location + " " + cs.Message);
                True(a1.Legend.Any(l => l.Code == "CS0103" && l.Text.Contains("derleyici")), "açıklama");
                True(a1.GateLines.Count > 0 && a1.GateLines[0].StartsWith("[B1]"), "B1 satırı");
                Eq(o.Pipeline!.Attempts[0].BuildValidation!.Diagnostics.Count, a1.Diagnostics.Count, "tanı sayısı çekirdekle aynı");
                True(a2.Kind == StatusKind.Success && a2.Diagnostics.Count == 0 && a2.GateLines.Any(g => g.StartsWith("[B0]")), "a2: " + a2.StatusText);
                Eq("attempt2", vm.DefaultKey, "varsayılan son deneme");
                True(vm.ScopeNote.Contains("çalıştırılmaz") && vm.ScopeNote.Contains("zorunludur"), "kapsam notu");
            });
            T("AU-2: Derleme Doğrulama — doğrulama kaydı yoksa 'Çalışmadı' ve nedeni (asla 'geçti' değil); çalışırken/boşken mesaj", () =>
            {
                RunOutcome d = RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { "Hata: model yok", "Hata: model yok" }, new string[0], new string[0]), TaskText, Fx.TempDir());
                BuildAttemptViewModel a = AuditPresenter.Build(Finished(d)).Attempts.Single();
                True(a.Kind == StatusKind.NotRun && a.StatusText == "Çalışmadı" && a.NotRunReason.Contains("Developer çıktı üretmediği"), "neden: " + a.NotRunReason);
                True(AuditPresenter.Build(new RunSession("x", "y")).IsRunning, "çalışıyor");
                Eq("Henüz bir görev çalıştırılmadı.", AuditPresenter.Build(null).Message, "boş");
            });
            T("AU-3: kod ve gerekçe katalogları çekirdekle eşleşir — katalogdaki her kod çekirdekte üretilir; çekirdeğin ürettiği her BV kodu ve [X#] etiketi katalogda açıklanır", () =>
            {
                string src = CoreInfo.ProgramSource;
                foreach (string code in CodeCatalog.BuildCodes.Keys) True(src.Contains("\"" + code + "\""), "çekirdekte yok: " + code);
                foreach (string tag in CodeCatalog.GateTags.Keys) True(src.Contains("[" + tag + "]"), "çekirdekte yok: [" + tag + "]");
                var coreCodes = Regex.Matches(src, "\"(BV\\d{3})\"").Select(m => m.Groups[1].Value).Distinct().ToList();
                True(coreCodes.All(CodeCatalog.BuildCodes.ContainsKey), "katalogda eksik BV: " + string.Join(",", coreCodes.Where(c => !CodeCatalog.BuildCodes.ContainsKey(c))));
                var coreTags = Regex.Matches(src, "\"\\[([A-Z]\\d)\\] ").Select(m => m.Groups[1].Value).Distinct().ToList();
                True(coreTags.Count >= 10 && coreTags.All(CodeCatalog.GateTags.ContainsKey), "katalogda eksik etiket: " + string.Join(",", coreTags.Where(t => !CodeCatalog.GateTags.ContainsKey(t))));
                Eq(("B1", "metin"), CodeCatalog.SplitReason("[B1] metin"), "ayrıştırma");
                Eq(("", "etiketsiz"), CodeCatalog.SplitReason("etiketsiz"), "etiketsiz");
            });
            T("AU-4: Güvenlik Denetimi SAST FAIL — engelleyici CWE-89 bulgusu, kapı gerekçesi [R4] açıklamasıyla; Reviewer PASS olsa da karar FAIL; nihai gerekçeler çekirdekle aynı", () =>
            {
                RunOutcome o = RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.Sqli, Fx.Sqli }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), TaskText, Fx.TempDir());
                SecurityAuditViewModel vm = AuditPresenter.Security(Finished(o));
                SecurityAttemptViewModel a = vm.Attempts[0];
                True(a.Findings.Any(f => f.Cwe.Contains("89") && f.Blocking), "CWE-89: " + string.Join(",", a.Findings.Select(f => f.Cwe)));
                True(a.SastKind == StatusKind.Danger, "SAST rengi");
                ReasonRowViewModel r4 = a.GateReasons.First(r => r.Tag == "R4");
                True(r4.Explanation.Contains("Engelleyici SAST"), "R4 açıklaması");
                Eq("PASS", a.ReviewerVerdict, "reviewer");
                True(a.GateKind == StatusKind.Danger && a.GateText.StartsWith("FAIL"), "kapı");
                True(vm.FinalReasons.Select(r => string.IsNullOrEmpty(r.Tag) ? r.Text : $"[{r.Tag}] {r.Text}").SequenceEqual(o.Pipeline!.FinalDecision.Reasons.Select(x => x.Trim())), "nihai gerekçeler");
                Eq(StatusKind.Danger, vm.FinalKind, "nihai");
            });
            T("AU-5: Güvenlik Denetimi — kod parçaları ve Security/Reviewer metinleri çekirdeğin AuditRedactor'ı ile AYNEN maskelenir (çekirdeğin tanıdığı 'password = \"…\"' değeri gösterilmez)", () =>
            {
                // Not: AuditRedactor kelime sınırıyla başlayan adları tanır (password, pwd, sifre, secret, token…).
                // 'AdminPassword' gibi birleşik adları maskelemez; bu çekirdeğin bilinen sınırıdır ve arayüz onu değiştirmez.
                string leak = Fx.BvOut(Fx.BvCs.Replace("public class HavaleServisi\n{\n", "public class HavaleServisi\n{\n    private string password = \"Sup3rGizli!42\";\n"), Fx.BvSql);
                RunOutcome o = RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { leak, leak }, new[] { "Rapor: password = \"Sup3rGizli!42\" sabit." }, new[] { "KARAR: FAIL secret=\"Sup3rGizli!42\"" }), TaskText, Fx.TempDir());
                SecurityAuditViewModel vm = AuditPresenter.Security(Finished(o));
                var raw = o.Pipeline!.Attempts.SelectMany(x => x.Scan?.Findings ?? new List<SastFinding>()).ToList();
                True(raw.Count > 0 && raw.Any(f => f.Snippet.Contains("Sup3rGizli!42")), "ham bulgu gizli değeri içeriyor (test önkoşulu)");
                var shown = vm.Attempts.SelectMany(x => x.Findings).ToList();
                Eq(raw.Count, shown.Count, "bulgu sayısı");
                for (int i = 0; i < raw.Count; i++) Eq(AuditRedactor.Redact(raw[i].Snippet), shown[i].Snippet, "maskeleme çekirdekle aynı");
                for (int i = 0; i < vm.Attempts.Count; i++)
                {
                    Eq(AuditRedactor.Redact(o.Pipeline.Attempts[i].SecurityReport), vm.Attempts[i].SecurityReport, "Security raporu maskesi çekirdekle aynı");
                    Eq(AuditRedactor.Redact(o.Pipeline.Attempts[i].RawReviewerOutput), vm.Attempts[i].ReviewerRaw, "Reviewer maskesi çekirdekle aynı");
                }

                string all = string.Join("\n", vm.Attempts.SelectMany(x => x.Findings.Select(f => f.Snippet).Concat(new[] { x.SecurityReport, x.ReviewerRaw })));
                True(!all.Contains("Sup3rGizli!42"), "çekirdeğin tanıdığı gizli değer ekranda görünmemeli");
                True(!File.ReadAllText(o.AuditReportPath).Contains("Sup3rGizli!42"), "çekirdeğin denetim raporunda da görünmüyor (tutarlılık)");
            });
            T("AU-6: denetim raporu — ekran dosyayı yalnızca okur (bayt değişmez), görev sayısı doğru; Foreman hatasında 'eklenmedi' notu; büyük dosyada son kısım", () =>
            {
                string dir = Fx.TempDir();
                RunOrch(Scenario.Pass(), TaskText, dir);
                RunOutcome o2 = RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.Sqli, Fx.Sqli }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), TaskText, dir);
                string path = Path.Combine(dir, "Security_Audit_Report.md");
                string before = Sha(path);
                DateTime mtime = File.GetLastWriteTimeUtc(path);
                AuditFileViewModel a = AuditPresenter.Security(Finished(o2)).Audit;
                True(a.Exists && a.Info.StartsWith("2 görev kaydı") && a.Content == File.ReadAllText(path), "içerik: " + a.Info);
                Eq(before, Sha(path), "dosya baytları değişmemeli");
                Eq(mtime, File.GetLastWriteTimeUtc(path), "değiştirilme zamanı aynı");
                RunOutcome f = RunOrch(new Scenario(new[] { "Hata: a", "Hata: b" }, new string[0], new string[0], new string[0], new string[0]), TaskText, dir);
                AuditFileViewModel af = AuditPresenter.Security(Finished(f)).Audit;
                True(af.Exists && af.Note.Contains("eklenmedi") && af.Info.StartsWith("2 görev kaydı"), "foreman hatası: " + af.Note);
                Eq(before, Sha(path), "foreman hatası rapora ekleme yapmamalı");

                string big = Fx.TempDir();
                string bigPath = Path.Combine(big, "Security_Audit_Report.md");
                var sb = new StringBuilder("# Security Audit Report - Project Foreman\n");
                for (int i = 1; i <= 400; i++) sb.Append("\n---\n\n## Görev #").Append(i).Append("\n").Append(new string('x', 900)).Append('\n');
                File.WriteAllText(bigPath, sb.ToString());
                string bigSha = Sha(bigPath);
                var fake = new RunOutcome(TaskText, big) { Status = RunStatus.Completed, AuditReportPath = bigPath };
                AuditFileViewModel ab = AuditPresenter.AuditFile(fake);
                True(ab.Truncated && ab.Content.Length <= AuditPresenter.MaxAuditChars + 2000 && ab.Content.Contains("## Görev #400") && ab.Content.StartsWith("\n---"), "kısaltma");
                Eq(bigSha, Sha(bigPath), "büyük dosya da değişmemeli");
            });
        }

        // ------------------------------------------------------------ CK: çıktı klasörü kuralı ve varsayılan klasör

        private static void OutputFolderTests()
        {
            T("CK-1: klasör kuralı DEĞİŞMEDİ — üst klasörlerden birinde .csproj/.sln/.slnx/.vbproj/.fsproj varsa ret; mesaj engelleyen dosyanın adını ve klasörünü verir", () =>
            {
                foreach (string ext in new[] { "csproj", "sln", "slnx", "vbproj", "fsproj" })
                {
                    string home = Fx.TempDir();
                    File.WriteAllText(Path.Combine(home, "Engel." + ext), "");
                    string deep = Path.Combine(home, "AppData", "Local", "Temp", "x");
                    OutputDirectoryCheck c = OutputDirectoryPolicy.Check(deep);
                    True(!c.Ok, ext + ": reddedilmeli");
                    True(c.Reason.Contains("(" + home + ")") && c.Reason.Contains("Engelleyen dosya: Engel." + ext), ext + " mesajı: " + c.Reason);
                    True(!Directory.Exists(deep), "denetim klasör oluşturmamalı");
                }

                string clean = Fx.TempDir();
                File.WriteAllText(Path.Combine(clean, "notlar.txt"), "");
                Directory.CreateDirectory(Path.Combine(clean, "alt"));
                File.WriteAllText(Path.Combine(clean, "alt", "Proje.csproj"), "");
                True(OutputDirectoryPolicy.Check(Path.Combine(clean, "cikti")).Ok, "kardeş klasördeki proje dosyası engellemez (yalnızca kendisi ve üst klasörler)");
            });
            T("CK-2: varsayılan çıktı klasörü Belgeler\\ProjectForeman\\Çıktılar; kayıtlı klasör geçerliyse değişmez", () =>
            {
                string def = AppSettings.DefaultOutputDirectory();
                True(def.EndsWith(Path.Combine("ProjectForeman", "Çıktılar")), "varsayılan: " + def);
                Eq(def, new AppSettings().OutputDirectory, "yeni ayar varsayılanı");
                Eq(def, AppSettings.OutputDirectoryCandidates()[0], "ilk aday varsayılan");
                string ok = Fx.TempDir();
                OutputDirectoryResolution r = AppSettings.ResolveOutputDirectory(ok, new[] { Fx.TempDir() });
                True(r.Path == ok && !r.Changed && r.Reason.Length == 0, "geçerli kayıtlı klasör korunur");
            });
            T("CK-3: kayıtlı/varsayılan klasör kurala takılırsa kuralı geçen İLK aday seçilir ve nedeni (engelleyen dosya) bildirilir; kural gevşetilmez", () =>
            {
                string home = Fx.TempDir();
                File.WriteAllText(Path.Combine(home, "ConsoleApp1.csproj"), "");
                string saved = Path.Combine(home, "Documents", "ProjectForeman", "Çıktılar");
                string blockedCandidate = Path.Combine(home, "Baska", "Çıktılar");
                string valid = Path.Combine(Fx.TempDir(), "Ortak", "Çıktılar");
                OutputDirectoryResolution r = AppSettings.ResolveOutputDirectory(saved, new[] { blockedCandidate, valid });
                True(r.Changed && r.Path == valid, "seçilen: " + r.Path);
                True(r.Reason.Contains("ConsoleApp1.csproj") && r.Reason.Contains(valid), "neden: " + r.Reason);
                True(OutputDirectoryPolicy.Check(r.Path).Ok, "seçilen klasör kuralı geçer");
                True(!OutputDirectoryPolicy.Check(saved).Ok, "engellenen klasör hâlâ reddedilir (kural aynı)");
            });
            T("CK-4: hiçbir aday kuralı geçmezse klasör değiştirilmez, neden bildirilir ve görev BAŞLATILAMAZ", () =>
            {
                string home = Fx.TempDir();
                File.WriteAllText(Path.Combine(home, "X.sln"), "");
                string saved = Path.Combine(home, "a");
                OutputDirectoryResolution r = AppSettings.ResolveOutputDirectory(saved, new[] { Path.Combine(home, "b") });
                True(!r.Changed && r.Path == saved && r.Reason.Contains("X.sln"), "sonuç: " + r.Reason);
                var (canRun, reason) = TaskPresenter.CanRun("görev", TaskPresenter.OutputFolder(r.Path), false);
                True(!canRun && reason.Contains("X.sln"), "çalıştırma engellenir: " + reason);
            });
        }

        // ------------------------------------------------------------ BR/RV/PB: imza, klasörü açma, EXE betiği (jüri sunumu)

        private static void PresentationExtrasTests()
        {
            T("BR-1: geliştirici imzası tek kaynaktan: pencere başlığı, kenar çubuğu ve Genel Bakış Branding metnini kullanır", () =>
            {
                Eq("Berkay Tunçdemir tarafından geliştirilmiştir • Geliştirme Aşamasında", Branding.Signature, "imza");
                Eq("Project Foreman — Berkay Tunçdemir", Branding.WindowTitle, "pencere başlığı");
                string shell = Code(Path.Combine(_root, "ProjectForeman.WinForms", "Shell", "ShellForm.cs"));
                True(shell.Contains("Text = Branding.WindowTitle;") && !shell.Contains("Text = \"Project Foreman\";"), "ShellForm.Text");
                True(Regex.IsMatch(shell, @"new SignatureBadge\s*\{\s*Compact = true"), "kenar çubuğunda kompakt imza kartı");
                string dash = Code(Path.Combine(_root, "ProjectForeman.WinForms", "Views", "DashboardView.cs"));
                True(dash.Contains("new SignatureBadge"), "Genel Bakış'ta imza şeridi");
                string badge = Code(Path.Combine(_root, "ProjectForeman.WinForms", "Controls", "SignatureBadge.cs"));
                True(badge.Contains("Branding.DevelopedBy") && badge.Contains("Branding.Stage") && badge.Contains("AccessibleName = Branding.Signature"), "imza metni Branding'den");
            });
            T("RV-1: Çıktı Klasörünü Aç — PASS: bu çalıştırmada yazılan Generated_Library.cs seçili; tam yollar panelde; explorer bağımsız değişkeni /select", () =>
            {
                RunOutcome o = RunOrch(Scenario.Pass(), TaskText, Fx.TempDir());
                WorkflowViewModel vm = WorkflowPresenter.Build(Finished(o), DateTime.UtcNow);
                string cs = Path.GetFullPath(Path.Combine(o.OutputDirectory, "Generated_Library.cs"));
                True(vm.Reveal.Enabled && vm.Reveal.SelectPath == cs && vm.Reveal.Folder == Path.GetFullPath(o.OutputDirectory), "hedef: " + vm.Reveal.SelectPath);
                Eq("/select,\"" + cs + "\"", OutputLocation.ExplorerArguments(vm.Reveal), "explorer bağımsız değişkeni");
                string folder = Path.GetDirectoryName(cs) + Path.DirectorySeparatorChar;
                string[] lines = vm.FilesText.Split('\n');
                Eq("Yazılan dosyalar:", lines[0], "başlık");
                Eq(folder, lines[1], "klasörün tam yolu");
                True(lines.Any(l => l.EndsWith("Generated_Library.cs")) && lines.Any(l => l.EndsWith("Generated_Database.sql")) && lines.Last() == "Denetim raporu: Security_Audit_Report.md", vm.FilesText);
                foreach (string f in vm.WrittenFiles) True(File.Exists(Path.Combine(folder, Path.GetFileName(f))), "klasör + ad = gerçek dosya: " + f);
            });
            T("RV-2: FAIL: kod yazılmadı ibaresi, denetim raporu seçili (eski Generated_* gösterilmez); çalışırken ve klasör yokken düğme pasif ve nedeni var", () =>
            {
                string dir = Fx.TempDir();
                File.WriteAllText(Path.Combine(dir, "Generated_Library.cs"), "// önceki onaylı çalıştırma");
                RunOutcome o = RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.BuildBroken, Fx.BuildBroken }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), TaskText, dir);
                Eq(GateStatus.Fail, o.FinalGate, "karar");
                WorkflowViewModel vm = WorkflowPresenter.Build(Finished(o), DateTime.UtcNow);
                True(vm.FilesText.StartsWith("Bu çalıştırmada kod dosyası yazılmadı"), vm.FilesText);
                Eq(Path.GetFullPath(o.AuditReportPath), vm.Reveal.SelectPath, "denetim raporu seçili");
                var running = new RunSession(TaskText, dir);
                WorkflowViewModel r = WorkflowPresenter.Build(running, DateTime.UtcNow);
                True(!r.Reveal.Enabled && r.Reveal.Note.Contains("çalışıyor") && r.FilesText.Length == 0, "çalışırken pasif");
                True(!OutputPresenter.Build(running, CodeKind.CSharp).Reveal.Enabled, "kod ekranı da pasif");
                RevealTargetViewModel missing = OutputLocation.ForWorkflow(Path.Combine(dir, "yok"), new string[0], string.Empty, false);
                True(!missing.Enabled && missing.Note.Contains("henüz yok"), "klasör yok");
                bool threw = false;
                try { OutputLocation.ExplorerArguments(missing); } catch (InvalidOperationException) { threw = true; }
                True(threw, "pasif hedef için explorer çağrısı üretilmez");
            });
            T("RV-3: Klasörde Göster (C#/SQL): yazılan dosya seçili; bu çalıştırmada yazılmadıysa eski dosya NOTLA seçilir; klasör dışındaki yol asla seçilmez", () =>
            {
                RunOutcome pass = RunOrch(Scenario.Pass(), TaskText, Fx.TempDir());
                foreach (CodeKind k in new[] { CodeKind.CSharp, CodeKind.Sql })
                {
                    RevealTargetViewModel t = OutputPresenter.Build(Finished(pass), k).Reveal;
                    string name = k == CodeKind.CSharp ? "Generated_Library.cs" : "Generated_Database.sql";
                    True(t.Enabled && Path.GetFileName(t.SelectPath) == name && t.Note.Length == 0, k + ": " + t.SelectPath);
                }

                string dir = Fx.TempDir();
                File.WriteAllText(Path.Combine(dir, "Generated_Database.sql"), "-- önceki");
                RevealTargetViewModel older = OutputLocation.ForCode(dir, new string[0], CodeKind.Sql, false);
                True(older.SelectPath.EndsWith("Generated_Database.sql") && older.Note == OutputLocation.OlderFileNote, "eski dosya notu");
                RevealTargetViewModel none = OutputLocation.ForCode(dir, new string[0], CodeKind.CSharp, false);
                True(none.Enabled && none.SelectPath.Length == 0 && none.Note.Contains("klasör açılır"), "yalnızca klasör");
                Eq("\"" + Path.GetFullPath(dir) + "\"", OutputLocation.ExplorerArguments(none), "klasör bağımsız değişkeni");
                string outside = Path.Combine(Fx.TempDir(), "Generated_Library.cs");
                File.WriteAllText(outside, "x");
                Eq(string.Empty, OutputLocation.ForCode(dir, new[] { outside }, CodeKind.CSharp, false).SelectPath, "klasör dışı yol seçilmez");
            });
            T("PB-1: Publish_WinForms.bat: WinForms projesini dotnet publish ile Publish klasörüne çıkarır, kısayolu PowerShell'siz oluşturur, kaynak silmez", () =>
            {
                string bat = File.ReadAllText(Path.Combine(_root, "Publish_WinForms.bat"));
                True(bat.Contains("\r\n") && !bat.Replace("\r\n", "").Contains("\n"), "CRLF satır sonu (cmd.exe)");
                True(bat.Contains("dotnet publish \"ProjectForeman.WinForms\\ProjectForeman.WinForms.csproj\" -c Release -o \"%OUT%\"") && bat.Contains("set \"OUT=%~dp0Publish\""), "publish komutu");
                True(bat.Contains("ProjectForeman.WinForms.exe") && bat.Contains("cscript //nologo") && !Regex.IsMatch(bat, @"(?im)^(?!\s*REM\b).*powershell"), "kısayol cscript ile; PowerShell çağrılmaz (yalnızca REM açıklamasında geçer)");
                int sdk = bat.IndexOf("dotnet --list-sdks | findstr /R /B /C:\"8\\.\"", StringComparison.Ordinal);
                True(sdk > 0 && sdk < bat.IndexOf("dotnet publish", StringComparison.Ordinal) && bat.Contains("Arayüz Oluştur ve Çalıştır (.exe)"), ".NET 8 SDK denetimi publish'ten önce (arayüz üretici SDK ister)");
                // cmd.exe: if/else bloklarındaki echo satırlarında kaçışsız ')' bloğu erken kapatır
                bool inBlock = false;
                foreach (string line in bat.Split(new[] { "\r\n" }, StringSplitOptions.None))
                {
                    string l = line.Trim();
                    if (Regex.IsMatch(l, @"\($") ) { inBlock = true; continue; }
                    if (l.StartsWith(")")) { inBlock = l.EndsWith("("); continue; }
                    if (inBlock && l.StartsWith("echo", StringComparison.OrdinalIgnoreCase)) True(!l.Contains(")") && !l.Contains("("), "blok içi echo'da parantez: " + l);
                }

                var deletes = Regex.Matches(bat, @"(?im)^\s*(del|rd|rmdir|erase)\b.*$").Select(m => m.Value.Trim()).ToList();
                True(deletes.All(d => d.Contains("%VBS%")), "yalnızca geçici VBS silinir: " + string.Join(" | ", deletes));
            });
        }

        // ------------------------------------------------------------ AG: Arayüz Oluştur ve Çalıştır (.exe)

        private sealed class FakeRunner : IProcessRunner
        {
            public readonly List<(string File, string[] Args, string Dir)> Calls = new List<(string, string[], string)>();
            public int ExitCode;
            public bool TimedOut;
            public bool NotStarted;
            public TaskCompletionSource<bool>? Gate;

            public async Task<ProcessRunResult> RunAsync(string fileName, IReadOnlyList<string> arguments, string workingDirectory, TimeSpan timeout, IProgress<string>? lines)
            {
                Calls.Add((fileName, arguments.ToArray(), workingDirectory));
                if (Gate != null) await Gate.Task;
                if (NotStarted) return new ProcessRunResult { Started = false, StartError = "dotnet bulunamadı" };
                lines?.Report("  GeneratedApp -> bin\\Release\\net8.0-windows\\GeneratedApp.dll");
                if (ExitCode == 0 && !TimedOut)
                {
                    string exe = Path.Combine(workingDirectory, GeneratedAppBuilder.ExeRelativePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
                    File.WriteAllText(exe, "MZ (sahte)");
                }

                return new ProcessRunResult { Started = true, TimedOut = TimedOut, ExitCode = TimedOut ? -1 : ExitCode, Output = ExitCode == 0 ? "Derleme başarılı.\n" : "Program.cs(1,1): error CS0000: sahte hata\n" };
            }
        }

        private static RunOutcome FailOutcome(string dir)
        {
            return RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.BuildBroken, Fx.BuildBroken }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), TaskText, dir);
        }

        private static Dictionary<string, string> Sources(string library, string title = "Görev")
        {
            return GeneratedAppSources.Create(library, LibraryApiReader.Read(library), title, new DateTime(2026, 11, 23, 12, 0, 0));
        }

        private static string[] AllCs(Dictionary<string, string> files) => files.Keys.Where(k => k.EndsWith(".cs", StringComparison.Ordinal)).OrderBy(k => k, StringComparer.Ordinal).ToArray();

        private static void AppGenTests()
        {
            T("AG-1: yalnızca PASS: FAIL/ERROR/çalışırken uygun değil; BuildAsync klasör oluşturmaz ve dotnet'i hiç çağırmaz", () =>
            {
                string dir = Fx.TempDir();
                RunOutcome fail = FailOutcome(dir);
                Eq(GateStatus.Fail, fail.FinalGate, "karar");
                AppGenEligibility e = GeneratedAppEligibility.Check(Finished(fail));
                True(!e.Ok && e.Reason.Contains("PASS") && e.Reason.Contains("FAIL"), e.Reason);
                var runner = new FakeRunner();
                GeneratedAppResult r = new GeneratedAppBuilder(runner).BuildAsync(Finished(fail)).GetAwaiter().GetResult();
                True(r.NotEligible && !r.Ok && runner.Calls.Count == 0, "FAIL: derleme yok");
                True(!Directory.Exists(Path.Combine(dir, GeneratedAppProjectWriter.PackageFolderName)), "FAIL: Uygulama_Paketi oluşmadı");

                RunOutcome err = RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { "Hata: model yok", "Hata: model yok" }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), TaskText, Fx.TempDir());
                True(err.FinalGate == GateStatus.Error && !GeneratedAppEligibility.Check(Finished(err)).Ok, "ERROR uygun değil");
                RunOutcome foremanFail = RunOrch(new Scenario(new[] { "Hata: a", "Hata: b", "Hata: c" }, new[] { Fx.PlannerOut }, new[] { Fx.Good }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), TaskText, Fx.TempDir());
                True(foremanFail.Status != RunStatus.Completed && !GeneratedAppEligibility.Check(Finished(foremanFail)).Ok, "Foreman hatası uygun değil");
                var running = new RunSession(TaskText, dir);
                True(!GeneratedAppEligibility.Check(running).Ok && GeneratedAppEligibility.Check(running).Reason.Contains("çalışıyor"), "çalışırken uygun değil");
                True(new GeneratedAppBuilder(runner).BuildAsync(running).GetAwaiter().GetResult().NotEligible && runner.Calls.Count == 0, "çalışırken derleme yok");
                True(!GeneratedAppEligibility.Check((RunSession?)null).Ok, "oturum yok");
            });
            T("AG-2: PASS uygun; diskteki Generated_Library.cs sonradan değiştirilirse veya silinirse uygun DEĞİL (onaylı kod dışında hiçbir şey paketlenmez)", () =>
            {
                RunOutcome o = RunOrch(Scenario.Pass(), TaskText, Fx.TempDir());
                AppGenEligibility e = GeneratedAppEligibility.Check(Finished(o));
                string path = Path.Combine(o.OutputDirectory, "Generated_Library.cs");
                True(e.Ok, e.Reason);
                Eq(File.ReadAllText(path).Replace("\r\n", "\n").TrimEnd(), e.LibraryCode.TrimEnd(), "onaylı kod = diskteki dosya");
                Eq(CodeFenceParser.Parse(o.Pipeline!.ApprovedCode).JoinKind("csharp"), e.LibraryCode, "onaylı C# bloğu");
                File.AppendAllText(path, "\npublic class Sizinti { public void Calistir() { } }\n");
                AppGenEligibility tampered = GeneratedAppEligibility.Check(Finished(o));
                True(!tampered.Ok && tampered.Reason.Contains("farklı"), tampered.Reason);
                var runner = new FakeRunner();
                True(new GeneratedAppBuilder(runner).BuildAsync(Finished(o)).GetAwaiter().GetResult().NotEligible && runner.Calls.Count == 0, "değiştirilmiş dosya derlenmez");
                File.Delete(path);
                True(!GeneratedAppEligibility.Check(Finished(o)).Ok, "silinmiş dosya");
            });
            T("AG-3: Roslyn API okuyucu: sınıflar/metotlar/kurucular/veri sınıfları ve Türkçe etiketler (Fx kütüphanesi)", () =>
            {
                LibraryApi api = LibraryApiReader.Read(Fx.BvCs);
                Eq("KdfServisi,HavaleServisi,Kullanici,Hesap", string.Join(",", api.Types.Select(t => t.Name)), "sıra: önce hizmet, sonra veri sınıfları");
                ApiType kdf = api.Types[0], havale = api.Types[1], kullanici = api.Types[2];
                True(kdf.Kind == ApiTypeKind.Service && !kdf.HasParameterlessConstructor && kdf.Constructors.Single().Parameters.Single().Label == "İterasyon", "kurucu");
                ApiParameter sifre = kdf.Methods.Single(m => m.Name == "Hash").Parameters.Single();
                True(sifre.Label == "Şifre" && sifre.Secret && sifre.TypeText == "string", "maskeli şifre");
                ApiMember h = havale.Methods.Single();
                Eq("Gönderen|Alıcı|Tutar", string.Join("|", h.Parameters.Select(p => p.Label)), "Havale etiketleri");
                Eq("bool Havale(Hesap gonderen, Hesap alici, decimal tutar)", h.Signature, "imza");
                True(havale.HasParameterlessConstructor && kullanici.Kind == ApiTypeKind.Entity && kullanici.Properties.Any(p => p.Label == "Kullanıcı adı"), "veri sınıfı");
                Eq("Kayıt ol", TurkishLabels.ForMethod("Register"), "Register");
                Eq("Giriş yap", TurkishLabels.ForMethod("Login"), "Login");
                Eq("Para transferi", TurkishLabels.ForMethod("ParaTransferi"), "ParaTransferi");
                Eq("Müşteri no", TurkishLabels.ForParameter("musteriNo"), "musteriNo");
                Eq("Üyelik servisi", TurkishLabels.ForType("UyelikServisi"), "UyelikServisi");
                Eq("Hesap aç", TurkishLabels.ForMethod("HesapAc"), "HesapAc");
                True(TurkishLabels.IsSecret("yeniParola") && TurkishLabels.IsSecret("pin") && TurkishLabels.IsSecret("PASSWORD") && !TurkishLabels.IsSecret("shipping") && !TurkishLabels.IsSecret("pinar"), "maske kuralı");
                LibraryApi edge = LibraryApiReader.Read(AppGenFixtures.Edge);
                True(edge.Types.Any(t => t.MetadataName == "Demo.Katman.Servis+Ic") && edge.Types.Any(t => t.MetadataName == "Demo.Katman.Servis") && edge.Types.Any(t => t.MetadataName == "Kok"), "ad alanı / iç içe / global");
                True(edge.Skipped.Any(x => x.Contains("Genel") && x.Contains("generic")) && edge.Skipped.Any(x => x.Contains("Kopya")), "generic atlanır");
                True(!edge.Types.SelectMany(t => t.Methods).Any(m => m.Name == "Main" || m.Name == "ToString"), "Main ve ToString kart olmaz");
                True(edge.Types.Single(t => t.Name == "Urun").Constructors.Single().Parameters.Count == 3, "record birincil kurucu");
            });
            T("AG-4: üretilen proje: GeneratedApp.csproj (WinExe, net8.0-windows, WinForms, StartupObject, PackageReference yok), GlobalUsings = BuildValidator'ın örtük using kümesi, kütüphane DEĞİŞMEDEN kopyalanır", () =>
            {
                Dictionary<string, string> files = Sources(Fx.BvCs, AppGenFixtures.TrickyTitle);
                Eq("BENIOKU.txt,Directory.Build.props,Directory.Build.targets,ForemanRuntime.cs,GeneratedApp.csproj,Generated_Library.cs,GlobalUsings.cs,MainForm.cs,Program.cs,UiManifest.cs",
                   string.Join(",", files.Keys.OrderBy(k => k, StringComparer.Ordinal)), "dosya kümesi");
                Eq(Fx.BvCs, files["Generated_Library.cs"], "kütüphane birebir");
                var x = System.Xml.Linq.XDocument.Parse(files["GeneratedApp.csproj"]);
                Func<string, string?> prop = n => x.Descendants(n).Select(e => e.Value).FirstOrDefault();
                True(x.Root!.Attribute("Sdk")!.Value == "Microsoft.NET.Sdk" && prop("OutputType") == "WinExe" && prop("TargetFramework") == "net8.0-windows" &&
                     prop("UseWindowsForms") == "true" && prop("AssemblyName") == "GeneratedApp" && prop("StartupObject") == "ProjectForemanGeneratedUi.Program" &&
                     prop("ImplicitUsings") == "disable", files["GeneratedApp.csproj"]);
                True(!x.Descendants("PackageReference").Any() && !x.Descendants("Reference").Any() && !x.Descendants("Exec").Any() && !x.Descendants("Target").Any(), "paket/başvuru/özel hedef yok");
                var core = (string[])typeof(BuildValidator).GetField("ImplicitUsings", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
                True(core.SequenceEqual(GeneratedAppSources.LibraryGlobalUsings), "BuildValidator ile aynı using kümesi: " + string.Join(",", core));
                foreach (string u in core) True(files["GlobalUsings.cs"].Contains("global using global::" + u + ";"), u);
                True(files["UiManifest.cs"].Contains("Project Foreman • Otomatik Üretilen Arayüz") && files["UiManifest.cs"].Contains(GeneratedAppSources.Sha256(Fx.BvCs)), "başlık ve kaynak özeti");
            });
            T("AG-5: derlenebilirlik (gerçek WinForms başvurularıyla Roslyn): Fx, üyelik ve 'zor' kütüphane (Form/Label/Main/ref/out/generic/record/struct/iç içe/Türkçe ad) + özel karakterli görev başlığı → 0 hata", () =>
            {
                AppGenFixtures.WinFormsRefs refs = AppGenFixtures.WinForms();
                True(refs.Error.Length == 0, refs.Error);
                _realOut.WriteLine("      WinForms başvurusu: " + refs.Platform);
                foreach (var lib in new[] { ("Fx", Fx.BvCs), ("Üyelik", AppGenFixtures.Membership), ("Zor", AppGenFixtures.Edge) })
                {
                    Dictionary<string, string> files = Sources(lib.Item2, AppGenFixtures.TrickyTitle);
                    var r = AppGenFixtures.Compile(files, AllCs(files), refs.References, refs.Defines, exe: true);
                    True(r.Ok, lib.Item1 + ": " + string.Join("\n      ", r.Errors.Take(8)));
                }

                LibraryApi none = LibraryApiReader.Read("public class Bos { }");
                Dictionary<string, string> empty = GeneratedAppSources.Create("public class Bos { }", none, "", DateTime.Now);
                True(AppGenFixtures.Compile(empty, AllCs(empty), refs.References, refs.Defines, true).Ok && none.Types.Count == 0, "boş API de derlenir");
            });
            T("AG-6: çalışma zamanı (üretilen ForemanRuntime + UiManifest + kütüphane belleğe yüklenip GERÇEKTEN çalıştırılır): kayıt oluşturma, Havale, kurucu, Register/Login, async, istisna, maske", () =>
            {
                foreach (var lib in new[] { Fx.BvCs, AppGenFixtures.Membership })
                {
                    Dictionary<string, string> files = Sources(lib);
                    var r = AppGenFixtures.Compile(files, new[] { "ForemanRuntime.cs", "UiManifest.cs", "GlobalUsings.cs", "Generated_Library.cs" }, AppGenFixtures.CoreOnly(), new string[0], exe: false);
                    True(r.Ok, string.Join("\n      ", r.Errors.Take(8)));
                }

                Assembly asm = AppGenFixtures.Load(AppGenFixtures.Compile(Sources(Fx.BvCs), new[] { "ForemanRuntime.cs", "UiManifest.cs", "GlobalUsings.cs", "Generated_Library.cs" }, AppGenFixtures.CoreOnly(), new string[0], false).Image!);
                Type rt = asm.GetType("ProjectForemanGeneratedUi.ForemanRuntime")!;
                var types = (Array)asm.GetType("ProjectForemanGeneratedUi.UiManifest")!.GetField("Types")!.GetValue(null)!;
                Func<string, object> ui = n => types.Cast<object>().Single(t => (string)AppGenFixtures.Prop(t, "Name")! == n);
                AppGenFixtures.Call(rt, "RegisterEntityTypes", types);
                foreach (object t in types) True(AppGenFixtures.Call(rt, "ResolveType", t) != null, "tip çözülür: " + AppGenFixtures.Prop(t, "MetadataName"));
                Type hesap = asm.GetType("Hesap")!;
                Func<int, decimal, object> newHesap = (id, bakiye) =>
                {
                    var pairs = new List<KeyValuePair<string, object?>> { new KeyValuePair<string, object?>("Id", id), new KeyValuePair<string, object?>("Iban", "TR" + id), new KeyValuePair<string, object?>("Bakiye", bakiye) };
                    object view = AppGenFixtures.Call(rt, "CreateRecord", hesap, pairs)!;
                    True(!(bool)AppGenFixtures.Prop(view, "IsError")!, (string)AppGenFixtures.Prop(view, "Message")!);
                    return ((System.Collections.IEnumerable)AppGenFixtures.Call(rt, "CandidatesFor", hesap)!).Cast<object>().Select(c => AppGenFixtures.Prop(c, "Value")).Last(v => v != null)!;
                };
                object h1 = newHesap(1, 100m), h2 = newHesap(2, 10m);
                Eq(3, ((System.Collections.IEnumerable)AppGenFixtures.Call(rt, "CandidatesFor", hesap)!).Cast<object>().Count(), "seçenekler: yeni boş + 2 kayıt");
                Type havaleT = asm.GetType("HavaleServisi")!;
                object havaleUi = ui("HavaleServisi");
                object havaleM = ((Array)AppGenFixtures.Prop(havaleUi, "Methods")!).GetValue(0)!;
                var mb = (MethodBase)AppGenFixtures.Call(rt, "Resolve", havaleT, havaleM)!;
                object ok = AppGenFixtures.Call(rt, "Invoke", havaleT, mb, new object?[] { h1, h2, 30m })!;
                True(((string)AppGenFixtures.Prop(ok, "Message")!).Contains("Evet"), (string)AppGenFixtures.Prop(ok, "Message")!);
                Eq(70m, (decimal)hesap.GetProperty("Bakiye")!.GetValue(h1)!, "gönderen bakiye");
                Eq(40m, (decimal)hesap.GetProperty("Bakiye")!.GetValue(h2)!, "alıcı bakiye");
                object no = AppGenFixtures.Call(rt, "Invoke", havaleT, mb, new object?[] { h1, h2, 1000m })!;
                True(((string)AppGenFixtures.Prop(no, "Message")!).Contains("Hayır"), "yetersiz bakiye");

                Type kdfT = asm.GetType("KdfServisi")!;
                object kdfUi = ui("KdfServisi");
                var hashMb = (MethodBase)AppGenFixtures.Call(rt, "Resolve", kdfT, ((Array)AppGenFixtures.Prop(kdfUi, "Methods")!).GetValue(0)!)!;
                object before = AppGenFixtures.Call(rt, "Invoke", kdfT, hashMb, new object?[] { "x" })!;
                True((bool)AppGenFixtures.Prop(before, "IsError")! && ((string)AppGenFixtures.Prop(before, "Message")!).Contains("Nesneyi oluştur"), "kurucu önce");
                var ctorMb = (MethodBase)AppGenFixtures.Call(rt, "Resolve", kdfT, ((Array)AppGenFixtures.Prop(kdfUi, "Constructors")!).GetValue(0)!)!;
                True(!(bool)AppGenFixtures.Prop(AppGenFixtures.Call(rt, "Invoke", kdfT, ctorMb, new object?[] { 1000 })!, "IsError")!, "kurucu çalışır");
                string hashed = (string)AppGenFixtures.Prop(AppGenFixtures.Call(rt, "Invoke", kdfT, hashMb, new object?[] { "x" })!, "Message")!;
                True(hashed.StartsWith("Sonuç: ") && hashed.Contains(":"), hashed);

                object?[] convArgs = { 1000000000000m, typeof(int), "sayi", null, null };
                True(!(bool)rt.GetMethod("TryConvert", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, convArgs)! && ((string)convArgs[4]!).Contains("aralık"), "taşma yakalanır");
                object?[] guidArgs = { "guid değil", typeof(Guid), "g", null, null };
                True(!(bool)rt.GetMethod("TryConvert", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, guidArgs)!, "geçersiz GUID");

                // Üyelik: Register/Login, istisna, async, koleksiyon ve maske
                Assembly m = AppGenFixtures.Load(AppGenFixtures.Compile(Sources(AppGenFixtures.Membership), new[] { "ForemanRuntime.cs", "UiManifest.cs", "GlobalUsings.cs", "Generated_Library.cs" }, AppGenFixtures.CoreOnly(), new string[0], false).Image!);
                Type mrt = m.GetType("ProjectForemanGeneratedUi.ForemanRuntime")!;
                Type svc = m.GetType("UyelikServisi")!;
                Func<string, object?[], object> run = (name, args) =>
                    AppGenFixtures.Call(mrt, "Invoke", svc, svc.GetMethods().First(x => x.Name == name && x.GetParameters().Length == args.Length), args)!;
                Func<object, string> msg = v => (string)AppGenFixtures.Prop(v, "Message")!;
                True(msg(run("Register", new object?[] { "berkay", "gizli123" })).Contains("Evet"), "Register");
                True(msg(run("Login", new object?[] { "berkay", "gizli123" })).Contains("Evet"), "Login doğru");
                True(msg(run("Login", new object?[] { "berkay", "yanlis" })).Contains("Hayır"), "Login yanlış");
                object ex = run("Register", new object?[] { "", "1" });
                True((bool)AppGenFixtures.Prop(ex, "IsError")! && msg(ex).StartsWith("ArgumentException: Kullanıcı adı boş"), "istisna gösterilir, çökme yok: " + msg(ex));
                Eq("Sonuç: 1", msg(run("SayAsync", new object?[0])), "async Task<int>");
                var cols = ((System.Collections.IEnumerable)AppGenFixtures.Call(mrt, "Collections")!).Cast<object>().ToList();
                object list = cols.Single(c => (string)AppGenFixtures.Prop(c, "Title")! == "UyelikServisi · kullanicilar");
                Eq(1, (int)AppGenFixtures.Prop(list, "Count")!, "bellek içi List<T>");
                object table = AppGenFixtures.Call(mrt, "Table", AppGenFixtures.Prop(list, "Items"))!;
                var columns = (List<string>)AppGenFixtures.Prop(table, "Columns")!;
                var rows = (List<string[]>)AppGenFixtures.Prop(table, "Rows")!;
                Eq("••••••", rows[0][columns.IndexOf("Parola")], "parola maskeli");
                True(rows[0][columns.IndexOf("SifreHash")].StartsWith("byte[32] "), "hash kısaltılmış: " + rows[0][columns.IndexOf("SifreHash")]);
                Eq("berkay", rows[0][columns.IndexOf("KullaniciAdi")], "ad görünür");
            });
            T("AG-7: derleyici servis (sahte dotnet): PASS → Uygulama_Paketi altında YENİ klasör, 'dotnet build <csproj> -c Release', exe yolu; çıktı köküne ve Generated_* dosyalarına dokunulmaz; klasör kuralı bozulmaz", () =>
            {
                RunOutcome o = RunOrch(Scenario.Pass(), TaskText, Fx.TempDir());
                string[] rootFiles = Directory.GetFiles(o.OutputDirectory);
                Dictionary<string, string> before = rootFiles.ToDictionary(f => f, f => GeneratedAppSources.Sha256(File.ReadAllText(f)));
                var runner = new FakeRunner();
                var builder = new GeneratedAppBuilder(runner, () => new DateTime(2026, 11, 23, 12, 30, 0));
                GeneratedAppResult r = builder.BuildAsync(Finished(o)).GetAwaiter().GetResult();
                True(r.Ok, r.Message);
                string pkg = Path.Combine(Path.GetFullPath(o.OutputDirectory), GeneratedAppProjectWriter.PackageFolderName);
                True(r.ProjectFolder.StartsWith(pkg + Path.DirectorySeparatorChar) && Path.GetFileName(r.ProjectFolder).StartsWith("GeneratedApp_20261123_123000_"), r.ProjectFolder);
                Eq(1, runner.Calls.Count, "tek derleme");
                Eq("dotnet", runner.Calls[0].File, "komut");
                Eq("build|" + r.ProjectPath + "|-c|Release", string.Join("|", runner.Calls[0].Args.Take(4)), "bağımsız değişkenler");
                Eq(r.ProjectFolder, runner.Calls[0].Dir, "çalışma klasörü");
                Eq(Path.Combine(r.ProjectFolder, "bin", "Release", "net8.0-windows", "GeneratedApp.exe"), r.ExePath, "exe yolu");
                Eq(CodeFenceParser.Parse(o.Pipeline!.ApprovedCode).JoinKind("csharp"), File.ReadAllText(Path.Combine(r.ProjectFolder, "Generated_Library.cs")), "pakette onaylı kod birebir");
                True(File.Exists(r.BuildLogPath) && File.ReadAllText(r.BuildLogPath).Contains("Çıkış kodu: 0"), "derleme günlüğü");
                True(rootFiles.OrderBy(f => f).SequenceEqual(Directory.GetFiles(o.OutputDirectory).OrderBy(f => f)), "çıktı kökünde yeni dosya yok");
                foreach (var kv in before) Eq(kv.Value, GeneratedAppSources.Sha256(File.ReadAllText(kv.Key)), "değişmedi: " + Path.GetFileName(kv.Key));
                True(OutputDirectoryPolicy.Check(o.OutputDirectory).Ok, "alt klasördeki csproj çıktı klasörü kuralını bozmaz");
                GeneratedAppResult again = builder.BuildAsync(Finished(o)).GetAwaiter().GetResult();
                True(again.Ok && again.ProjectFolder != r.ProjectFolder && File.Exists(r.ExePath), "ikinci derleme yeni klasöre; ilki korunur");
                bool threw = false;
                try { GeneratedAppProjectWriter.Write(o.OutputDirectory, r.ProjectFolder, new Dictionary<string, string> { ["x.txt"] = "x" }); } catch (IOException) { threw = true; }
                True(threw, "var olan klasörün üzerine yazılmaz");
                threw = false;
                try { GeneratedAppProjectWriter.Write(o.OutputDirectory, Path.Combine(o.OutputDirectory, "baska"), new Dictionary<string, string> { ["x.txt"] = "x" }); } catch (InvalidOperationException) { threw = true; }
                True(threw && !Directory.Exists(Path.Combine(o.OutputDirectory, "baska")), "Uygulama_Paketi dışına yazılmaz");
            });
            T("AG-8: derleme hataları dürüstçe raporlanır: çıkış kodu≠0, zaman aşımı, dotnet yok → Ok=false, exe yok, günlük var; aynı anda ikinci derleme reddedilir", () =>
            {
                RunOutcome o = RunOrch(Scenario.Pass(), TaskText, Fx.TempDir());
                GeneratedAppResult bad = new GeneratedAppBuilder(new FakeRunner { ExitCode = 1 }).BuildAsync(Finished(o)).GetAwaiter().GetResult();
                True(!bad.Ok && !bad.NotEligible && bad.Message.Contains("başarısız") && bad.BuildTail.Any(l => l.Contains("CS0000")) && !File.Exists(bad.ExePath) && File.Exists(bad.BuildLogPath), bad.Message);
                GeneratedAppResult slow = new GeneratedAppBuilder(new FakeRunner { TimedOut = true }).BuildAsync(Finished(o)).GetAwaiter().GetResult();
                True(!slow.Ok && slow.Message.Contains("dakikada bitmedi"), slow.Message);
                GeneratedAppResult noSdk = new GeneratedAppBuilder(new FakeRunner { NotStarted = true }).BuildAsync(Finished(o)).GetAwaiter().GetResult();
                True(!noSdk.Ok && noSdk.Message.Contains(".NET 8 SDK"), noSdk.Message);
                var gate = new TaskCompletionSource<bool>();
                var builder = new GeneratedAppBuilder(new FakeRunner { Gate = gate });
                Task<GeneratedAppResult> first = builder.BuildAsync(Finished(o));
                for (int i = 0; i < 100 && !builder.IsBusy; i++) System.Threading.Thread.Sleep(10);
                True(builder.IsBusy, "ilk derleme sürüyor");
                GeneratedAppResult second = builder.BuildAsync(Finished(o)).GetAwaiter().GetResult();
                True(second.NotEligible && second.Message.Contains("zaten sürüyor"), second.Message);
                gate.SetResult(true);
                True(first.GetAwaiter().GetResult().Ok && !builder.IsBusy, "ilk derleme tamamlanır");
            });
            T("AG-9: gerçek süreç çalıştırıcı: 'dotnet --version' çıktısı ve çıkış kodu; olmayan program → başlatılamadı; zaman aşımında süreç durdurulur", () =>
            {
                var runner = new SystemProcessRunner();
                ProcessRunResult v = runner.RunAsync("dotnet", new[] { "--version" }, Fx.TempDir(), TimeSpan.FromSeconds(60), null).GetAwaiter().GetResult();
                True(v.Started && !v.TimedOut && v.ExitCode == 0 && Regex.IsMatch(v.Output, @"^\d+\.\d+", RegexOptions.Multiline), v.Output + v.StartError);
                ProcessRunResult missing = runner.RunAsync("foreman-olmayan-program-xyz", new string[0], Fx.TempDir(), TimeSpan.FromSeconds(5), null).GetAwaiter().GetResult();
                True(!missing.Started && missing.StartError.Length > 0, "başlatılamadı");
                ProcessRunResult timeout = runner.RunAsync("dotnet", new[] { "--info" }, Fx.TempDir(), TimeSpan.FromMilliseconds(1), null).GetAwaiter().GetResult();
                True(timeout.Started && timeout.TimedOut, "zaman aşımı");
            });
            T("AG-10: şablonlar çekirdeğe/kapıya/ağa/dosya sistemine dokunmaz; başlık 'Project Foreman • Otomatik Üretilen Arayüz' ve görev adı", () =>
            {
                string[] forbidden = { "GateDecision", "SecurityGate", "FileGenerator", "PublishApprovedCode", "using ProjectForeman;", "ProjectForeman.App", "Process.Start", "System.Diagnostics.Process",
                                       "HttpClient", "WebClient", "WebRequest", "Socket", "Registry", "File.Write", "File.Delete", "File.Create", "File.Append", "Directory.Delete", "FileStream", "StreamWriter", "Environment.Exit" };
                foreach (string name in GeneratedAppSources.TemplateNames)
                {
                    string text = GeneratedAppSources.Template(name);
                    foreach (string f in forbidden) True(!text.Contains(f), name + ": " + f);
                    True(text.Contains("Project Foreman • Otomatik Üretilen Arayüz"), name + ": başlık");
                }

                string main = GeneratedAppSources.Template("MainForm.cs");
                True(main.Contains("Text = UiManifest.TaskTitle + \" — \" + UiManifest.Banner;") && main.Contains("UiManifest.Banner.ToUpperInvariant()"), "form başlığı");
                True(main.Contains("UseSystemPasswordChar = true") && main.Contains("new NumericUpDown") && main.Contains("new CheckBox") && main.Contains("new DataGridView()") && main.Contains("Çalıştır"), "kontroller");
                True(main.Contains("await Task.Run(work)"), "kullanıcı kodu arayüz iş parçacığında çalışmaz");
            });
            T("AG-11: arayüz: düğme metni, yalnızca PASS'ta etkin (Ajan Akışı ve C# Çıktısı), SQL ekranında yok; AppHost onay ister ve exe'yi yalnızca başarılı sonuçtan başlatır", () =>
            {
                RunOutcome pass = RunOrch(Scenario.Pass(), TaskText, Fx.TempDir());
                True(WorkflowPresenter.Build(Finished(pass), DateTime.UtcNow).AppGen.Enabled, "Ajan Akışı PASS");
                True(OutputPresenter.Build(Finished(pass), CodeKind.CSharp).AppGen.Enabled && OutputPresenter.Build(Finished(pass), CodeKind.CSharp).AppGen.Visible, "C# PASS");
                True(!OutputPresenter.Build(Finished(pass), CodeKind.Sql).AppGen.Visible, "SQL ekranında yok");
                RunOutcome fail = FailOutcome(Fx.TempDir());
                AppGenViewModel f = WorkflowPresenter.Build(Finished(fail), DateTime.UtcNow).AppGen;
                True(!f.Enabled && f.Note.Contains("PASS"), "FAIL pasif: " + f.Note);
                True(!OutputPresenter.Build(Finished(fail), CodeKind.CSharp).AppGen.Enabled, "C# FAIL pasif");
                True(!WorkflowPresenter.Build(new RunSession(TaskText, Fx.TempDir()), DateTime.UtcNow).AppGen.Enabled, "çalışırken pasif");
                Eq("Arayüz Oluştur ve Çalıştır (.exe)", AppGenPresenter.ButtonText, "düğme metni");
                foreach (string v in new[] { "WorkflowView.cs", "CodeOutputView.cs" })
                {
                    string src = Code(Path.Combine(_root, "ProjectForeman.WinForms", "Views", v));
                    True(src.Contains("AppGenViewModel.ButtonText") && src.Contains("AppGenRequested") && Regex.IsMatch(src, @"\.Enabled\s*=\s*\w+\.Enabled\s*&&\s*!_appGenState\.Busy"), v);
                }

                string host = Code(Path.Combine(_root, "ProjectForeman.WinForms", "Services", "AppHost.cs"));
                int confirm = host.IndexOf("MessageBoxButtons.YesNo, MessageBoxIcon.Question", StringComparison.Ordinal);
                int build = host.IndexOf("_appBuilder.BuildAsync(", StringComparison.Ordinal);
                int start = host.IndexOf("FileName = result.ExePath", StringComparison.Ordinal);
                True(confirm > 0 && build > confirm && start > build, "onay → derleme → başlatma sırası");
                int okIf = host.IndexOf("if (result.Ok && File.Exists(result.ExePath))", StringComparison.Ordinal);
                int okElse = okIf < 0 ? -1 : host.IndexOf("else", host.IndexOf("_shell.ShowToast(started", okIf, StringComparison.Ordinal), StringComparison.Ordinal);
                True(okIf > 0 && Regex.Matches(host, @"FileName = result\.ExePath").Count == 1 && start > okIf && start < okElse, "exe yalnızca başarılı sonuç dalında başlatılır");
                True(host.IndexOf("GeneratedAppEligibility.Check(session)", StringComparison.Ordinal) is int c && c > 0 && c < confirm, "eylem anında yeniden uygunluk denetimi");
            });
        }

        // ------------------------------------------------------------ DB: Genel Bakış / Ayarlar

        private static void DashboardTests()
        {
            T("DB-1: Genel Bakış — geçmiş yoksa HİÇBİR sayı uydurulmaz: tüm değerler '—', son çalıştırma yok, kaynak dosya belirtilir", () =>
            {
                string path = Path.Combine(Fx.TempDir(), "run_history.jsonl");
                DashboardViewModel vm = DashboardPresenter.Build(new RunHistoryStore(path).Load(), path, TimeZoneInfo.Utc);
                True(!vm.HasData && vm.Recent.Count == 0, "boş");
                Eq(7, vm.Metrics.Count, "kart sayısı");
                True(vm.Metrics.All(m => m.Value == "—"), "değerler: " + string.Join(",", vm.Metrics.Select(m => m.Value)));
                True(vm.SourceNote.Contains(path) && vm.SourceNote.Contains("yalnızca bu arayüzden"), "kaynak notu");
            });
            T("DB-2: Genel Bakış — metrikler gerçek kayıtlardan: 3 çalıştırma (PASS, FAIL[B1]×2, Foreman hatası), son çalıştırmalar en yeni üstte", () =>
            {
                string path = Path.Combine(Fx.TempDir(), "run_history.jsonl");
                var store = new RunHistoryStore(path);
                RunOutcome pass = RunOrch(Scenario.Pass(), TaskText, Fx.TempDir());
                System.Threading.Thread.Sleep(20);
                RunOutcome fail = RunOrch(new Scenario(new[] { Fx.ForemanOut }, new[] { Fx.PlannerOut }, new[] { Fx.BuildBroken, Fx.BuildBroken }, new[] { Fx.SecurityOut }, new[] { Fx.ReviewerPass }), "FAIL görevi", Fx.TempDir());
                System.Threading.Thread.Sleep(20);
                RunOutcome fore = RunOrch(new Scenario(new[] { "Hata: a", "Hata: b" }, new string[0], new string[0], new string[0], new string[0]), "Foreman görevi", Fx.TempDir());
                foreach (RunOutcome o in new[] { pass, fail, fore }) store.Append(RunHistoryEntry.From(o, CoreInfo.ProgramSha256));
                DashboardViewModel vm = DashboardPresenter.Build(store.Load(), path, TimeZoneInfo.Utc);
                string V(string label) => vm.Metrics.Single(m => m.Label == label).Value;
                Eq("3", V("Çalıştırma"), "toplam");
                Eq("1", V("PASS"), "pass");
                Eq("1", V("FAIL"), "fail");
                Eq("1", V("ERROR / erken"), "error+erken");
                Eq("2", V("Derleme hatası"), "derleme hatası (2 deneme)");
                Eq("0", V("Engelleyici SAST"), "engelleyici");
                True(V("Ortalama süre") != "—", "ortalama süre");
                True(vm.Recent.Select(r => r.Task).SequenceEqual(new[] { "Foreman görevi", "FAIL görevi", TaskTrim }), "sıra: " + string.Join(" | ", vm.Recent.Select(r => r.Task)));
                True(vm.Recent[0].Result == "Foreman hatası" && vm.Recent[0].Kind == StatusKind.Warning && vm.Recent[0].Attempts == "—", "foreman satırı");
                True(vm.Recent[1].Result == "FAIL" && vm.Recent[1].Kind == StatusKind.Danger && vm.Recent[1].Files == "Yok", "fail satırı");
                True(vm.Recent[2].Result == "PASS" && vm.Recent[2].Files == "Yazıldı", "pass satırı");
                Eq(pass.StartedUtc.ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture), vm.Recent[2].When, "zaman (UTC dilimiyle)");
            });
            T("DB-3: Genel Bakış — farklı çekirdekle yapılmış kayıt işaretlenir; bozuk satır uyarısı gösterilir", () =>
            {
                string path = Path.Combine(Fx.TempDir(), "run_history.jsonl");
                var store = new RunHistoryStore(path);
                store.Append(RunHistoryEntry.From(RunOrch(Scenario.Pass(), TaskText, Fx.TempDir()), "b8faab72deadbeef"));
                File.AppendAllText(path, "bozuk\n");
                DashboardViewModel vm = DashboardPresenter.Build(store.Load(), path, TimeZoneInfo.Utc);
                True(vm.Recent.Single().Result.Contains("farklı çekirdek"), "işaret: " + vm.Recent.Single().Result);
                True(vm.Warning.Contains("1 satır"), "uyarı: " + vm.Warning);
            });
            T("ST-1: Ayarlar — çekirdek SHA-256 ve işaretler CoreInfo ile aynı; sabit değerler salt okunur açıklamasıyla; geçersiz klasör işaretlenir", () =>
            {
                string proj = Fx.TempDir();
                File.WriteAllText(Path.Combine(proj, "X.sln"), "");
                SettingsViewModel vm = DashboardPresenter.Settings(Path.Combine(proj, "out"), "/s.json", "/h.jsonl");
                True(vm.CoreSha256 == CoreInfo.ExpectedProgramSha256 && vm.CoreIsExpected && vm.HasBuildValidator && vm.HasPromptAPackage, "çekirdek");
                True(!vm.OutputFolder.IsValid, "proje içi klasör geçersiz");
                True(vm.FixedValuesNote.Contains("arayüzden değiştirilemez") && vm.FixedValuesNote.Contains("kapatılamaz"), "not");
                True(vm.Conditions.Timeout.StartsWith("300") && vm.Conditions.MaxAttempts.StartsWith("2"), "koşullar");
                Eq("1 dk 05 sn", DashboardPresenter.FormatDuration(65), "süre biçimi");
                Eq("12.5 sn", DashboardPresenter.FormatDuration(12.5), "süre biçimi sn");
                Eq("8.2 dk", DashboardPresenter.FormatCompact(492), "kısa biçim dk");
                Eq("12.5 sn", DashboardPresenter.FormatCompact(12.5), "kısa biçim sn");
            });
        }

        // ------------------------------------------------------------ H: süreç düzeyinde Main ↔ orkestratör

        private static readonly string[] LoopOnlyLines =
        {
            // Uzun olan önce: kısa metin uzun olanın içinde de geçer
            "Görev tamamlandı. Yeni bir görev girebilir veya 'exit' yazarak çıkabilirsiniz.\n",
            "Yeni bir görev girebilir veya 'exit' yazarak çıkabilirsiniz.\n",
            new string('=', 60) + "\n"
        };

        private static string MainTaskSegment(string mainConsole)
        {
            const string prompt = "Görev girin (çıkmak için 'exit'): ";
            int a = mainConsole.IndexOf(prompt, StringComparison.Ordinal);
            int b = mainConsole.IndexOf(prompt, a + prompt.Length, StringComparison.Ordinal);
            if (a < 0 || b < 0) throw new AssertException("Main konsol çıktısında görev bölümü bulunamadı:\n" + mainConsole);
            string seg = mainConsole.Substring(a + prompt.Length, b - a - prompt.Length);
            foreach (string l in LoopOnlyLines) seg = seg.Replace(l + Environment.NewLine, string.Empty);
            return seg;
        }

        private static string RunRealMain(string task, string cwd)
        {
            Type program = typeof(ForemanAgent).Assembly.GetType("ProjectForeman.Program", throwOnError: true)!;
            MethodInfo main = program.GetMethod("Main", BindingFlags.NonPublic | BindingFlags.Static)!;
            TextReader oldIn = Console.In;
            TextWriter oldOut = Console.Out;
            string oldCwd = Directory.GetCurrentDirectory();
            var sw = new StringWriter();
            try
            {
                Console.SetIn(new StringReader(task + "\nexit\n"));
                Console.SetOut(sw);
                Directory.SetCurrentDirectory(cwd);
                ((Task)main.Invoke(null, new object[] { new string[0] })!).GetAwaiter().GetResult();
            }
            finally
            {
                Console.SetIn(oldIn);
                Console.SetOut(oldOut);
                Directory.SetCurrentDirectory(oldCwd);
            }

            return sw.ToString();
        }

        private static void ProcessEquivalenceTests()
        {
            // Sahte LM: çekirdeğin LocalAiClient HttpClient'ına süreç içinde takılır; port ve ağ kullanılmaz.
            // LM Studio açık da kapalı da olsa aynı sonuç; hiçbir istek gerçek modele gitmez; test atlanmaz.
            var server = new FakeLmHandler();
            {
                void H(string name, ScriptedReply[] script, Action<RunOutcome>? extra = null)
                {
                    T(name, () =>
                    {
                        using IDisposable installed = FakeLmHandler.Install(server);

                        // 1) Gerçek Main (konsol programı), çalışma dizini = klasör A
                        string dirMain = Fx.TempDir();
                        ProjectMemory.History.Clear();
                        server.Load(script);
                        string mainConsole = RunRealMain(TaskText, dirMain);
                        var mainRequests = server.RequestBodies.ToList();
                        Eq(0, server.UnscriptedRequests, "Main: senaryo dışı istek");
                        True(server.RequestUris.All(u => u == "POST " + CoreInfo.ApiEndpoint), "Main istekleri yalnızca sahte işleyiciye: " + string.Join(",", server.RequestUris.Distinct()));

                        // 2) Orkestratör, gerçek ajanlar (LocalAiClient), çıktı = klasör B
                        string dirOrch = Fx.TempDir();
                        ProjectMemory.History.Clear();
                        server.Load(script);
                        var cap = new StringWriter();
                        TextWriter prev = Console.Out;
                        Console.SetOut(cap);
                        RunOutcome o;
                        try { o = Run(new ForemanOrchestrator(ForemanAgents.CreateDefault()).RunAsync(TaskText, dirOrch)); }
                        finally { Console.SetOut(prev); }
                        var orchRequests = server.RequestBodies.ToList();
                        Eq(0, server.UnscriptedRequests, "Orkestratör: senaryo dışı istek");

                        // a) Model istekleri: sayı, sıra, sistem prompt'u + hafıza bağlamı, kullanıcı girdisi, model, temperature
                        Eq(mainRequests.Count, orchRequests.Count, "istek sayısı");
                        for (int i = 0; i < mainRequests.Count; i++)
                            SameText(Fx.NormalizeRun(mainRequests[i]), Fx.NormalizeRun(orchRequests[i]), $"{i + 1}. model isteği gövdesi");

                        // b) Görev konsol çıktısı (yalnızca konsol döngüsüne özgü satırlar hariç)
                        SameText(Fx.NormalizeRun(MainTaskSegment(mainConsole), dirMain), Fx.NormalizeRun(cap.ToString(), dirOrch), "konsol çıktısı");

                        // c) Üretilen dosyalar: aynı adlar, Generated_* bayt bayt aynı, denetim raporu (zaman/yol hariç) aynı
                        var fa = Directory.GetFiles(dirMain).Select(x => Path.GetFileName(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
                        var fb = Directory.GetFiles(dirOrch).Select(x => Path.GetFileName(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
                        True(fa.SequenceEqual(fb), $"dosya adları: [{string.Join(",", fa)}] / [{string.Join(",", fb)}]");
                        foreach (string f in fa)
                        {
                            string ta = File.ReadAllText(Path.Combine(dirMain, f));
                            string tb = File.ReadAllText(Path.Combine(dirOrch, f));
                            if (f.StartsWith("Generated_")) SameText(ta, tb, f);
                            else SameText(Fx.NormalizeRun(ta, dirMain), Fx.NormalizeRun(tb, dirOrch), f);
                        }

                        extra?.Invoke(o);
                    });
                }

                ScriptedReply F = ScriptedReply.Ok(Fx.ForemanOut), P = ScriptedReply.Ok(Fx.PlannerOut),
                    G = ScriptedReply.Ok(Fx.Good), B = ScriptedReply.Ok(Fx.BuildBroken), S = ScriptedReply.Ok(Fx.SecurityOut),
                    RP = ScriptedReply.Ok(Fx.ReviewerPass), RF = ScriptedReply.Ok(Fx.ReviewerFail), E = ScriptedReply.ServerError();

                H("H-1: Main ↔ orkestratör (sahte LM sunucusu, gerçek ajanlar): PASS — model istekleri, konsol, dosyalar aynı",
                    new[] { F, P, G, S, RP }, o => { Eq(GateStatus.Pass, o.FinalGate, "karar"); True(o.FilesWritten, "yazıldı");
                        True(File.ReadAllText(o.AuditReportPath).Contains("ham çıktı `KARAR: PASS`"), "denetimde Reviewer'ın HAM çıktısı"); Eq("KARAR: PASS", o.Pipeline!.Attempts[0].RawReviewerOutput, "RawReviewerOutput"); });
                H("H-2: Main ↔ orkestratör: derleme hatası [B1] → düzeltme → PASS",
                    new[] { F, P, B, G, S, RP }, o => Eq(2, o.Pipeline!.AttemptsUsed, "deneme"));
                H("H-3: Main ↔ orkestratör: Reviewer iki kez FAIL → FAIL, dosya yok",
                    new[] { F, P, G, S, RF, G, S, RF }, o => { Eq(GateStatus.Fail, o.FinalGate, "karar"); True(!o.FilesWritten, "yazılmadı");
                        Eq(Fx.ReviewerFail, o.Pipeline!.Attempts[1].RawReviewerOutput, "RawReviewerOutput (çok satırlı ham çıktı)"); });
                H("H-4: Main ↔ orkestratör: Foreman sunucu hatası (500) iki kez → görev biter, denetim yazılmaz",
                    new[] { E, E }, o => Eq(RunStatus.ForemanFailed, o.Status, "durum"));
                H("H-5: Main ↔ orkestratör: Planner 1 kez 500 sonra başarılı (retry) → PASS",
                    new[] { F, E, P, G, S, RP }, o => Eq(GateStatus.Pass, o.FinalGate, "karar"));
                H("H-6: Main ↔ orkestratör: Developer iki kez 500 → ERROR, dosya yok",
                    new[] { F, P, E, E }, o => Eq(GateStatus.Error, o.FinalGate, "karar"));
                ScriptedReply NS = ScriptedReply.Ok(Fx.NoSql);
                H("H-8: Main ↔ orkestratör: 1. denemede SQL bloğu eksik → eksik blok uyarısıyla 2. deneme → PASS, dosyalar yazılır",
                    new[] { F, P, NS, G, S, RP }, o =>
                    {
                        Eq(GateStatus.Pass, o.FinalGate, "karar");
                        Eq(2, o.Pipeline!.AttemptsUsed, "deneme");
                        True(o.FilesWritten, "yazıldı");
                        WorkflowViewModel wf = WorkflowPresenter.Build(Finished(o), DateTime.UtcNow);
                        Eq("ERROR", Row(wf, "Deneme 1", "Karar kapısı").StateText, "akış: deneme 1 kararı kayıtta ERROR");
                        Eq("PASS", Row(wf, "Deneme 2", "Karar kapısı").StateText, "akış: deneme 2");
                        True(AuditPresenter.Build(Finished(o)).Attempts[0].NotRunReason.Contains("SQL kod bloğu yok"), "derleme ekranı nedeni");
                    });
                H("H-9: Main ↔ orkestratör: SQL bloğu iki denemede de eksik → ERROR, Security/Reviewer yok, dosya yazılmaz",
                    new[] { F, P, NS, NS }, o =>
                    {
                        Eq(GateStatus.Error, o.FinalGate, "karar");
                        Eq(2, o.Pipeline!.AttemptsUsed, "deneme");
                        True(!o.FilesWritten && !File.Exists(Path.Combine(o.OutputDirectory, "Generated_Library.cs")), "dosya yok");
                        True(o.Pipeline.Attempts.All(a => !a.SecurityAgentRan && !a.ReviewerAgentRan), "Security/Reviewer çalışmadı");
                    });

                // Gerçek modellerde görülen davranış (Windows, qwen2.5-7b): Foreman/Planner kural dışı kod yazar; Developer yanıtına hafızayı/örnek Main'i kopyalar
                const string LeakMarker = "PlannerSizintiDeposu";
                const string EchoMarker = "HafizaYankisiProgram";
                ScriptedReply FC = ScriptedReply.Ok(Fx.ForemanOut + "\n```csharp\nusing System.Data.SqlClient;\npublic class " + LeakMarker + "F { }\n```");
                ScriptedReply PC = ScriptedReply.Ok(Fx.PlannerOut + "\n```csharp\nusing System.Data.SqlClient;\npublic class " + LeakMarker + " { SqlConnection c; }\n```");
                ScriptedReply GE = ScriptedReply.Ok(Fx.Good + "\n---\n=== Proje Hafızası ===\n```csharp\nclass " + EchoMarker + " { static void Main() { var parola = \"123456\"; } }\n```\n```sql\nCREATE TABLE Yanki (Id INT);\n```");
                H("H-10: Main ↔ orkestratör (gerçek ForemanAgent/PlannerAgent): Foreman/Planner kodu Developer'a ve hafızaya gitmez; Developer'ın fazladan blokları taranmaz/incelenmez/yazılmaz → PASS",
                    new[] { FC, PC, GE, S, RP }, o =>
                    {
                        Eq(GateStatus.Pass, o.FinalGate, "karar");
                        Eq(1, o.Pipeline!.AttemptsUsed, "deneme");
                        List<string> req = server.RequestBodies.ToList();
                        Eq(5, req.Count, "istek sayısı");
                        True(req.Skip(1).All(r => !r.Contains(LeakMarker)), "Foreman/Planner kodu sonraki hiçbir isteğe (girdi veya hafıza) taşınmaz");
                        True(req.Skip(3).All(r => !r.Contains(EchoMarker) && !r.Contains("Yanki")), "Security/Reviewer yalnızca değerlendirilen kodu görür");
                        AttemptRecord a = o.Pipeline.Attempts[0];
                        Eq(2, a.DroppedCodeBlocks, "yok sayılan blok");
                        True(a.RawDeveloperOutput.Contains(EchoMarker) && !a.DeveloperOutput.Contains(EchoMarker), "ham yanıt kayıtta, değerlendirilen metinde değil");
                        True(!a.Scan!.BlockingFindings.Any(), "yankıdaki sabit parola değerlendirilmez");
                        string cs = File.ReadAllText(Path.Combine(o.OutputDirectory, "Generated_Library.cs"));
                        True(!cs.Contains(EchoMarker) && !File.ReadAllText(Path.Combine(o.OutputDirectory, "Generated_Database.sql")).Contains("Yanki"), "diske yalnızca değerlendirilen kod yazılır");
                    });

                T("H-7: uçtan uca arayüz yolu (gerçek ajanlar + sahte LM): RunCoordinator → orkestratör → sunucular; [B1]→PASS akışı tüm ekran modellerinde çekirdekle tutarlı", () =>
                {
                    using IDisposable installed = FakeLmHandler.Install(server);
                    ProjectMemory.History.Clear();
                    server.Load(new[] { F, P, B, G, S, RP });
                    string dir = Fx.TempDir();
                    string hist = Path.Combine(Fx.TempDir(), "run_history.jsonl");
                    var cap = new ConsoleCapture();
                    var rc = new RunCoordinator(cap, new RunHistoryStore(hist));
                    TextWriter prev = Console.Out;
                    Console.SetOut(cap);
                    RunOutcome? o;
                    try { o = Run(rc.StartAsync(TaskText, dir)); }
                    finally { Console.SetOut(prev); }
                    Eq(0, server.Remaining, "senaryonun tamamı tüketildi");
                    Eq(GateStatus.Pass, o!.FinalGate, "karar");
                    RunSession sess = rc.Current!;
                    WorkflowViewModel wf = WorkflowPresenter.Build(sess, DateTime.UtcNow);
                    Eq("FAIL", Row(wf, "Deneme 1", "Karar kapısı").StateText, "akış: deneme 1");
                    Eq("PASS", Row(wf, "Deneme 2", "Karar kapısı").StateText, "akış: deneme 2");
                    Eq(StepPhase.Succeeded, Row(wf, "Deneme 2", "Reviewer").Phase, "akış: reviewer");
                    CodeVariantViewModel ap = OutputPresenter.Build(sess, CodeKind.CSharp).Variants.Single(v => v.Key == "approved");
                    Eq(File.ReadAllText(Path.Combine(dir, "Generated_Library.cs")), ap.Code, "onaylı kod = disk");
                    Eq("CS0103", AuditPresenter.Build(sess).Attempts[0].Diagnostics.First(d => d.IsError).Code, "derleme tanısı");
                    SecurityAuditViewModel sec = AuditPresenter.Security(sess);
                    Eq("KARAR: PASS", sec.Attempts[1].ReviewerRaw, "Reviewer HAM çıktısı (gözlemci türü korudu)");
                    True(sec.Audit.Exists && sec.Audit.Content.Contains("ham çıktı `KARAR: PASS`"), "denetim raporunda ham çıktı");
                    True(cap.GetAllText().Contains("NİHAİ KARAR: PASS (Onaylandı)"), "ham günlük");
                    var h = new RunHistoryStore(hist).Load();
                    True(h.Entries.Count == 1 && h.Entries[0].FinalGate == "PASS" && h.Entries[0].BuildStatuses.SequenceEqual(new[] { "Failed", "Passed" }), "geçmiş kaydı");
                });
            }
        }
    }
}
