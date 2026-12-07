using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Jega.Core.Tests;

// The docs are where one looks before changing something that can break, so a name in them the code no longer has
// misleads worse than none. In their code spans and C# blocks: a file must exist, a `Type.Member` must be declared in
// that type (a member's member in the type the first returns), and a single `Type` must be Jega's or a name of the code.
public class DocsTests
{
    // The docs that ship; of the CHANGELOG only the coming version, as older versions name what they removed.
    private static readonly string[] Docs = ["docs/ARCHITECTURE.md", "docs/GLOSSARY.da.md", "docs/ADD-A-FIELD.md",
        "docs/vejledning.da.md", "docs/guide.en.md", "README.md", "README.en.md", "CONTRIBUTING.md", "CHANGELOG.md"];

    // Named in the docs, declared outside Jega and not used by name in its code.
    private static readonly HashSet<string> Outside = ["System", "Microsoft", "Autodesk", "Math", "Parallel", "Process", "JRSoftware"];

    // Said as a pattern, not as a name.
    private static readonly HashSet<string> Patterns = ["Type.Member"];

    // The schemas older models still hold, unread: named so their GUIDs are never reused (ProjectStore keeps the GUIDs).
    private static readonly HashSet<string> InOldModels =
        ["JegaContext", "JegaSurroundings", "JegaSiteFacts", "JegaOrientationBefore", "JegaImportOrigin"];

    // What every type has from object, never declared in Jega.
    private static readonly HashSet<string> FromObject = ["ToString", "Equals", "GetHashCode", "GetType"];

    private static readonly Regex Span = new(@"`([^`\r\n]+)`");
    private static readonly Regex Fence = new(@"^[ \t]*```(\w*)[^\n]*\n(.*?)^[ \t]*```[^\n]*$", RegexOptions.Multiline | RegexOptions.Singleline);
    private static readonly Regex Released = new(@"^## \[[^\]]+\] - \d{4}-", RegexOptions.Multiline);
    private static readonly Regex FileName = new(@"^[\w.\-/\\]+\.(cs|md|ps1|cmd|iss|csproj|resx|props|sln)$");
    // A file the build, the installer or Jega writes, or one on the user's PC: not in the repo to look for.
    private static readonly Regex Made = new(@"\.(dll|exe|bundle|addin|xml|rfa|log|json|csv|dxf|txt|pdf|zip|tif)\\?$");
    // A name with a dot, also on past a call or type arguments: SiteHub.Get(request).Site.
    private static readonly Regex Dotted = new(@"(?<![\w./\\])([A-Z]\w*(?:(?:<[^<>]*>)?(?:\([^()]*\))?\.[A-Za-z_]\w*)+)");
    // A local's or a parameter's members (step.Add(…)): only its members can be looked up, as words of the code.
    private static readonly Regex OnLocal = new(@"^[a-z]\w*(?:\([^()]*\))?(?:\.[A-Za-z_]\w*(?:<[^<>]*>)?(?:\([^()]*\))?)+$");
    private static readonly Regex Calls = new(@"<[^<>]*>|\([^()]*\)");
    private static readonly Regex Single = new(@"^([A-Z][A-Za-z0-9_]*)(<[^>]*>)?(\(\))?$");
    private static readonly Regex Word = new(@"[A-Za-z_]\w*");

    [Fact]
    public void The_docs_name_only_code_that_is_there()
    {
        var code = Code.Value;
        var wrong = Docs.SelectMany(d => Unknown(Published(Path.Combine(code.Root, d)), code).Select(u => $"{d}: {u}")).ToList();
        Assert.True(wrong.Count == 0, $"The docs name what the code hasn't:\n{string.Join("\n", wrong)}");
    }

