namespace Ravel.Runtime;

using System.Reflection;
using System.Text;

internal static class Obfuscator
{
    private static readonly string[] Special =
        ["init", "this", "parent", "self", "parentInit", "object", "class", "Ravel", "using", "export"];

    private static HashSet<string>? _protected;

    public static string Obfuscate(string source, string? fileName = null)
    {
        var flow = Parser.DeclaresMoreControlFlow(source);
        var tokens = new Lexer(source, fileName).Tokenize();
        var program = new Parser(new Lexer(source, fileName).Tokenize(), fileName, flow).ParseTree();
        var library = program.Statements.OfType<DirectiveStatement>().Any(d => d.Name == "Library");
        var collector = new Collector(library);
        collector.Program(program);
        var protectedNames = Protected();
        var literals = new List<string>();
        foreach (var token in tokens)
            if (token.Type is TokenType.String or TokenType.Char && token.Lexeme.Length > 0)
                literals.Add(token.Lexeme);
        var literalNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in collector.Defined)
            if (literals.Any(text => ContainsWord(text, name))) literalNames.Add(name);
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var used = new HashSet<string>(collector.Seen, StringComparer.Ordinal);
        used.UnionWith(protectedNames);
        var counter = 0;
        foreach (var name in collector.Defined)
        {
            if (collector.Api.Contains(name) || protectedNames.Contains(name)) continue;
            if (OperatorSymbols.IsSymbol(name) || !IsIdentifier(name)) continue;
            if (map.ContainsKey(name)) continue;
            if (literalNames.Contains(name)) continue;
            string candidate;
            do
            {
                candidate = "_o" + Base36(counter++);
            } while (used.Contains(candidate));
            used.Add(candidate);
            map[name] = candidate;
        }
        if (map.Count == 0) return source;
        return new Rewriter(map).Rewrite(source);
    }

    private static bool IsIdentifier(string name)
    {
        if (name.Length == 0) return false;
        if (!(char.IsLetter(name[0]) || name[0] == '_')) return false;
        foreach (var c in name)
            if (!(char.IsLetterOrDigit(c) || c == '_'))
                return false;
        return true;
    }

    private static bool ContainsWord(string text, string word)
    {
        var at = 0;
        while (true)
        {
            at = text.IndexOf(word, at, StringComparison.Ordinal);
            if (at < 0) return false;
            var before = at == 0 || !IsIdentChar(text[at - 1]);
            var after = at + word.Length >= text.Length || !IsIdentChar(text[at + word.Length]);
            if (before && after) return true;
            at++;
        }
    }

    private static bool IsIdentChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static string Base36(int n)
    {
        const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
        if (n == 0) return "0";
        var sb = new StringBuilder();
        while (n > 0)
        {
            sb.Insert(0, digits[n % 36]);
            n /= 36;
        }
        return sb.ToString();
    }

    private static HashSet<string> Protected()
    {
        if (_protected is not null) return _protected;
        var set = new HashSet<string>(Special, StringComparer.Ordinal);
        var asm = typeof(ClassMethodAttribute).Assembly;
        foreach (var type in asm.GetTypes())
        {
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                foreach (var attr in method.GetCustomAttributes(false))
                {
                    switch (attr)
                    {
                        case ClassMethodAttribute m: set.Add(m.Name); break;
                        case ClassPropertyAttribute p: set.Add(p.Name); break;
                        case ClassPropertySetterAttribute ps: set.Add(ps.Name); break;
                        case ClassOpAttribute op: set.Add(op.Op); break;
                    }
                }
            }
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                foreach (var attr in field.GetCustomAttributes(false))
                    if (attr is ClassValueAttribute v)
                        set.Add(v.Name);
            }
        }
        foreach (var file in LibFiles())
        {
            try
            {
                var text = File.ReadAllText(file);
                var program = Parser.ParseSourceUnlowered(text, file, Parser.DeclaresMoreControlFlow(text));
                var collector = new Collector(true);
                collector.Program(program);
                set.UnionWith(collector.Api);
            }
            catch (Exception ex) when (ex is SyntaxException or RuntimeException or IOException or UnauthorizedAccessException)
            {
            }
        }
        return _protected = set;
    }

    private static IEnumerable<string> LibFiles()
    {
        foreach (var dir in new[] { Path.Combine(AppContext.BaseDirectory, "lib"), Path.Combine(Directory.GetCurrentDirectory(), "lib") })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.GetFiles(dir, "*.rav"))
                yield return file;
            break;
        }
    }

    private sealed class Collector(bool library)
    {
        public readonly HashSet<string> Defined = new(StringComparer.Ordinal);
        public readonly HashSet<string> Api = new(StringComparer.Ordinal);
        public readonly HashSet<string> Modules = new(StringComparer.Ordinal);
        public readonly HashSet<string> Seen = new(StringComparer.Ordinal);

        public void Program(Program p)
        {
            foreach (var st in p.Statements)
                Statement(st, library, false);
        }

        private void Define(string name, bool api, bool module = false)
        {
            if (name.Length == 0 || name == "_") return;
            Defined.Add(name);
            Seen.Add(name);
            if (api) Api.Add(name);
            if (module) Modules.Add(name);
        }

        private void Statement(Statement s, bool api, bool module)
        {
            switch (s)
            {
                case VarDefinition v:
                    Define(v.Name, api, module);
                    Expr(v.TypeAnnotation);
                    Expr(v.Value);
                    break;
                case Assignment a:
                    Seen.Add(a.Name);
                    Expr(a.Value);
                    break;
                case SlotAssign sa:
                    Expr(sa.Path);
                    Expr(sa.Value);
                    break;
                case ExpressionStatement es:
                    Expr(es.Expr);
                    break;
                case DirectiveStatement d:
                    Expr(d.Value);
                    break;
                case ExpandStatement ex:
                    Expr(ex.Target);
                    Statement(ex.Body, api, module);
                    break;
                case BindStatement bd:
                    Define(bd.Name, false);
                    Expr(bd.Monad);
                    break;
                case Destructure d:
                    Pattern(d.Pattern, false);
                    Expr(d.Value);
                    break;
            }
        }

        private static string? CallRoot(Expression f)
        {
            while (f is CallExpr c) f = c.Function;
            return f is IdentifierExpr id ? id.Name : null;
        }

        private void Expr(Expression? e)
        {
            switch (e)
            {
                case null:
                case NumberLiteral or StringLiteral or CharLiteral or VoidLiteral or LiteralExpr or HoleExpr:
                    break;
                case IdentifierExpr id:
                    Seen.Add(id.Name);
                    break;
                case FStringExpr fs:
                    foreach (var part in fs.Parts)
                        Expr(part.Interp);
                    break;
                case CallExpr c:
                    Expr(c.Function);
                    if (c.Argument is BlockExpr blk)
                    {
                        var root = CallRoot(c.Function);
                        if (root is "class" or "interface" or "with" or "type") Block(blk, true, false);
                        else if (root == "Ravel") Block(blk, library, !library);
                        else if (c.Function is MemberAccess { Member: "Append" }) Block(blk, true, false);
                        else Block(blk, false, false);
                    }
                    else
                    {
                        Expr(c.Argument);
                    }
                    break;
                case MemberAccess m:
                    Expr(m.Object);
                    Seen.Add(m.Member);
                    break;
                case IndexExpr ix:
                    Expr(ix.Object);
                    Expr(ix.Index);
                    break;
                case BinaryExpr b:
                    Expr(b.Left);
                    Expr(b.Right);
                    break;
                case ChainCompare ch:
                    foreach (var operand in ch.Operands)
                        Expr(operand);
                    break;
                case ConditionalExpr ce:
                    Expr(ce.Condition);
                    Expr(ce.WhenTrue);
                    Expr(ce.WhenFalse);
                    break;
                case UnaryExpr u:
                    Expr(u.Operand);
                    break;
                case LambdaExpr lam:
                    if (lam.Param.Pattern is null)
                        Define(lam.Param.Name, false);
                    else
                        Pattern(lam.Param.Pattern, false);
                    Expr(lam.Param.Type);
                    Block(lam.Body, false, false);
                    break;
                case PipeExpr pp:
                    Expr(pp.Left);
                    Expr(pp.Right);
                    break;
                case ListLiteral l:
                    foreach (var item in l.Elements)
                        Expr(item);
                    break;
                case RangeExpr r:
                    Expr(r.Lo);
                    Expr(r.Hi);
                    break;
                case SetLiteral st:
                    foreach (var item in st.Elements)
                        Expr(item);
                    break;
                case DictLiteral d:
                    foreach (var entry in d.Entries)
                    {
                        Expr(entry.Key);
                        Expr(entry.Value);
                    }
                    break;
                case ContainerConvert cc:
                    Expr(cc.Object);
                    break;
                case Comprehension cp:
                    Expr(cp.Value);
                    Expr(cp.DictValue);
                    foreach (var clause in cp.Clauses)
                    {
                        if (clause is CompFor f)
                        {
                            Pattern(f.Pattern, false);
                            Expr(f.Source);
                        }
                        else if (clause is CompIf i)
                        {
                            Expr(i.Cond);
                        }
                    }
                    break;
                case SlotExpr sl:
                    Expr(sl.Path);
                    break;
                case BlockExpr b:
                    Block(b, false, false);
                    break;
                case ExpandExpr ee:
                    Expr(ee.Target);
                    Expr(ee.Body);
                    break;
                case DoExpr dd:
                    foreach (var st in dd.Statements)
                        Statement(st, false, false);
                    break;
            }
        }

        private void Block(BlockExpr b, bool api, bool module)
        {
            foreach (var st in b.Statements)
                Statement(st, api, module);
        }

        private void Pattern(Pattern? p, bool memberEntry)
        {
            switch (p)
            {
                case null:
                    break;
                case NamePattern n:
                    if (memberEntry)
                    {
                        var binding = n.Member ?? n.Name;
                        if (binding.Length > 0 && binding != "_") Defined.Add(binding);
                        Seen.Add(binding);
                    }
                    else
                    {
                        Define(n.Name, false);
                    }
                    if (n.Sub is not null) Pattern(n.Sub, false);
                    if (n.Guard is not null) Expr(n.Guard);
                    break;
                case RestPattern r:
                    Define(r.Name, false);
                    break;
                case LiteralPattern l:
                    Expr(l.Value);
                    Expr(l.Domain);
                    break;
                case DictPattern dp:
                    foreach (var entry in dp.Entries)
                    {
                        Expr(entry.Key);
                        Pattern(entry.Sub, false);
                    }
                    break;
                case PlacePattern pp:
                    Expr(pp.Place);
                    break;
                case ListPattern lp:
                    foreach (var part in lp.Parts)
                        Pattern(part, false);
                    break;
                case MemberPattern mp:
                    foreach (var name in mp.Names)
                        Pattern(name, true);
                    break;
                case WholePattern w:
                    Pattern(w.Inner, false);
                    break;
                case SkipPattern:
                    break;
            }
            if (p is null) return;
            Expr(p.Type);
            Expr(p.Guard);
            Expr(p.When);
        }
    }

    private sealed class Rewriter(Dictionary<string, string> map)
    {
        public string Rewrite(string source)
        {
            var edits = new List<(int Start, int Length, string Text)>();
            Process(source, 0, edits);
            if (edits.Count == 0) return source;
            edits.Sort((a, b) => a.Start.CompareTo(b.Start));
            var sb = new StringBuilder(source.Length + 16);
            var at = 0;
            foreach (var edit in edits)
            {
                if (edit.Start < at) continue;
                sb.Append(source, at, edit.Start - at);
                sb.Append(edit.Text);
                at = edit.Start + edit.Length;
            }
            sb.Append(source, at, source.Length - at);
            return sb.ToString();
        }

        private void Process(string text, int baseOffset, List<(int Start, int Length, string Text)> edits)
        {
            var tokens = new Lexer(text, null).Tokenize();
            var lineStarts = LineStarts(text);
            foreach (var token in tokens)
            {
                if (token.Type == TokenType.Identifier && map.TryGetValue(token.Lexeme, out var renamed))
                {
                    var start = baseOffset + lineStarts[token.Line - 1] + token.Column - 1;
                    edits.Add((start, token.Lexeme.Length, renamed));
                }
                if (token.Parts is null) continue;
                foreach (var part in token.Parts)
                {
                    if (!part.IsExpr) continue;
                    var start = baseOffset + lineStarts[part.Line - 1] + part.Column - 1;
                    Process(part.Text, start, edits);
                }
            }
        }

        private static int[] LineStarts(string text)
        {
            var starts = new List<int> { 0 };
            for (var i = 0; i < text.Length; i++)
                if (text[i] == '\n') starts.Add(i + 1);
            return starts.ToArray();
        }
    }
}
