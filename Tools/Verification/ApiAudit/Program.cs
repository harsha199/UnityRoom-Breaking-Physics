// API audit: every Unity symbol the kit uses (as compiled against the stand-in library) is looked up in
// Unity's real C# sources and compared: does it exist, same kind, same parameter types, settable, obsolete?
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static class Program
{
    sealed class Usage { public ISymbol Symbol; public string Where; public bool Written; public int Count; }
    sealed class TypeEntry { public string FullName; public readonly List<MemberDeclarationSyntax> Decls = new(); }
    sealed class Result { public string Status; public string Id; public string Where; public string Ref; public string Note; }

    static readonly Dictionary<string, TypeEntry> Index = new();
    static readonly Dictionary<string, List<string>> BySimpleName = new();
    static readonly Dictionary<SyntaxTree, string> TreePath = new();

    static readonly SymbolDisplayFormat TypeFmt = new SymbolDisplayFormat(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.None);

    static int Main(string[] args)
    {
        var stubDirs = new List<string>(); var refDirs = new List<string>(); var kitDirs = new List<string>();
        var defines = new List<string> { "UNITY_EDITOR", "UNITY_6000_0_OR_NEWER" };
        bool verbose = false; string stubAssembly = "Stubs";
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--stubs": stubDirs.Add(args[++i]); break;
                case "--kit": kitDirs.Add(args[++i]); break;
                case "--ref": refDirs.Add(args[++i]); break;
                case "--verbose": verbose = true; break;
                // a scripting define the kit is compiled with, e.g. RAGEROOM_URP (set by the editor assembly when URP is installed)
                case "--define": defines.Add(args[++i]); break;
            }
        }

        var tpa = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator);
        var bcl = tpa.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
        var parse = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: defines);

        // 1) stand-in library
        var stubParse = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: new[] { "UNITY_EDITOR", "UNITY_6000_0_OR_NEWER" });
        var stubTrees = stubDirs.SelectMany(d => Directory.GetFiles(d, "*.cs", SearchOption.AllDirectories))
            .Where(f => !Unix(f).Contains("/obj/") && !Unix(f).Contains("/bin/"))
            .Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), stubParse, f)).ToList();
        var stubs = CSharpCompilation.Create(stubAssembly, stubTrees, bcl,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        var stubErrors = stubs.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        if (stubErrors.Count > 0) { Console.WriteLine("STUB COMPILE ERRORS:"); foreach (var e in stubErrors.Take(20)) Console.WriteLine("  " + e); return 2; }

        // 2) the kit
        var kitTrees = kitDirs.SelectMany(d => Directory.GetFiles(d, "*.cs", SearchOption.AllDirectories))
            .Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), parse, f)).ToList();
        var kit = CSharpCompilation.Create("Kit", kitTrees, bcl.Append(stubs.ToMetadataReference()),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var kitErrors = kit.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        if (kitErrors.Count > 0) { Console.WriteLine("KIT COMPILE ERRORS:"); foreach (var e in kitErrors.Take(30)) Console.WriteLine("  " + e); return 2; }

        // 3) every stand-in symbol the kit touches
        var used = new Dictionary<string, Usage>();
        void Record(ISymbol sym, SyntaxNode node, bool written)
        {
            if (sym == null) return;
            if (sym is IMethodSymbol ms)
            {
                if (ms.MethodKind is MethodKind.BuiltinOperator or MethodKind.EventAdd or MethodKind.EventRemove or MethodKind.PropertyGet or MethodKind.PropertySet) return;
                sym = ms.ReducedFrom ?? ms;
            }
            sym = sym.OriginalDefinition;
            if (sym.Kind is SymbolKind.Local or SymbolKind.Parameter or SymbolKind.Namespace or SymbolKind.TypeParameter or SymbolKind.RangeVariable or SymbolKind.Label) return;
            if (sym is IArrayTypeSymbol) return;
            if (sym.ContainingAssembly == null || sym.ContainingAssembly.Name != stubAssembly) return;
            string id = sym.GetDocumentationCommentId() ?? sym.ToDisplayString();
            if (!used.TryGetValue(id, out var u))
            {
                var pos = node.GetLocation().GetLineSpan();
                u = new Usage { Symbol = sym, Where = Path.GetFileName(pos.Path) + ":" + (pos.StartLinePosition.Line + 1) };
                used[id] = u;
            }
            u.Count++; u.Written |= written;
            if (sym.ContainingType != null && sym.Kind != SymbolKind.NamedType) Record(sym.ContainingType, node, false);
        }

        foreach (var tree in kitTrees)
        {
            var model = kit.GetSemanticModel(tree);
            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                switch (node)
                {
                    case IdentifierNameSyntax or GenericNameSyntax:
                    case BaseObjectCreationExpressionSyntax:
                    case ElementAccessExpressionSyntax:
                    case BinaryExpressionSyntax or PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax or AssignmentExpressionSyntax:
                    case AttributeSyntax:
                        Record(model.GetSymbolInfo(node).Symbol, node, IsWritten(node));
                        break;
                }
                if (node is ExpressionSyntax e)
                {
                    var conv = model.GetConversion(e);
                    if (conv.IsUserDefined && conv.MethodSymbol != null) Record(conv.MethodSymbol, node, false);
                }
                if (node is BaseTypeDeclarationSyntax td && model.GetDeclaredSymbol(td) is INamedTypeSymbol declared)
                {
                    // interface members the kit implements, and base classes it derives from
                    foreach (var iface in declared.AllInterfaces)
                        foreach (var m in iface.GetMembers()) Record(m, node, false);
                    for (var b = declared.BaseType; b != null; b = b.BaseType) Record(b, node, false);
                }
            }
        }

        // 4) index the reference sources
        var refParse = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: new[] {
            "UNITY_EDITOR", "UNITY_6000_0_OR_NEWER", "UNITY_2019_4_OR_NEWER", "UNITY_2020_2_OR_NEWER", "UNITY_2021_2_OR_NEWER", "UNITY_2022_3_OR_NEWER",
            "UNITY_INPUT_SYSTEM_ENABLE_UI", "ENABLE_INPUT_SYSTEM", "PACKAGE_DOCS_GENERATION", "UNITY_INPUT_SYSTEM_PROJECT_WIDE_ACTIONS" });
        int files = 0;
        foreach (var dir in refDirs)
            foreach (var f in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                string u = Unix(f);
                if (u.Contains("/Tests/") || u.Contains("/Samples~/") || u.Contains("/.git/")) continue;
                SyntaxTree t;
                try { t = CSharpSyntaxTree.ParseText(File.ReadAllText(f), refParse, f); } catch { continue; }
                TreePath[t] = f; files++;
                IndexMembers(((CompilationUnitSyntax)t.GetRoot()).Members, "", "");
            }
        Console.WriteLine($"Reference index: {files} files, {Index.Count} types. Kit uses {used.Count} Unity symbols.");

        // 5) compare
        var results = new List<Result>();
        foreach (var u in used.Values.OrderBy(x => x.Symbol.GetDocumentationCommentId() ?? ""))
            results.Add(Check(u));

        foreach (var g in results.GroupBy(r => r.Status).OrderBy(g => g.Key))
            Console.WriteLine($"  {g.Key,-16} {g.Count()}");
        Console.WriteLine();
        foreach (var r in results.Where(r => verbose || !r.Status.StartsWith("OK")))
            Console.WriteLine($"{r.Status,-16} {r.Id}\n{"",-16} used at {r.Where}{(r.Ref != null ? "  |  ref: " + r.Ref : "")}{(string.IsNullOrEmpty(r.Note) ? "" : "\n" + new string(' ', 16) + " " + r.Note)}");
        return results.Any(r => !r.Status.StartsWith("OK")) ? 1 : 0;
    }

    static bool IsWritten(SyntaxNode node)
    {
        SyntaxNode expr = node;
        if (expr.Parent is MemberAccessExpressionSyntax ma && ma.Name == expr) expr = ma;
        var p = expr.Parent;
        if (p is AssignmentExpressionSyntax asg && asg.Left == expr) return true;
        if (p is PrefixUnaryExpressionSyntax pre && (pre.IsKind(SyntaxKind.PreIncrementExpression) || pre.IsKind(SyntaxKind.PreDecrementExpression))) return true;
        if (p is PostfixUnaryExpressionSyntax post && (post.IsKind(SyntaxKind.PostIncrementExpression) || post.IsKind(SyntaxKind.PostDecrementExpression))) return true;
        if (p is ArgumentSyntax arg && !arg.RefKindKeyword.IsKind(SyntaxKind.None)) return true;
        return false;
    }

    // ---------------------------------------------------------------- reference index

    static void IndexMembers(SyntaxList<MemberDeclarationSyntax> members, string ns, string outer)
    {
        foreach (var m in members)
        {
            switch (m)
            {
                case BaseNamespaceDeclarationSyntax nsd:
                    IndexMembers(nsd.Members, ns.Length == 0 ? nsd.Name.ToString() : ns + "." + nsd.Name, "");
                    break;
                case BaseTypeDeclarationSyntax td:
                    string name = (ns.Length == 0 ? "" : ns + ".") + outer + td.Identifier.Text;
                    AddType(name, td.Identifier.Text, td);
                    if (td is TypeDeclarationSyntax t) IndexMembers(t.Members, ns, outer + td.Identifier.Text + ".");
                    break;
                case DelegateDeclarationSyntax dd:
                    AddType((ns.Length == 0 ? "" : ns + ".") + outer + dd.Identifier.Text, dd.Identifier.Text, dd);
                    break;
            }
        }
    }

    static void AddType(string full, string simple, MemberDeclarationSyntax decl)
    {
        if (!Index.TryGetValue(full, out var e)) { e = new TypeEntry { FullName = full }; Index[full] = e; }
        e.Decls.Add(decl);
        if (!BySimpleName.TryGetValue(simple, out var list)) { list = new List<string>(); BySimpleName[simple] = list; }
        if (!list.Contains(full)) list.Add(full);
    }

    static string NamespaceOf(string full)
    {
        // longest prefix that is not itself a type
        string s = full;
        while (true)
        {
            int dot = s.LastIndexOf('.');
            if (dot < 0) return "";
            s = s.Substring(0, dot);
            if (!Index.ContainsKey(s)) return s;
        }
    }

    static string ResolveTypeName(string syntaxName, string fromType)
    {
        string n = Regex.Replace(syntaxName, @"<.*>", "").Replace("global::", "").Trim();
        if (Index.ContainsKey(n)) return n;
        // nested in the current type or its containers, then enclosing namespaces
        string scope = fromType;
        while (scope.Length > 0)
        {
            if (Index.ContainsKey(scope + "." + n)) return scope + "." + n;
            int dot = scope.LastIndexOf('.');
            scope = dot < 0 ? "" : scope.Substring(0, dot);
        }
        string simple = n.Contains('.') ? n.Substring(n.LastIndexOf('.') + 1) : n;
        if (BySimpleName.TryGetValue(simple, out var list))
        {
            if (list.Count == 1) return list[0];
            string ns = NamespaceOf(fromType);
            var best = list.Where(x => x.EndsWith("." + n) || x == n).OrderByDescending(x => CommonPrefix(x, ns)).ThenBy(x => x.Length).FirstOrDefault();
            return best ?? list.OrderByDescending(x => CommonPrefix(x, ns)).First();
        }
        return null;
    }

    static int CommonPrefix(string a, string b) { int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++; return i; }

    static string MemberKey(MemberDeclarationSyntax m, string wanted)
    {
        switch (m)
        {
            case MethodDeclarationSyntax x: return x.Identifier.Text;
            case PropertyDeclarationSyntax x: return x.Identifier.Text;
            case EventDeclarationSyntax x: return x.Identifier.Text;
            case EnumMemberDeclarationSyntax x: return x.Identifier.Text;
            case ConstructorDeclarationSyntax: return ".ctor";
            case IndexerDeclarationSyntax: return "this[]";
            case OperatorDeclarationSyntax x: return "op:" + x.OperatorToken.Text;
            case ConversionOperatorDeclarationSyntax: return "conv";
            case BaseFieldDeclarationSyntax x: return x.Declaration.Variables.Any(v => v.Identifier.Text == wanted) ? wanted : null;
            default: return null;
        }
    }

    static IEnumerable<(MemberDeclarationSyntax decl, string owner)> MembersNamed(string type, string key, HashSet<string> seen, bool walkBases = true)
    {
        if (!Index.TryGetValue(type, out var entry) || !seen.Add(type)) yield break;
        foreach (var d in entry.Decls)
        {
            if (d is TypeDeclarationSyntax td)
            {
                foreach (var m in td.Members) if (MemberKey(m, key) == key) yield return (m, type);
            }
            else if (d is EnumDeclarationSyntax ed)
            {
                foreach (var m in ed.Members) if (m.Identifier.Text == key) yield return (m, type);
            }
        }
        if (!walkBases) yield break;
        foreach (var d in entry.Decls)
        {
            if (d is BaseTypeDeclarationSyntax bd && bd.BaseList != null)
                foreach (var bt in bd.BaseList.Types)
                {
                    string resolved = ResolveTypeName(bt.Type.ToString(), type);
                    if (resolved == null) continue;
                    foreach (var r in MembersNamed(resolved, key, seen)) yield return r;
                }
        }
    }

    static bool InheritsFrom(string type, string wantedSimple, HashSet<string> seen)
    {
        if (!Index.TryGetValue(type, out var entry) || !seen.Add(type)) return false;
        foreach (var d in entry.Decls)
            if (d is BaseTypeDeclarationSyntax bd && bd.BaseList != null)
                foreach (var bt in bd.BaseList.Types)
                {
                    string resolved = ResolveTypeName(bt.Type.ToString(), type);
                    string simple = Regex.Replace(bt.Type.ToString(), @"<.*>", "");
                    simple = simple.Contains('.') ? simple.Substring(simple.LastIndexOf('.') + 1) : simple;
                    if (simple == wantedSimple) return true;
                    if (resolved != null && InheritsFrom(resolved, wantedSimple, seen)) return true;
                }
        return false;
    }

    /// <summary>Path with forward slashes, so the folder checks work on Windows too.</summary>
    static string Unix(string path) => path.Replace('\\', '/');

    // ---------------------------------------------------------------- comparison

    static string Loc(SyntaxNode n)
    {
        var span = n.GetLocation().GetLineSpan();
        string path = Unix(TreePath.TryGetValue(n.SyntaxTree, out var p) ? p : span.Path);
        foreach (var marker in new[] { "/unitycsreference/", "/UnityCsReference/", "/inputsystem/Packages/", "/graphics/Packages/", "/PackageCache/", "/com.unity.ugui/" })
        {
            int i = path.IndexOf(marker, StringComparison.Ordinal);
            if (i >= 0) { path = path.Substring(i + marker.Length); break; }
        }
        return path + ":" + (span.StartLinePosition.Line + 1);
    }

    static string Norm(string t)
    {
        t = Regex.Replace(t, @"\s+", "").Replace("global::", "");
        t = Regex.Replace(t, @"(?:[A-Za-z_][A-Za-z0-9_]*\.)+([A-Za-z_][A-Za-z0-9_]*)", "$1");
        t = Regex.Replace(t, @"\bSingle\b", "float"); t = Regex.Replace(t, @"\bInt32\b", "int");
        t = Regex.Replace(t, @"\bBoolean\b", "bool"); t = Regex.Replace(t, @"\bString\b", "string");
        t = Regex.Replace(t, @"\bDouble\b", "double");
        return t;
    }

    static string NormSym(ITypeSymbol t) => Norm(t.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));

    static bool HasMod(SyntaxTokenList mods, SyntaxKind kind) => mods.Any(m => m.IsKind(kind));

    static bool Hidden(SyntaxTokenList mods)
        => HasMod(mods, SyntaxKind.PrivateKeyword) || HasMod(mods, SyntaxKind.InternalKeyword) || HasMod(mods, SyntaxKind.ProtectedKeyword);

    /// <summary>Resolve 'using Alias = Some.Type;' directives of the file a declaration lives in.</summary>
    static string Alias(SyntaxNode node, string normalized)
    {
        foreach (var u in ((CompilationUnitSyntax)node.SyntaxTree.GetRoot()).DescendantNodes().OfType<UsingDirectiveSyntax>())
            if (u.Alias != null)
                normalized = Regex.Replace(normalized, @"\b" + Regex.Escape(u.Alias.Name.Identifier.Text) + @"\b", Norm(u.NamespaceOrType.ToString()));
        return normalized;
    }

    static string Obsolete(SyntaxList<AttributeListSyntax> lists)
    {
        foreach (var l in lists)
            foreach (var a in l.Attributes)
            {
                string n = a.Name.ToString();
                if (n.EndsWith("Obsolete") || n.EndsWith("ObsoleteAttribute")) return a.ToString();
            }
        return null;
    }

    static bool IsPublicMember(MemberDeclarationSyntax m)
    {
        if (m.Parent is InterfaceDeclarationSyntax || m is EnumMemberDeclarationSyntax) return true;
        return HasMod(m.Modifiers, SyntaxKind.PublicKeyword);
    }

    static string RefKind(ParameterSyntax p)
        => HasMod(p.Modifiers, SyntaxKind.OutKeyword) ? "out " : HasMod(p.Modifiers, SyntaxKind.RefKeyword) ? "ref " : "";

    static string RefKind(IParameterSymbol p)
        => p.RefKind == Microsoft.CodeAnalysis.RefKind.Out ? "out " : p.RefKind == Microsoft.CodeAnalysis.RefKind.Ref ? "ref " : "";

    static bool HasDefault(ParameterSyntax p)
        => p.Default != null || HasMod(p.Modifiers, SyntaxKind.ParamsKeyword)
           || p.AttributeLists.Any(l => l.Attributes.Any(a => a.Name.ToString().Contains("DefaultValue")));

    static string Sig(BaseParameterListSyntax pl) => pl == null ? "()" : "(" + string.Join(", ", pl.Parameters.Select(p => RefKind(p) + Norm(p.Type?.ToString() ?? "?") + (HasDefault(p) ? "=dflt" : ""))) + ")";

    /// <summary>"exact", "defaults" (reference has extra optional parameters), or null.</summary>
    static string MatchParams(IMethodSymbol sym, BaseParameterListSyntax pl, bool skipThis = false)
    {
        var want = sym.Parameters;
        var have = pl == null ? new List<ParameterSyntax>() : pl.Parameters.ToList();
        if (skipThis && have.Count > 0 && HasMod(have[0].Modifiers, SyntaxKind.ThisKeyword)) have.RemoveAt(0);
        if (have.Count < want.Length) return null;
        for (int i = 0; i < want.Length; i++)
        {
            string a = RefKind(want[i]) + NormSym(want[i].Type);
            string b = RefKind(have[i]) + Alias(have[i], Norm(have[i].Type?.ToString() ?? "?"));
            if (a != b)
            {
                // "params T[]" in the reference accepts T[] ; generic names differ only by parameter name
                if (want[i].Type is ITypeParameterSymbol) continue;
                if (want[i].Type is IArrayTypeSymbol at && at.ElementType is ITypeParameterSymbol) continue;
                return null;
            }
        }
        for (int i = want.Length; i < have.Count; i++) if (!HasDefault(have[i])) return null;
        return have.Count == want.Length ? "exact" : "defaults";
    }

    static readonly Dictionary<string, string> OperatorTokens = new()
    {
        ["op_Addition"] = "+", ["op_Subtraction"] = "-", ["op_Multiply"] = "*", ["op_Division"] = "/", ["op_UnaryNegation"] = "-",
        ["op_Equality"] = "==", ["op_Inequality"] = "!=", ["op_BitwiseAnd"] = "&", ["op_BitwiseOr"] = "|", ["op_OnesComplement"] = "~",
        ["op_LessThan"] = "<", ["op_GreaterThan"] = ">", ["op_LogicalNot"] = "!",
    };

    static Result Check(Usage u)
    {
        var sym = u.Symbol;
        var r = new Result { Id = sym.GetDocumentationCommentId() ?? sym.ToDisplayString(), Where = u.Where + (u.Count > 1 ? $" (+{u.Count - 1} more)" : "") };

        if (sym is INamedTypeSymbol nt)
        {
            string full = nt.ToDisplayString(TypeFmt);
            if (!Index.TryGetValue(full, out var entry)) { r.Status = "MISSING_TYPE"; r.Note = Hint(nt.Name); return r; }
            var decl = entry.Decls[0];
            r.Ref = Loc(decl);
            string kind = decl switch { ClassDeclarationSyntax => "Class", StructDeclarationSyntax => "Struct", InterfaceDeclarationSyntax => "Interface", EnumDeclarationSyntax => "Enum", DelegateDeclarationSyntax => "Delegate", _ => "?" };
            if (kind != nt.TypeKind.ToString()) { r.Status = "KIND_MISMATCH"; r.Note = $"stand-in is {nt.TypeKind}, Unity declares {kind}"; return r; }
            string obs = entry.Decls.Select(d => Obsolete(d.AttributeLists)).FirstOrDefault(x => x != null);
            if (obs != null) { r.Status = "OBSOLETE"; r.Note = obs; return r; }
            if (nt.TypeKind == TypeKind.Class && nt.BaseType != null && nt.BaseType.SpecialType != SpecialType.System_Object
                && nt.BaseType.Name != "Attribute" && nt.BaseType.Name != "PropertyAttribute")
            {
                if (!InheritsFrom(full, nt.BaseType.Name, new HashSet<string>()))
                { r.Status = "BASE_MISMATCH"; r.Note = $"stand-in derives from {nt.BaseType.Name}; Unity's declaration does not"; return r; }
            }
            r.Status = "OK";
            return r;
        }

        string owner = sym.ContainingType.ToDisplayString(TypeFmt);
        if (!Index.ContainsKey(owner)) { r.Status = "MISSING_TYPE"; r.Note = $"type {owner} not found. " + Hint(sym.ContainingType.Name); return r; }

        string key = sym.Name;
        IMethodSymbol method = sym as IMethodSymbol;
        if (method != null)
        {
            if (method.MethodKind == MethodKind.Constructor) key = ".ctor";
            else if (method.MethodKind == MethodKind.Conversion) key = "conv";
            else if (method.MethodKind is MethodKind.UserDefinedOperator or MethodKind.BuiltinOperator)
                key = "op:" + (OperatorTokens.TryGetValue(method.Name, out var tok) ? tok : method.Name);
        }
        if (sym is IPropertySymbol ps0 && ps0.IsIndexer) key = "this[]";

        var candidates = MembersNamed(owner, key, new HashSet<string>(), walkBases: key != ".ctor").ToList();

        if (candidates.Count == 0)
        {
            if (key == ".ctor" && method.Parameters.Length == 0)
            {
                bool anyCtor = MembersNamed(owner, ".ctor", new HashSet<string>(), false).Any();
                bool isStruct = sym.ContainingType.TypeKind == TypeKind.Struct;
                if (!anyCtor || isStruct) { r.Status = "OK"; r.Note = "implicit parameterless constructor"; return r; }
            }
            r.Status = "MISSING_MEMBER"; r.Note = TextSearch(owner, sym.Name); return r;
        }

        // ---- methods, constructors, operators, conversions
        if (method != null)
        {
            string wantSig = "(" + string.Join(", ", method.Parameters.Select(p => RefKind(p) + NormSym(p.Type))) + ")";
            (MemberDeclarationSyntax decl, string owner, string how)? best = null;
            foreach (var c in candidates)
            {
                BaseParameterListSyntax pl; SyntaxTokenList mods; int arity = 0;
                switch (c.decl)
                {
                    case MethodDeclarationSyntax m: pl = m.ParameterList; mods = m.Modifiers; arity = m.TypeParameterList?.Parameters.Count ?? 0; break;
                    case ConstructorDeclarationSyntax m: pl = m.ParameterList; mods = m.Modifiers; break;
                    case OperatorDeclarationSyntax m: pl = m.ParameterList; mods = m.Modifiers; break;
                    case ConversionOperatorDeclarationSyntax m:
                        pl = m.ParameterList; mods = m.Modifiers;
                        if (Norm(m.Type.ToString()) != NormSym(method.ReturnType)) continue;
                        break;
                    default: continue;
                }
                if (arity != method.Arity) continue;
                bool isStatic = HasMod(mods, SyntaxKind.StaticKeyword);
                if (c.decl is MethodDeclarationSyntax && isStatic != method.IsStatic) continue;
                string how = MatchParams(method, pl);
                if (how == null) continue;
                if (best == null || (how == "exact" && best.Value.how != "exact")) best = (c.decl, c.owner, how);
            }
            if (best == null)
            {
                r.Status = "SIG_MISMATCH";
                r.Note = $"kit calls {sym.Name}{wantSig}; Unity declares: " + string.Join(" ; ", candidates.Take(8).Select(c => c.decl switch
                {
                    MethodDeclarationSyntax m => (HasMod(m.Modifiers, SyntaxKind.StaticKeyword) ? "static " : "") + Sig(m.ParameterList),
                    ConstructorDeclarationSyntax m => Sig(m.ParameterList),
                    OperatorDeclarationSyntax m => Sig(m.ParameterList),
                    ConversionOperatorDeclarationSyntax m => Sig(m.ParameterList) + "->" + Norm(m.Type.ToString()),
                    _ => c.decl.Kind().ToString()
                }));
                r.Ref = Loc(candidates[0].decl);
                return r;
            }
            var b = best.Value;
            r.Ref = Loc(b.decl);
            if (!IsPublicMember(b.decl)) { r.Status = "NOT_PUBLIC"; r.Note = b.decl.Modifiers.ToString(); return r; }
            string obs = Obsolete(b.decl.AttributeLists);
            if (obs != null) { r.Status = "OBSOLETE"; r.Note = obs; return r; }
            if (b.decl is MethodDeclarationSyntax md && !(method.ReturnType is ITypeParameterSymbol) && !(method.ReturnType is IArrayTypeSymbol)
                && Alias(md, Norm(md.ReturnType.ToString())) != NormSym(method.ReturnType) && !IsTypeParameterOfOwner(md))
            { r.Status = "RETURN_MISMATCH"; r.Note = $"stand-in returns {NormSym(method.ReturnType)}, Unity returns {Norm(md.ReturnType.ToString())}"; return r; }
            r.Status = b.owner != owner ? "OK_INHERITED" : (b.how == "defaults" ? "OK_DEFAULTS" : "OK");
            if (b.owner != owner) r.Note = "declared on " + b.owner;
            return r;
        }

        // ---- properties, fields, events, enum members
        var first = candidates[0];
        r.Ref = Loc(first.decl);
        string wantType = sym switch { IPropertySymbol p => NormSym(p.Type), IFieldSymbol f => NormSym(f.Type), IEventSymbol e => NormSym(e.Type), _ => null };
        string haveType = null; bool canRead = true, canWrite = true; string obsolete = Obsolete(first.decl.AttributeLists);
        switch (first.decl)
        {
            case PropertyDeclarationSyntax p:
                haveType = Norm(p.Type.ToString());
                if (p.AccessorList != null)
                {
                    var get = p.AccessorList.Accessors.FirstOrDefault(a => a.Keyword.IsKind(SyntaxKind.GetKeyword));
                    var set = p.AccessorList.Accessors.FirstOrDefault(a => a.Keyword.IsKind(SyntaxKind.SetKeyword));
                    canRead = get != null && !Hidden(get.Modifiers);
                    canWrite = set != null && !Hidden(set.Modifiers);
                }
                else { canWrite = false; }
                break;
            case IndexerDeclarationSyntax p:
                haveType = Norm(p.Type.ToString());
                canWrite = p.AccessorList != null && p.AccessorList.Accessors.Any(a => a.Keyword.IsKind(SyntaxKind.SetKeyword) && !Hidden(a.Modifiers));
                break;
            case BaseFieldDeclarationSyntax f:
                haveType = Norm(f.Declaration.Type.ToString());
                canWrite = !HasMod(f.Modifiers, SyntaxKind.ReadOnlyKeyword) && !HasMod(f.Modifiers, SyntaxKind.ConstKeyword);
                break;
            case EventDeclarationSyntax e: haveType = Norm(e.Type.ToString()); break;
            case EnumMemberDeclarationSyntax: haveType = wantType; canWrite = false; break;
            case MethodDeclarationSyntax: r.Status = "KIND_MISMATCH"; r.Note = "stand-in has a property/field, Unity has a method"; return r;
        }
        if (!IsPublicMember(first.decl)) { r.Status = "NOT_PUBLIC"; r.Note = first.decl.Modifiers.ToString(); return r; }
        if (obsolete != null) { r.Status = "OBSOLETE"; r.Note = obsolete; return r; }
        if (sym is IFieldSymbol fs && fs.ContainingType.TypeKind == TypeKind.Enum) { r.Status = first.owner != owner ? "OK_INHERITED" : "OK"; return r; }
        if (haveType != null) haveType = Alias(first.decl, haveType);
        if (haveType != null && wantType != null && haveType != wantType)
        { r.Status = "TYPE_MISMATCH"; r.Note = $"stand-in type {wantType}, Unity type {haveType}"; return r; }
        if (!canRead) { r.Status = "NO_GETTER"; return r; }
        if (u.Written && !canWrite) { r.Status = "NO_SETTER"; r.Note = "the kit assigns to this, but Unity has no public setter"; return r; }
        bool staticWant = sym.IsStatic, staticHave = HasMod(first.decl.Modifiers, SyntaxKind.StaticKeyword) || HasMod(first.decl.Modifiers, SyntaxKind.ConstKeyword);
        if (!(first.decl is EnumMemberDeclarationSyntax) && staticWant != staticHave) { r.Status = "STATIC_MISMATCH"; return r; }
        r.Status = first.owner != owner ? "OK_INHERITED" : "OK";
        if (first.owner != owner) r.Note = "declared on " + first.owner;
        return r;
    }

    static bool IsTypeParameterOfOwner(MethodDeclarationSyntax md)
    {
        string name = md.ReturnType.ToString().Trim();
        for (SyntaxNode n = md.Parent; n != null; n = n.Parent)
            if (n is TypeDeclarationSyntax td && td.TypeParameterList != null && td.TypeParameterList.Parameters.Any(p => p.Identifier.Text == name)) return true;
        return false;
    }

    static string Hint(string simple)
        => BySimpleName.TryGetValue(simple, out var l) ? "same simple name exists as: " + string.Join(", ", l.Take(5)) : "no type with that simple name in the reference";

    /// <summary>Last resort: plain-text search of the files that declare the type (catches #if-disabled code).</summary>
    static string TextSearch(string owner, string name)
    {
        if (!Index.TryGetValue(owner, out var e)) return "";
        var sb = new StringBuilder();
        foreach (var path in e.Decls.Select(d => TreePath.TryGetValue(d.SyntaxTree, out var p) ? p : null).Where(p => p != null).Distinct())
        {
            int n = 0;
            foreach (var line in File.ReadLines(path))
            {
                n++;
                if (Regex.IsMatch(line, @"\b" + Regex.Escape(name) + @"\b") && !line.TrimStart().StartsWith("//"))
                { sb.Append($"text match {Path.GetFileName(path)}:{n}: {line.Trim()} ; "); if (sb.Length > 600) return sb.ToString(); }
            }
        }
        return sb.Length == 0 ? "not found, even as plain text, in the files declaring the type" : sb.ToString();
    }
}