    [Fact]
    public void What_is_gone_is_told_apart_from_what_is_there()
    {
        var code = Code.Value;
        Assert.Equal(["`Placement.KeepsSurveyPoint`: Placement has no KeepsSurveyPoint", "`NorthFromPlanCommand`: not in the code",
            "`Util/JegaLog.cs`: no such file", "`Core.Log.Nothing`: Log has no Nothing", "`Nowhere.Run`: no type Nowhere",
            "`SiteFetcher.Crop`: SiteFetcher has no Crop", "`SitePartStatus.IsOk`: SitePartStatus has no IsOk",
            "`Jega.Core.Nowhere`: no type Nowhere", "`SiteHub.Get(request).Nowhere`: Get has no Nowhere",
            "`SitePart.Missing`: SitePart has no Missing", "`SiteHub.Get(request).Status`: Get has no Status",
            "`SitePartStatus.Okay`: SitePartStatus has no Okay", "`SiteRequest.HeightMargin`: SiteRequest has no HeightMargin",
            "`Sources.Roads.Nowhere`: Roads has no Nowhere", "`Placement.get`: Placement has no get",
            "`step.Nowhere(\"points\")`: step has no Nowhere", "`src\\Jega.Core\\Nope\\Missing.cs`: no such file",
            "`Nowhere Thing`: Nowhere not in the code", "C# block: Sources has no Nowhere", "C# block: Nowhere not in the code"],
            Unknown("`Placement.KeepsSurveyPoint`, `NorthFromPlanCommand`, `Util/JegaLog.cs`, `Core.Log.Nothing`, `Nowhere.Run`, " +
                "`SiteFetcher.Crop`, `SitePartStatus.IsOk`, `Jega.Core.Nowhere`, `SiteHub.Get(request).Nowhere`, " +
                "`SitePart.Missing`, `SiteHub.Get(request).Status`, `SitePartStatus.Okay`, `SiteRequest.HeightMargin`, " +
                "`Sources.Roads.Nowhere`, `Placement.get`, `step.Nowhere(\"points\")`, `src\\Jega.Core\\Nope\\Missing.cs`, " +
                "`Nowhere Thing`\n\n```csharp\nvar layer = Sources.Nowhere;\n```\n\n```csharp\nNowhere(layer);\n```\n", code));
        Assert.Empty(Unknown("`Placement.Get`, `Core.Log.Escaped(\"x\", e)`, `SiteHub`, `IPlanPoint<TSelf>`, `JegaLog.cs`, " +
            "`Terrain/Dtm.cs`, `src\\Jega.Core\\Terrain\\Dtm.cs`, `step.Add(\"points\", n)`, `Math.Max`, `GRUND`, `Drawing_*`, " +
            "`1.0.0-beta.1`, `Jega Terrain`, `Jega.Core.SiteHub`, `Core.Log`, `SitePart.IsOk`, `SitePartStatus.Skipped`, " +
            "`Log.LogStep.Add`, `SiteHub.Get(request).Missing`, `SitePart<T>.Part.Why`, `Sources.Roads.Name`, `SiteParts.Facts`, " +
            "`SiteRequest.Reach`\n\n```csharp\nvar layer = Sources.Roads.Name;\n```\n\n```mermaid\nNowhere --> Thing\n```\n", code));
    }

    // Only these files and src, tests and tools go to the public repo, so a doc pointing elsewhere links to nothing
    // there, even where the file exists in a working copy.
    private static readonly string[] Shipped = [.. Docs, "DATA.md", "NOTICE", "LICENSE"];
    private static readonly Regex Link = new(@"\]\(([^)\s#]+)");
    private static readonly Regex DocsPath = new(@"(?<![\w./\\])docs[/\\][\w.\-/\\]*\w");

    [Fact]
    public void The_docs_point_only_at_what_is_published()
    {
        var root = Code.Value.Root;
        var wrong = Docs.SelectMany(d => Unpublished(d, Published(Path.Combine(root, d)), root).Select(u => $"{d}: {u}")).ToList();
        Assert.True(wrong.Count == 0, $"The docs point at files that are not published:\n{string.Join("\n", wrong)}");
    }

    [Fact]
    public void What_is_not_published_is_told_apart()
    {
        var root = Code.Value.Root;
        Assert.Equal(["docs/internal/todo.md", "docs/internal/plan.md", "docs/notes.md"],
            Unpublished("docs/ARCHITECTURE.md", "`docs/internal/plan.md`, [plan](internal/todo.md), `docs\\notes.md`", root));
        Assert.Empty(Unpublished("docs/ARCHITECTURE.md", "[g](GLOSSARY.da.md), [r](../README.md#install), [c](../src/Jega.Core), " +
            "[w](https://example.org/x.md), `docs/guide.en.md`", root));
    }

