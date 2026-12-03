using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ProjectForeman.App.AppGen
{
    /// <summary>
    /// Onaylı Generated_Library.cs kaynağını Roslyn SyntaxTree ile okur (kodu derlemez, ÇALIŞTIRMAZ) ve arayüze
    /// yerleştirilecek public sınıfları, kurucuları, metotları ve ayarlanabilir özellikleri çıkarır.
    /// Desteklenmeyen öğeler (generic tür/metot, operatör, yerel/iç olmayan erişim) atlanır; atlananlar <see cref="LibraryApi.Skipped"/>'te.
    /// Bir öğenin çağrılabilirliği üretilen uygulamada yansıma ile yeniden doğrulanır; bu nedenle burada hata yapılırsa
    /// sonuç derleme hatası değil, o kartta "çözülemedi" uyarısıdır (compile-safe).
    /// </summary>
    public static class LibraryApiReader
    {
        private static readonly HashSet<string> ObjectOverrides = new HashSet<string>(StringComparer.Ordinal) { "ToString", "Equals", "GetHashCode", "Finalize" };

        public static LibraryApi Read(string source)
        {
            var api = new LibraryApi();
            SyntaxTree tree = CSharpSyntaxTree.ParseText(source ?? string.Empty, new CSharpParseOptions(LanguageVersion.Latest));
            foreach (Diagnostic d in tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(10))
            {
                api.SyntaxErrors.Add(d.ToString());
            }

            CompilationUnitSyntax root = tree.GetCompilationUnitRoot();
            foreach (TypeDeclarationSyntax t in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                if (t is InterfaceDeclarationSyntax) continue;
                string metadataName = MetadataName(t);
                if (!IsEffectivelyPublic(t))
                {
                    continue;
                }

                if (t.TypeParameterList != null || t.Ancestors().OfType<TypeDeclarationSyntax>().Any(a => a.TypeParameterList != null))
                {
                    api.Skipped.Add(metadataName + ": generic tür");
                    continue;
                }

                ApiType type = ReadType(t, metadataName, api);
                if (type.Methods.Count > 0 || type.Constructors.Any(c => c.Parameters.Count > 0))
                {
                    type.Kind = ApiTypeKind.Service;
                }
                else if (!type.IsStatic && !type.IsAbstract && type.HasParameterlessConstructor && type.Properties.Count > 0)
                {
                    type.Kind = ApiTypeKind.Entity;
                }
                else
                {
                    api.Skipped.Add(metadataName + ": çağrılabilir üye yok");
                    continue;
                }

                api.Types.Add(type);
            }

            // Hizmet sınıfları önce (sunumda asıl işlemler), sonra veri sınıfları; kaynak sırası korunur
            List<ApiType> ordered = api.Types.Where(x => x.Kind == ApiTypeKind.Service).Concat(api.Types.Where(x => x.Kind == ApiTypeKind.Entity)).ToList();
            api.Types.Clear();
            api.Types.AddRange(ordered);
            return api;
        }

        private static ApiType ReadType(TypeDeclarationSyntax t, string metadataName, LibraryApi api)
        {
            bool isStatic = t.Modifiers.Any(SyntaxKind.StaticKeyword);
            var type = new ApiType
            {
                MetadataName = metadataName,
                Name = t.Identifier.ValueText,
                Title = TurkishLabels.ForType(t.Identifier.ValueText),
                IsStatic = isStatic,
                IsAbstract = t.Modifiers.Any(SyntaxKind.AbstractKeyword)
            };

            // Kurucular (record birincil kurucusu dahil)
            var ctors = t.Members.OfType<ConstructorDeclarationSyntax>().Where(c => !c.Modifiers.Any(SyntaxKind.StaticKeyword)).ToList();
            ParameterListSyntax? primary = t.ParameterList;
            if (!isStatic && !type.IsAbstract)
            {
                if (primary != null)
                {
                    type.Constructors.Add(Member(".ctor", "Nesneyi oluştur", type.Name, primary, false, type.Name + PrintParams(primary)));
                }

                foreach (ConstructorDeclarationSyntax c in ctors.Where(c => c.Modifiers.Any(SyntaxKind.PublicKeyword)))
                {
                    if (c.ParameterList.Parameters.Count == 0) continue;
                    type.Constructors.Add(Member(".ctor", "Nesneyi oluştur", type.Name, c.ParameterList, false, type.Name + PrintParams(c.ParameterList)));
                }

                bool explicitParameterless = ctors.Any(c => c.ParameterList.Parameters.Count == 0 && c.Modifiers.Any(SyntaxKind.PublicKeyword));
                bool implicitParameterless = ctors.Count == 0 && (primary == null || primary.Parameters.Count == 0);
                type.HasParameterlessConstructor = explicitParameterless || implicitParameterless || t is StructDeclarationSyntax ||
                                                   (t is RecordDeclarationSyntax r && r.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword));
            }

            foreach (MethodDeclarationSyntax m in t.Members.OfType<MethodDeclarationSyntax>())
            {
                if (!m.Modifiers.Any(SyntaxKind.PublicKeyword)) continue;
                string name = m.Identifier.ValueText;
                if (m.TypeParameterList != null)
                {
                    api.Skipped.Add(metadataName + "." + name + ": generic metot");
                    continue;
                }

                if (m.Modifiers.Any(SyntaxKind.OverrideKeyword) && ObjectOverrides.Contains(name)) continue;
                if (name == "Main" && m.Modifiers.Any(SyntaxKind.StaticKeyword)) continue;
                bool staticMethod = m.Modifiers.Any(SyntaxKind.StaticKeyword);
                if (!staticMethod && (isStatic || type.IsAbstract)) continue;
                string signature = m.ReturnType.ToString() + " " + name + PrintParams(m.ParameterList);
                type.Methods.Add(Member(name, TurkishLabels.ForMethod(name), type.Name, m.ParameterList, staticMethod, signature));
            }

            if (!isStatic)
            {
                foreach (PropertyDeclarationSyntax p in t.Members.OfType<PropertyDeclarationSyntax>())
                {
                    if (!p.Modifiers.Any(SyntaxKind.PublicKeyword) || p.Modifiers.Any(SyntaxKind.StaticKeyword)) continue;
                    AccessorDeclarationSyntax? setter = p.AccessorList?.Accessors.FirstOrDefault(a => a.IsKind(SyntaxKind.SetAccessorDeclaration) || a.IsKind(SyntaxKind.InitAccessorDeclaration));
                    if (setter == null || setter.Modifiers.Any(SyntaxKind.PrivateKeyword) || setter.Modifiers.Any(SyntaxKind.ProtectedKeyword) || setter.Modifiers.Any(SyntaxKind.InternalKeyword)) continue;
                    type.Properties.Add(Parameter(p.Identifier.ValueText, p.Type.ToString()));
                }

                // public alanlar da veri girişi için kullanılabilir (ör. public string Ad;)
                foreach (FieldDeclarationSyntax f in t.Members.OfType<FieldDeclarationSyntax>())
                {
                    if (!f.Modifiers.Any(SyntaxKind.PublicKeyword) || f.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                        f.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) || f.Modifiers.Any(SyntaxKind.ConstKeyword)) continue;
                    foreach (VariableDeclaratorSyntax v in f.Declaration.Variables)
                    {
                        type.Properties.Add(Parameter(v.Identifier.ValueText, f.Declaration.Type.ToString()));
                    }
                }
            }

            return type;
        }

        private static ApiMember Member(string name, string title, string typeName, ParameterListSyntax list, bool isStatic, string signature)
        {
            var member = new ApiMember { Name = name, Title = title, IsStatic = isStatic, Signature = signature };
            foreach (ParameterSyntax p in list.Parameters)
            {
                member.Parameters.Add(Parameter(p.Identifier.ValueText, p.Type?.ToString() ?? "object"));
            }

            return member;
        }

        private static ApiParameter Parameter(string name, string typeText)
        {
            return new ApiParameter { Name = name, Label = TurkishLabels.ForParameter(name), TypeText = typeText, Secret = TurkishLabels.IsSecret(name) };
        }

        private static string PrintParams(ParameterListSyntax list)
        {
            return "(" + string.Join(", ", list.Parameters.Select(p => (p.Modifiers.Count > 0 ? p.Modifiers.ToString() + " " : string.Empty) + p.Type + " " + p.Identifier.ValueText)) + ")";
        }

        private static bool IsEffectivelyPublic(TypeDeclarationSyntax t)
        {
            if (!t.Modifiers.Any(SyntaxKind.PublicKeyword)) return false;
            return t.Ancestors().OfType<TypeDeclarationSyntax>().All(a => a.Modifiers.Any(SyntaxKind.PublicKeyword));
        }

        /// <summary>Yansıma adı: "AdAlani.Dis+Ic" (dosya kapsamlı ve iç içe ad alanları dahil).</summary>
        internal static string MetadataName(TypeDeclarationSyntax t)
        {
            var typeChain = new List<string> { t.Identifier.ValueText };
            foreach (TypeDeclarationSyntax outer in t.Ancestors().OfType<TypeDeclarationSyntax>())
            {
                typeChain.Insert(0, outer.Identifier.ValueText);
            }

            var ns = t.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Select(n => n.Name.ToString()).Reverse().ToList();
            string prefix = ns.Count == 0 ? string.Empty : string.Join(".", ns) + ".";
            return prefix + string.Join("+", typeChain);
        }
    }
}