    // The files $text in $doc links to or names under docs/ that are not published, from the repo's root.
    private static List<string> Unpublished(string doc, string text, string root)
    {
        var dir = Path.GetDirectoryName(doc) ?? "";
        var links = Link.Matches(text).Select(m => m.Groups[1].Value)
            .Where(l => !l.Contains("://", StringComparison.Ordinal) && !l.StartsWith("mailto:", StringComparison.Ordinal))
            .Select(l => Path.Combine(dir, l));
        var named = DocsPath.Matches(text).Select(m => m.Value);
        return links.Concat(named)
            .Select(p => Path.GetRelativePath(root, Path.GetFullPath(Path.Combine(root, p.Replace('\\', '/')))).Replace('\\', '/'))
            .Distinct().Where(p => !Shipped.Contains(p) && !InCode(p, root)).ToList();
    }

    private static bool InCode(string path, string root) =>
        new[] { "src/", "tests/", "tools/" }.Any(d => path.StartsWith(d, StringComparison.Ordinal))
        && (File.Exists(Path.Combine(root, path)) || Directory.Exists(Path.Combine(root, path)));

    // The doc as published: the CHANGELOG up to its first released version.
    private static string Published(string path)
    {
        var text = File.ReadAllText(path);
        var released = Path.GetFileName(path) == "CHANGELOG.md" ? Released.Match(text) : Match.Empty;
        return released.Success ? text[..released.Index] : text;
    }

    // Each code span's and C# block's names the code doesn't have, with why.
    private static List<string> Unknown(string doc, Known code)
    {
        var unknown = new List<string>();
        foreach (var span in Span.Matches(Fence.Replace(doc, "")).Select(m => m.Groups[1].Value).Distinct()
            .Where(s => !Patterns.Contains(s) && !Made.IsMatch(s)))
        {
            var why = FileName.IsMatch(span) ? (code.HasFile(span) ? null : "no such file") : Names(span, code);
            if (why != null)
            {
                unknown.Add($"`{span}`: {why}");
            }
        }
        foreach (Match fence in Fence.Matches(doc))
        {
            if (fence.Groups[1].Value is "csharp" or "cs" && InBlock(fence.Groups[2].Value, code) is { } why)
            {
                unknown.Add($"C# block: {why}");
            }
        }
        return unknown;
    }

    // A block copied from the code: each of its names is one, and each Type.Member chain is looked up as in a span.
    private static string? InBlock(string block, Known code)
    {
        var tokens = SyntaxFactory.ParseTokens(block).ToList();
        // Without its strings and comments, so only the code's own chains are read.
        var literals = new[] { SyntaxKind.StringLiteralToken, SyntaxKind.CharacterLiteralToken, SyntaxKind.InterpolatedStringToken };
        var bare = string.Concat(tokens.Select(t =>
            (t.HasLeadingTrivia ? " " : "") + (literals.Contains(t.Kind()) ? "\"\"" : t.Text) + (t.HasTrailingTrivia ? " " : "")));
        if (Chains(bare, code) is { } why)
        {
            return why;
        }
        var missing = tokens.FirstOrDefault(t => t.IsKind(SyntaxKind.IdentifierToken) && !code.Names.Contains(t.ValueText)
            && SyntaxFacts.GetContextualKeywordKind(t.ValueText) == SyntaxKind.None);
        return missing == default ? null : $"{missing.ValueText} not in the code";
    }

    private static string? Names(string span, Known code)
    {
        var single = Single.Match(span);
        if (single.Success)
        {
            var name = single.Groups[1].Value;
            return code.Types.ContainsKey(name) || code.Names.Contains(name) || code.Keys.Contains(name) || InOldModels.Contains(name)
                ? null : "not in the code";
        }
        if (OnLocal.IsMatch(span))
        {
            var parts = Calls.Replace(Calls.Replace(span, ""), "").Split('.');
            var missing = parts.Skip(1).FirstOrDefault(p => !code.Names.Contains(p) && !code.Texts.Contains(p));
            return missing == null ? null : $"{parts[0]} has no {missing}";
        }
        if (span.Contains(' ') && !span.Contains('.') && !span.Contains('('))
        {
            // Text the user sees, or prose: each capitalised word is the code's, its texts' or the resx's. All capitals
            // (a switch, an acronym) can be anyone's.
            var missing = Word.Matches(span).Select(m => m.Value).FirstOrDefault(w => char.IsUpper(w[0]) && w.Any(char.IsLower)
                && !code.Types.ContainsKey(w) && !code.Names.Contains(w) && !code.Texts.Contains(w));
            return missing == null ? null : $"{missing} not in the code";
        }
        return Chains(span, code);
    }

    // The first Type.Member chain in $text the code doesn't have, with why.
    private static string? Chains(string text, Known code)
    {
        foreach (var dotted in Dotted.Matches(text).Select(m => Unprefixed(Calls.Replace(Calls.Replace(m.Groups[1].Value, ""), ""))).Where(d => d.Length > 0))
        {
            if (Chain(dotted.Split('.'), code) is { } why)
            {
                return why;
            }
        }
        return null;
    }

    private static string? Chain(string[] parts, Known code)
    {
        if (Outside.Contains(parts[0]))
        {
            return null;
        }
        if (!code.Types.ContainsKey(parts[0]))
        {
            // Said as Jega's (Jega.Core.Name), as Revit's or .NET's as Jega's code uses it, or as data the code names (a
            // schema's field): its members are names of the code.
            if (parts.Length == 1 || (!code.Names.Contains(parts[0]) && !code.Keys.Contains(parts[0])))
            {
                return $"no type {parts[0]}";
            }
            var missing = parts.Skip(1).FirstOrDefault(p => !code.Names.Contains(p) && !code.Keys.Contains(p));
            return missing == null ? null : $"{parts[0]} has no {missing}";
        }
        var at = new Reach([parts[0]], Open: false);
        for (var i = 1; i < parts.Length; i++)
        {
            at = code.Member(at, parts[i]);
            if (at == null)
            {
                return $"{parts[i - 1]} has no {parts[i]}";
            }
        }
        return null;
    }

    // Jega's own namespaces said in front of a name.
    private static string Unprefixed(string dotted)
    {
        if (dotted is "Jega.Core" or "Jega.Revit" or "Jega.Core.Tests")
        {
            return "";
        }
        foreach (var prefix in new[] { "Jega.Core.Tests.", "Jega.Core.", "Jega.Revit.", "Core." })
        {
            if (dotted.StartsWith(prefix, StringComparison.Ordinal))
            {
                return dotted[prefix.Length..];
            }
        }
        return dotted;
    }

    // Where a chain has got to: Jega's types a member may be in, and whether it may also be outside Jega's, where any
    // name of the code is taken (a List's Count, a Window's Show).
    private sealed record Reach(HashSet<string> Types, bool Open);

    // A type of Jega's (all its parts and namesakes together): each member with the types it gives, and its bases.
    private sealed class Declared
    {
        public readonly Dictionary<string, HashSet<string>> Members = new(StringComparer.Ordinal);
        public readonly HashSet<string> Bases = new(StringComparer.Ordinal);

        public void Add(string member, string type)
        {
            if (!Members.TryGetValue(member, out var types))
            {
                Members[member] = types = new(StringComparer.Ordinal);
            }
            types.Add(type);
        }
    }

    private static readonly Lazy<Known> Code = new(() => new Known());

    // The code and the files beside it, read once for both tests.
    private sealed class Known
    {
        // What a member gives when it gives nothing: nothing can follow it.
        private const string Nothing = " void";

        public readonly string Root;
        public readonly Dictionary<string, Declared> Types = new(StringComparer.Ordinal);
        // Every name in the C# code (declared or used: Revit's and .NET's too), its comments and strings left out.
        public readonly HashSet<string> Names = new(StringComparer.Ordinal);
        // A name said only as data: a resx key, a string that is one name ("GRUND", "mat:Jordstykke_Gaeldende"), a word
        // of a project or installer file.
        public readonly HashSet<string> Keys = new(StringComparer.Ordinal);
        // Every word of the code's strings and of the files beside it, the resx's texts included.
        public readonly HashSet<string> Texts = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Declared> _extensions = new(StringComparer.Ordinal);
        private readonly List<string> _files;

        public Known()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Jega.Core")))
            {
                dir = dir.Parent;
            }
            Assert.NotNull(dir);
            Root = dir!.FullName;
            var sep = Path.DirectorySeparatorChar;
            _files = new[] { "src", "tests", "tools" }
                .SelectMany(d => Directory.EnumerateFiles(Path.Combine(Root, d), "*", SearchOption.AllDirectories))
                .Where(f => !f.Contains($"{sep}obj{sep}", StringComparison.Ordinal) && !f.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
                .Concat(Directory.EnumerateFiles(Root))
                .ToList();
            var read = new[] { ".csproj", ".props", ".addin", ".xml", ".iss", ".ps1", ".cmd" };
            foreach (var file in _files)
            {
                switch (Path.GetExtension(file))
                {
                    case ".cs":
                        Read(CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot(), Path.GetFileName(file) == "DocsTests.cs");
                        break;
                    case ".resx":
                        foreach (var data in XDocument.Load(file).Root!.Elements("data"))
                        {
                            Keys.Add((string)data.Attribute("name")!);
                            Texts.UnionWith(Words((string?)data.Element("value") ?? ""));
                        }
                        break;
                    case var ext when read.Contains(ext):
                        var words = Words(File.ReadAllText(file)).ToList();
                        Keys.UnionWith(words);
                        Texts.UnionWith(words);
                        break;
                }
            }
        }

        private static readonly Regex NameLike = new(@"^[A-Za-z_][\w.:/\-]*$");

        private static IEnumerable<string> Words(string s) => Word.Matches(s).Select(m => m.Value);

        // $self is this file: it names what is gone, to show it is caught, so only its declarations count.
        private void Read(SyntaxNode root, bool self)
        {
            if (!self)
            {
                foreach (var token in root.DescendantTokens())
                {
                    if (token.IsKind(SyntaxKind.IdentifierToken))
                    {
                        Names.Add(token.ValueText);
                    }
                    else if (token.IsKind(SyntaxKind.StringLiteralToken) || token.IsKind(SyntaxKind.InterpolatedStringTextToken))
                    {
                        Texts.UnionWith(Words(token.ValueText));
                        if (NameLike.IsMatch(token.ValueText))
                        {
                            Keys.UnionWith(Words(token.ValueText));
                        }
                    }
                }
            }
            foreach (var node in root.DescendantNodes())
            {
                switch (node)
                {
                    case DelegateDeclarationSyntax d:
                        Of(d.Identifier.Text);
                        Names.Add(d.Identifier.Text);
                        break;
                    case EnumDeclarationSyntax e:
                        var values = Of(e.Identifier.Text);
                        foreach (var value in e.Members)
                        {
                            values.Add(value.Identifier.Text, e.Identifier.Text);
                        }
                        Names.Add(e.Identifier.Text);
                        break;
                    case TypeDeclarationSyntax t:
                        Declare(t);
                        break;
                }
            }
        }

        private void Declare(TypeDeclarationSyntax type)
        {
            var name = type.Identifier.Text;
            var declared = Of(name);
            Names.Add(name);
            declared.Bases.UnionWith(type.BaseList?.Types.Select(b => TypeOf(b.Type)) ?? []);
            if (type is RecordDeclarationSyntax { ParameterList: { } parameters })
            {
                foreach (var p in parameters.Parameters)
                {
                    declared.Add(p.Identifier.Text, TypeOf(p.Type));
                }
            }
            foreach (var member in type.Members)
            {
                switch (member)
                {
                    case MethodDeclarationSyntax m:
                        declared.Add(m.Identifier.Text, TypeOf(m.ReturnType));
                        if (m.ParameterList.Parameters.FirstOrDefault() is { } first && first.Modifiers.Any(SyntaxKind.ThisKeyword))
                        {
                            Extended(TypeOf(first.Type)).Add(m.Identifier.Text, TypeOf(m.ReturnType));
                        }
                        break;
                    case PropertyDeclarationSyntax p:
                        declared.Add(p.Identifier.Text, TypeOf(p.Type));
                        break;
                    case EventDeclarationSyntax e:
                        declared.Add(e.Identifier.Text, TypeOf(e.Type));
                        break;
                    case BaseFieldDeclarationSyntax f:
                        foreach (var v in f.Declaration.Variables)
                        {
                            declared.Add(v.Identifier.Text, TypeOf(f.Declaration.Type));
                        }
                        break;
                    case BaseTypeDeclarationSyntax nested:
                        declared.Add(nested.Identifier.Text, nested.Identifier.Text);
                        break;
                    case DelegateDeclarationSyntax d:
                        declared.Add(d.Identifier.Text, d.Identifier.Text);
                        break;
                }
            }
        }

        private Declared Of(string type) => Types.TryGetValue(type, out var d) ? d : Types[type] = new();

        private Declared Extended(string type) => _extensions.TryGetValue(type, out var d) ? d : _extensions[type] = new();

        // The type a member gives, by its simple name; awaited, as the docs say what a call brings. "" when the syntax
        // can't say (a tuple, an array, a predefined type): what follows is looked up as outside Jega's.
        private static string TypeOf(TypeSyntax? type) => type switch
        {
            NullableTypeSyntax n => TypeOf(n.ElementType),
            RefTypeSyntax r => TypeOf(r.Type),
            PredefinedTypeSyntax p => p.Keyword.IsKind(SyntaxKind.VoidKeyword) ? Nothing : "",
            GenericNameSyntax { Identifier.Text: "Task" or "ValueTask", TypeArgumentList.Arguments: [var awaited] } => TypeOf(awaited),
            IdentifierNameSyntax { Identifier.Text: "Task" or "ValueTask" } => Nothing,
            SimpleNameSyntax s => s.Identifier.Text,
            QualifiedNameSyntax q => TypeOf(q.Right),
            AliasQualifiedNameSyntax a => TypeOf(a.Name),
            _ => "",
        };

        // Where $member of what $at reaches leads, or null when none of it has one.
        public Reach? Member(Reach at, string member)
        {
            var types = new HashSet<string>(StringComparer.Ordinal);
            var found = false;
            var open = false;
            foreach (var type in at.Types)
            {
                foreach (var given in Given(type, member, []))
                {
                    found = true;
                    if (Types.ContainsKey(given))
                    {
                        types.Add(given);
                    }
                    else
                    {
                        open |= given != Nothing;
                    }
                }
                if (!found && (FromObject.Contains(member) || (OutsideBase(type, []) && Names.Contains(member))))
                {
                    found = open = true;
                }
            }
            if (!found && at.Open && Names.Contains(member))
            {
                found = open = true;
            }
            return found ? new Reach(types, open) : null;
        }

        // The types $member of $type gives, from the type, its Jega bases and its extensions.
        private IEnumerable<string> Given(string type, string member, HashSet<string> seen)
        {
            if (!seen.Add(type))
            {
                return [];
            }
            var own = Types.TryGetValue(type, out var d) && d.Members.TryGetValue(member, out var t) ? t : [];
            var extended = _extensions.TryGetValue(type, out var e) && e.Members.TryGetValue(member, out var x) ? x : [];
            var inherited = d?.Bases.Where(Types.ContainsKey).SelectMany(b => Given(b, member, seen)) ?? [];
            return [.. own, .. extended, .. inherited];
        }

        // Whether $type has a base declared outside Jega (a Window, an Exception), whose members the syntax can't list.
        private bool OutsideBase(string type, HashSet<string> seen) =>
            seen.Add(type) && Types.TryGetValue(type, out var d) && d.Bases.Any(b => !Types.ContainsKey(b) || OutsideBase(b, seen));

        // A path from the repo, src, a project or Core/ or Revit/; a bare name anywhere.
        public bool HasFile(string span)
        {
            var path = span.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            if (!path.Contains(Path.DirectorySeparatorChar))
            {
                return _files.Any(f => Path.GetFileName(f) == span) || File.Exists(Path.Combine(Root, path));
            }
            var under = new[] { "", "src", Path.Combine("src", "Jega.Core"), Path.Combine("src", "Jega.Revit"), Path.Combine("tests", "Jega.Core.Tests") };
            var core = "Core" + Path.DirectorySeparatorChar;
            var revit = "Revit" + Path.DirectorySeparatorChar;
            var named = path.StartsWith(core, StringComparison.Ordinal) ? Path.Combine("src", "Jega.Core", path[core.Length..])
                : path.StartsWith(revit, StringComparison.Ordinal) ? Path.Combine("src", "Jega.Revit", path[revit.Length..]) : null;
            return under.Any(u => File.Exists(Path.Combine(Root, u, path))) || (named != null && File.Exists(Path.Combine(Root, named)));
        }
    }
}
