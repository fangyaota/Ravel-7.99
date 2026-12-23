namespace Ravel;

using Ravel.Runtime;

public sealed class Lowering
{
    private string Fresh(string prefix) => TempNames.Next(prefix, _source);

    private static StringLiteral Lit(string s, AstNode at) => new(s) { Line = at.Line, Column = at.Column };

    private static Expression Concat(AstNode at, params Expression[] parts)
    {
        var e = parts[0];
        for (var i = 1; i < parts.Length; i++)
            e = new BinaryExpr(e, "+", parts[i]) { Line = at.Line, Column = at.Column };
        return e;
    }

    private static Expression TypeName(Expression type, AstNode at)
        => Call(Ident("string", at), type);

    private Expression Msg(AstNode at, string key, params Expression[] args)
        => Call(Call(Member(Ident("System", at), "GetExceptionText"), Str(key)),
                new ListLiteral([.. args]) { Line = at.Line, Column = at.Column });

    private static Expression ValueType(Expression v, AstNode at)
        => Call(Ident("string", at), Call(Ident("typeof", at), v));

    private readonly string? _source;

    private readonly List<bool> _returnUsed = [];

    private readonly List<LoopCtx> _loops = [];

    private string? _pendingLabel;

    private sealed class LoopCtx
    {
        public int Id;
        public string? Label;
        public bool BrkUsed;
        public bool ContUsed;
        public string BrkName => Label is null ? "__brk" + Id : "__brk_" + Label;
        public string ContName => "__cont" + Id;
    }

    private Lowering(string? source) => _source = source;

    public static Program Apply(Program p) => new Lowering(p.Source).Run(p);

    public static Expression Apply(Expression e, string? source = null)
    {
        var lowering = new Lowering(source);
        lowering._returnUsed.Add(false);
        try
        {
            return lowering.Lower(e);
        }
        finally
        {
            lowering._returnUsed.RemoveAt(lowering._returnUsed.Count - 1);
        }
    }

    private Program Run(Program p)
    {
        _returnUsed.Add(false);
        List<Statement> statements;
        try
        {
            statements = LowerStatements(p.Statements);
        }
        finally
        {
            _returnUsed.RemoveAt(_returnUsed.Count - 1);
        }

        return p with { Statements = statements };
    }

    private List<Statement> LowerStatements(List<Statement> rawStatements)
    {
        var statements = new List<Statement>();
        var firstReturn = -1;
        foreach (var raw in rawStatements)
        {
            var start = statements.Count;
            foreach (var expanded in Expand(raw))
                statements.Add(expanded);
            if (firstReturn < 0 && _returnUsed.Count > 0 && _returnUsed[^1])
                firstReturn = start;
        }

        if (firstReturn >= 0)
        {
            var suffix = statements.GetRange(firstReturn, statements.Count - firstReturn);
            statements.RemoveRange(firstReturn, suffix.Count);
            var at = suffix.Count > 0 ? (AstNode)suffix[0] : new VoidLiteral { Line = 1, Column = 1 };
            var call = CallCC("__return", Block(suffix, at), at);
            statements.Add(new ExpressionStatement(call) { Line = at.Line, Column = at.Column, Synthetic = true });
        }

        return statements;
    }

    private List<Statement> Stmts(List<Statement> xs) => xs.SelectMany(Expand).ToList();

    private IEnumerable<Statement> Expand(Statement s) => s switch
    {
        Destructure d => Unpack(d),

        VarDefinition { TypeAnnotation: { } want } v when !(v.Attrs?.Contains(Attr.By) ?? false)
            => Typed(v, want),
        _ => [Statement(s)],
    };

    private IEnumerable<Statement> Typed(VarDefinition v, Expression want)
    {

        if (v.IgnoreType)
        {
            var plain = v.Value is HoleExpr ? Call(Ident("default", (AstNode)v), Lower(want)) : Lower(v.Value);
            yield return v with { TypeAnnotation = null, Value = plain };
            yield break;
        }

        var value = v.Value is HoleExpr
            ? Call(Ident("default", (AstNode)v), Lower(want))
            : Checked(v, Lower(want));
        yield return v with { TypeAnnotation = null, Value = value };
    }

    private Expression Checked(VarDefinition v, Expression want)
    {
        var at = (AstNode)v;
        var p = Ident("__v", at);
        var check = new BinaryExpr(p, ":", want) { Line = at.Line, Column = at.Column };

        var body = Block([
            ExprStmt(If(Not(check, at), RejectType(p, want, at), at), at),
            ExprStmt(p, at),
        ], at);
        var lam = new LambdaExpr(new Parameter("__v", Ident("object", at)), body)
            { Line = at.Line, Column = at.Column, Sugar = true };
        return Call(lam, Lower(v.Value));
    }

    private Statement Statement(Statement s) => s switch
    {
        VarDefinition v => v with
        {
            TypeAnnotation = v.TypeAnnotation is null ? null : Lower(v.TypeAnnotation),
            Value = Lower(v.Value),
        },
        Assignment a => a with { Value = Lower(a.Value) },

        SlotAssign sa => sa with { Path = Lower(sa.Path), Value = Lower(sa.Value) },

        ExpressionStatement { Expr: BinaryExpr { Left: IndexExpr ix } b }
            when b.Op is "=" or ":=" or "+=" or "-=" or "*=" or "/=" or "%=" or "**="
            => ExprStmt(IndexWrite(ix, b.Op, b.Right), b),

        ExpressionStatement es => es with { Expr = Lower(es.Expr) },

        BindStatement b => b with { Monad = Lower(b.Monad) },

        ReturnStatement r => LowerReturn(r),

        BreakStatement b => LowerJump(b, b.LoopId, isBreak: true),

        ContinueStatement c => LowerJump(c, c.LoopId, isBreak: false),

        LabeledStatement ls => LowerLabeled(ls),

        _ => throw new NotSupportedException(Messages.T("lowering.internal_statement", s.GetType().Name)),
    };

    private Expression Lower(Expression e) => e switch
    {

        BinaryExpr { Op: "or" or "and" } b => Predicate(b),

        BinaryExpr { Op: "??" } b => Coalesce(b),

        BinaryExpr { Op: "??=" } b => CoalesceAssign(b),

        DoExpr d => Do(d),

        FStringExpr f => FString(f),

        UnaryExpr { Op: "++" or "--" } u => IncDec(u),

        BinaryExpr b when IsMemberOperator(b.Op) => MemberCall(b),

        BinaryExpr { Op: "||" or "&&" } b => ShortCircuit(b),

        BinaryExpr { Left: IndexExpr ix } b
            when b.Op is "=" or ":=" or "+=" or "-=" or "*=" or "/=" or "%=" or "**="
            => IndexWrite(ix, b.Op, b.Right),
        BinaryExpr b => b with { Left = Lower(b.Left), Right = Lower(b.Right) },
        ChainCompare cc => Chain(cc),
        ConditionalExpr cd => Conditional(cd),
        CallExpr { Argument: BlockExpr block } c when IsByteCodesCallee(c.Function) => c with
        {
            Function = Lower(c.Function),
            Argument = new StringLiteral(ByteCodesBlockText(block))
            {
                Line = block.Line,
                Column = block.Column,
            },
        },
        CallExpr
        {
            LoopId: > 0,
            Function: CallExpr { Function: IdentifierExpr { Name: "while" }, Argument: var cond } inner,
            Argument: var body,
        } outer => LowerWhile(outer, inner, cond, body),
        CallExpr
        {
            LoopId: > 0,
            Function: MemberAccess { Object: var obj, Member: "While" or "Foreach" } ma,
            Argument: var body,
        } outer => LowerMemberLoop(outer, ma, obj, body),
        CallExpr c => c with { Function = Lower(c.Function), Argument = Lower(c.Argument) },
        MemberAccess m => m with { Object = Lower(m.Object) },

        IndexExpr ix => Call(
            Member(Lower(ix.Object), ix.Index is RangeExpr ? "Slice" : "At"),
            Lower(ix.Index)),
        UnaryExpr { Op: "!" } u => Bang(Lower(u.Operand), u),

        UnaryExpr { Op: "-" or "'-" } u => PrefixCall(Lower(u.Operand), "'-", u),
        UnaryExpr { Op: "+" or "'+" } u => PrefixCall(Lower(u.Operand), "'+", u),
        UnaryExpr u => u with { Operand = Lower(u.Operand) },
        PipeExpr p => Call(Lower(p.Left), Lower(p.Right)),
        SlotExpr sl => sl with { Path = Lower(sl.Path) },

        ContainerConvert cc => Call0(Member(Lower(cc.Object), cc.Kind switch
        {
            ConvertKind.List => "ToList",
            ConvertKind.Set => "ToSet",
            _ => "ToDict",
        })),
        ListLiteral l => l with { Elements = l.Elements.Select(Lower).ToList() },
        SetLiteral s => s with { Elements = s.Elements.Select(Lower).ToList() },

        RangeExpr r => r with
        {
            Lo = r.Lo is null ? null : Lower(r.Lo),
            Hi = r.Hi is null ? null : Lower(r.Hi),
        },
        DictLiteral d => d with
        {
            Entries = d.Entries.Select(x => x with { Key = Lower(x.Key), Value = Lower(x.Value) }).ToList(),
        },
        Comprehension cp => Comp(cp),
        LambdaExpr l => Lambda(l),
        BlockExpr bl => bl with { Statements = Stmts(bl.Statements) },

        NumberLiteral or StringLiteral or CharLiteral or IdentifierExpr
            or VoidLiteral or LiteralExpr or HoleExpr or DirectiveExpr => e,

        _ => throw new NotSupportedException(Messages.T("lowering.internal_expression", e.GetType().Name)),
    };

    private static bool IsByteCodesCallee(Expression e) => e is IdentifierExpr { Name: "ByteCodes" }
        or MemberAccess { Object: IdentifierExpr { Name: "System" }, Member: "ByteCodes" };

    private static string ByteCodesBlockText(BlockExpr block)
    {
        if (block.Statements.Count == 1 && block.Statements[0] is ExpressionStatement { Expr: VoidLiteral or LiteralExpr { Value: VoidVal } })
            return "";
        return string.Join("\n", block.Statements.Select(AstPrinter.Source));
    }

    internal static bool IsMemberOperator(string op) => op is
        "+" or "-" or "*" or "/" or "%" or "**"
        or "==" or "!=" or "<" or ">" or "<=" or ">="
        or "<<" or ">>" or "<<<" or ">>>" or "&" or "|" or "^"
        or ":" or "<:" or ":>" or "->" or "===" or "!==";

    private Expression MemberCall(BinaryExpr b)
        => new CallExpr(
               new MemberAccess(Lower(b.Left), b.Op) { Line = b.Line, Column = b.Column },
               Lower(b.Right))
           { Line = b.Line, Column = b.Column };

    private LambdaExpr Predicate(BinaryExpr b)
    {
        var f = Lower(b.Left);
        var g = Lower(b.Right);
        var name = Fresh("_" + b.Op);
        var at = Ident(name, b);

        var both = b.Op == "or"
            ? Or(Call(f, at), Call(g, at), b)
            : And(Call(f, at), Call(g, at), b);
        var body = new BlockExpr([new ExpressionStatement(both) { Line = b.Line, Column = b.Column }])
            { Line = b.Line, Column = b.Column };

        return new LambdaExpr(new Parameter(name, Ident("object", b)), body)
            { Line = b.Line, Column = b.Column, Sugar = true };
    }

    private Expression Coalesce(BinaryExpr b)
        => Call(Member(Lower(b.Left), "SelfOr"), Thunk(Lower(b.Right), b));

    private Expression CoalesceAssign(BinaryExpr b)
    {
        var fallback = Thunk(Lower(b.Right), b);

        Expression Through(Expression target)
            => new BinaryExpr(target, "=", Call(Member(target, "SelfOr"), fallback))
               { Line = b.Line, Column = b.Column };

        switch (Lower(b.Left))
        {
            case IdentifierExpr id:
                return Through(id);

            case MemberAccess ma:
            {
                var recv = Fresh("_nil");
                var target = new MemberAccess(Ident(recv, b), ma.Member) { Line = b.Line, Column = b.Column };
                var lam = new LambdaExpr(new Parameter(recv, Ident("object", b)), AsBlock(Through(target), b))
                    { Line = b.Line, Column = b.Column, Sugar = true };
                return Call(lam, Lower(ma.Object));
            }

            default:

                throw Error(b, Messages.T("parse.parser.need_lvalue"));
        }
    }

    private Expression Do(DoExpr d)
    {
        var stmts = d.Statements.Select(Statement).ToList();

        Expression rest = Block([stmts[^1]], d);
        for (var i = stmts.Count - 2; i >= 0; i--)
        {
            if (stmts[i] is not BindStatement bind)
            {

                rest = Prepend(stmts[i], rest, d);
                continue;
            }

            var lam = new LambdaExpr(new Parameter(bind.Name, Ident("object", d)), AsBlock(rest, d))
                { Line = d.Line, Column = d.Column };
            rest = new CallExpr(new MemberAccess(bind.Monad, "Bind") { Line = bind.Line, Column = bind.Column },
                lam) { Line = d.Line, Column = d.Column };
        }

        return rest is BlockExpr block
            ? Call0(new LambdaExpr(new Parameter("_", Ident("void", d)), block) { Line = d.Line, Column = d.Column, Sugar = true })
            : rest;
    }

    private Expression Prepend(Statement s, Expression rest, AstNode at)
        => rest is BlockExpr b
            ? b with { Statements = [s, .. b.Statements] }
            : Block([s, new ExpressionStatement(rest) { Line = rest.Line, Column = rest.Column }], at);

    private Expression Lambda(LambdaExpr l)
    {
        _returnUsed.Add(false);
        BlockExpr body;
        try
        {
            body = l.Body with { Statements = LowerStatements(l.Body.Statements) };
        }
        finally
        {
            _returnUsed.RemoveAt(_returnUsed.Count - 1);
        }

        var param = l.Param with { Type = Ident("object", l) };
        var isBy = l.Param.Attrs?.Contains(Attr.By) ?? false;

        if (l.Param.IgnoreType)
        {
            if (l.Param.Pattern is { } ip)
            {
                var ib = new List<Statement>();
                Bind(ip, Ident(l.Param.Name, l), l.Param.Attrs, ib, outerDone: false,
                     who: AstPrinter.Describe(ip));
                body = body with { Statements = [.. ib, .. body.Statements] };
            }

            return l with { Param = param with { Type = Lower(l.Param.Type) }, Body = body };
        }

        if (l.Param.Pattern is { } unit && AstPrinter.IsUnitPattern(unit))
        {
            var u = Ident(l.Param.Name, l);
            var unitCheck = CheckParam(u, "()", unit, Ident("void", l), l);
            return l with
            {
                Param = param with { Type = Lower(l.Param.Type) },
                Body = body with { Statements = [unitCheck, .. body.Statements] },
            };
        }

        if (l.Param.Pattern is { } p)
        {

            var binds = new List<Statement>();
            Bind(p, Ident(l.Param.Name, l), l.Param.Attrs, binds, outerDone: false,
                 who: AstPrinter.Describe(p));
            body = body with { Statements = [.. binds, .. body.Statements] };
            return l with { Param = param, Body = body };
        }

        if (isBy || l.Param.Type is IdentifierExpr { Name: "object" or "void" })
            return l with { Param = param with { Type = Lower(l.Param.Type) }, Body = body };

        var fresh = Fresh("__p");
        var typeRef = Lower(l.Param.Type);
        var check = CheckParam(Ident(fresh, l), l.Param.Name, null, typeRef, l);
        var define = new VarDefinition(l.Param.Name, null, Ident(fresh, l), l.Param.Attrs)
        {
            Line = l.Line, Column = l.Column, Synthetic = true,
        };
        body = body with { Statements = [check, define, .. body.Statements] };

        var shown = new NamePattern(l.Param.Name)
        {
            Type = l.Param.Type, Line = l.Line, Column = l.Column,
        };
        return l with { Param = param with { Name = fresh, Pattern = shown }, Body = body };
    }

    private bool _assignMode;

    private List<Statement> Unpack(Destructure d)
    {
        var prevAssign = _assignMode;
        _assignMode = d.Assign;
        try
        {
            return UnpackCore(d);
        }
        finally
        {
            _assignMode = prevAssign;
        }
    }

    private List<Statement> UnpackCore(Destructure d)
    {
        var outs = new List<Statement>();
        List<string>? attrs = d.HasAttrs ? d.Attrs : null;
        var value = Lower(d.Value);
        var pattern = d.Pattern;

        var needTemp = pattern.Type is not null || value is not IdentifierExpr;
        var source = value;
        if (needTemp)
        {

            var t = Fresh("__d");
            outs.Add(Define(t, null, value, TempAttrs(attrs), d));
            source = Ident(t, d);
        }

        Bind(pattern, source, attrs, outs);
        return outs;
    }

    private Statement CheckParam(Expression value, string shownName, Pattern? pat, Expression typeRef, AstNode at)
    {
        var check = new BinaryExpr(value, ":", typeRef) { Line = at.Line, Column = at.Column };

        var msg = pat is { } p
            ? Msg(at, "lowering.param_needs", Str(AstPrinter.Describe(p)), TypeName(typeRef, at), ValueType(value, at))
            : Msg(at, "lowering.param_needs_named", Str(shownName), TypeName(typeRef, at), ValueType(value, at));
        return new ExpressionStatement(If(Not(check, at), Reject(msg, at), at))
        {
            Line = at.Line, Column = at.Column, Synthetic = true,
        };
    }

    private void Bind(Pattern p, Expression source, List<string>? attrs, List<Statement> outs,
                      bool outerDone = false, string? who = null)
    {
        var at = p;

        var eff = EffectiveAttrs(p, attrs);

        var ownType = p.Type;
        if (p.Type is { } want && !p.IgnoreType)
        {
            if (!outerDone) EmitOwnTypeCheck(want, source, at, who, outs);
            p = p with { Type = null };
        }

        if (p.When is { } when)
        {

            var msg = p is NamePattern { Name: var nm }
                ? Msg(at, "lowering.tail_condition_named", Str(nm))
                : Msg(at, "lowering.tail_condition_whole");
            outs.Add(ExprStmt(If(Not(Call(when, source), at), Reject(msg, at), at), at));
        }

        switch (p)
        {

            case SkipPattern:
                return;

            case WholePattern w:

                Bind(w.Inner, source, eff, outs, outerDone && ownType is null, who);
                return;

            case LiteralPattern lit:

                if (!outerDone && !lit.IgnoreType)
                {
                    var sameKind = new BinaryExpr(source, ":", Lower(lit.Domain))
                        { Line = at.Line, Column = at.Column };
                    var msg = who is null
                        ? Msg(at, "lowering.slot_literal", Lit(lit.Text, at), Call(Ident("string", at), source),
                              ValueType(source, at))
                        : Msg(at, "lowering.param_needs", Str(who), TypeName(Lower(lit.Domain), at), ValueType(source, at));
                    outs.Add(ExprStmt(If(Not(sameKind, at), Reject(msg, at), at), at));
                }

                if (outerDone && lit.Value is VoidLiteral) return;

                var eq = new BinaryExpr(source, "==", Lower(lit.Value))
                    { Line = at.Line, Column = at.Column };
                outs.Add(ExprStmt(If(Not(eq, at),
                    Reject(Msg(at, "lowering.slot_literal_plain", Lit(lit.Text, at), Call(Ident("string", at), source)), at), at), at));
                return;

            case NamePattern n:
                outs.Add(BindName(n.Name, source, eff, at));
                CheckGuard(n, n.Name, Ident(n.Name, at), outs);

                if (n.Sub is { } sub) Bind(sub, Ident(n.Name, at), eff, outs, who: who);
                return;

            case PlacePattern pp:
                outs.Add(BindPlace(pp.Place, source, at));
                return;

            case RestPattern r:

                var y = Fresh("_y");
                var yid = Ident(y, at);
                var drain = Call(Ident("while", at),
                    Block([ExprStmt(Call0(Member(source, "MoveNext")), at)], at));
                drain = Call(drain, Block([ExprStmt(Call(yid, Member(source, "Current")), at)], at));
                var gen = new LambdaExpr(new Parameter(y, Ident("function", at)), AsBlock(drain, at))
                    { Line = at.Line, Column = at.Column, Sugar = true };
                outs.Add(BindName(r.Name, Call(Ident("Generator", at), gen), eff, at));
                CheckGuard(r, r.Name, Ident(r.Name, at), outs);
                return;

            case MemberPattern m:
                foreach (var item in m.Names)
                {

                    var mem = item.Member ?? item.Name;

                    outs.Add(ExprStmt(If(
                        Not(Call(Member(Call0(Member(source, "Fields")), "Contains"), Str(mem)), at),
                        Reject(Msg(at, "lowering.member_missing", Str(mem)), at), at), at));
                    Bind(item, Member(source, mem), eff, outs);
                }
                return;

            case DictPattern dd:
                outs.Add(ExprStmt(If(
                    Not(new BinaryExpr(source, ":", Ident("dict", at)) { Line = at.Line, Column = at.Column }, at),
                    Reject(Msg(at, "lowering.dict_expected",
                               Call(Ident("string", at), Call(Ident("typeof", at), source))), at), at), at));
                foreach (var e in dd.Entries)
                {
                    var key = Lower(e.Key);

                    var keyable = Or(
                        Or(IsType(key, "IValue", at), IsType(key, "bool", at), at),
                        IsType(key, "void", at), at);
                    outs.Add(ExprStmt(If(Not(keyable, at),
                        Reject(Msg(at, "lowering.key_not_keyable",
                                   Call(Ident("string", at), Call(Ident("typeof", at), key))), at), at), at));

                    var missing = Msg(at, "lowering.no_such_key", Call(Ident("string", at), key));
                    outs.Add(ExprStmt(If(Not(Call(Member(source, "ContainsKey"), key), at),
                        Reject(missing, at), at), at));
                    Bind(e.Sub, Call(Member(source, "Get"), key), eff, outs);
                }
                return;

            case ListPattern l:
                BindListCursor(l, source, at, eff, outs);
                return;
        }

        throw new InvalidOperationException(Messages.T("lowering.internal_pattern", p.GetType().Name));
    }

    private void BindListCursor(ListPattern l, Expression source, AstNode at, List<string>? eff,
                                List<Statement> outs)
    {

        var notSeq = Msg(at, "lowering.seq_expected",
                         Call(Ident("string", at), Call(Ident("typeof", at), source)));
        outs.Add(ExprStmt(If(
            Not(new BinaryExpr(source, ":", Ident("IEnumerable", at)) { Line = at.Line, Column = at.Column }, at),
            Reject(notSeq, at), at), at));

        var g = Fresh("__g");
        var gid = Ident(g, at);
        outs.Add(Define(g, null, Call0(Member(source, "GetEnumerator")), TempAttrs(eff), at));

        if (l.Parts.Count == 0)
        {
            outs.Add(ExprStmt(If(Call0(Member(gid, "MoveNext")),
                Reject(Msg(at, "lowering.list_empty_expected"), at), at), at));
            return;
        }

        var k = 0;
        var rest = false;
        foreach (var part in l.Parts)
        {
            if (part is RestPattern) rest = true;
            if (part is RestPattern) { Bind(part, gid, eff, outs); continue; }

            k += 1;
            outs.Add(ExprStmt(If(
                Not(Call0(Member(gid, "MoveNext")), at),
                Reject(Msg(at, "lowering.nth_missing", Num(k.ToString(), at)), at), at), at));

            switch (part)
            {
                case SkipPattern:
                    break;
                case NamePattern n:

                    Bind(n, Member(gid, "Current"), eff, outs);
                    break;
                case PlacePattern pp:

                    outs.Add(BindPlace(pp.Place, Member(gid, "Current"), at));
                    break;
                default:
                {

                    var t = Fresh("__d");
                    outs.Add(Define(t, null, Member(gid, "Current"), TempAttrs(eff), at));
                    Bind(part, Ident(t, at), eff, outs);
                    break;
                }
            }
        }

        if (!rest)
        {
            outs.Add(ExprStmt(If(Call0(Member(gid, "MoveNext")),
                Reject(Msg(at, "lowering.list_extra", Num(l.Parts.Count.ToString(), at)), at), at), at));
        }

        return;
    }

    private void EmitOwnTypeCheck(Expression want, Expression source, AstNode at, string? who,
                                  List<Statement> outs)
    {
        var isType = new BinaryExpr(source, ":", Lower(want)) { Line = at.Line, Column = at.Column };
        var msg = who is null
            ? Msg(at, "lowering.slot_wants", TypeName(Lower(want), at), ValueType(source, at))
            : Msg(at, "lowering.param_needs", Str(who), TypeName(Lower(want), at), ValueType(source, at));

        outs.Add(new ExpressionStatement(If(Not(isType, at), Reject(msg, at), at))
        {
            Line = at.Line, Column = at.Column, Synthetic = true,
        });
    }

    private static List<string>? EffectiveAttrs(Pattern p, List<string>? attrs)
        => p.Attrs is null ? attrs
            : attrs is null ? p.Attrs
            : [.. attrs, .. p.Attrs];

    private static Expression Not(Expression operand, AstNode at) => Bang(operand, at);

    private static Expression Bang(Expression operand, AstNode at) => PrefixCall(operand, "!", at);

    private static Expression PrefixCall(Expression operand, string name, AstNode at)
        => new CallExpr(
               new MemberAccess(operand, name) { Line = at.Line, Column = at.Column },
               new VoidLiteral { Line = at.Line, Column = at.Column })
           { Line = at.Line, Column = at.Column, BareUnitArg = true };

    private void CheckGuard(Pattern p, string name, Expression bound, List<Statement> outs)
    {
        if (p.Guard is not { } guard) return;
        var at = p;
        outs.Add(ExprStmt(If(Not(guard, at),
            Reject(Msg(at, "lowering.guard_failed", Str(name)), at), at), at));
    }

    private Expression If(Expression cond, Expression then, AstNode at)
        => Call(Call(cond, AsBlock(then, at)), AsBlock(Num("0", at), at));

    private Expression RejectType(Expression value, Expression type, AstNode at)
        => Call(Ident("reject", at), Call(Call(Member(Ident("System", at), "RejectType"), value), type));

    private Expression Reject(Expression message, AstNode at)
        => Call(Ident("reject", at), Call(Ident("TypeError", at), message));

    private static StringLiteral Str(string v) => new(v);

    private static NumberLiteral Num(string v, AstNode at)
        => new(v) { Line = at.Line, Column = at.Column };

    private MemberAccess Member(Expression obj, string name)
        => new(obj, name) { Line = obj.Line, Column = obj.Column };

    private static List<string>? TempAttrs(List<string>? attrs)
    {
        if (attrs is null || !attrs.Contains(Attr.By)) return attrs;
        var rest = attrs.Where(a => a != Attr.By).ToList();

        return rest.Count > 0 ? rest : null;
    }

    private static CallExpr Call0(Expression f)
        => Call(f, new VoidLiteral { Line = f.Line, Column = f.Column });

    private Expression Comp(Comprehension c)
    {
        var stream = CompSeq(c, 0);
        return c.Kind switch
        {
            CompKind.List => Call0(Member(stream, "ToList")),
            CompKind.Set => Call0(Member(stream, "ToSet")),
            CompKind.Dict => Call0(Member(stream, "ToDict")),
            _ => stream,
        };
    }

    private Expression CompSeq(Comprehension c, int i)
    {
        var f = (CompFor)c.Clauses[i];
        var j = i + 1;

        var src = Lower(f.Source);

        Expression? cond = null;
        while (j < c.Clauses.Count && c.Clauses[j] is CompIf fi)
        {
            cond = cond is null
                ? Lower(fi.Cond)
                : And(cond, Lower(fi.Cond), fi.Cond);
            j++;
        }

        if (cond is not null)
            src = Call(Member(src, "Where"), Lam(f, cond));

        if (j < c.Clauses.Count)
            return Call(Member(src, "Bind"), Lam(f, CompSeq(c, j)));

        Expression leaf = c.Kind == CompKind.Dict && c.DictValue is not null
            ? Call(
                Call(Member(Ident("System", c), "Pair"), Lower(c.Value)),
                Lower(c.DictValue))
            : Lower(c.Value);

        return Call(Member(src, "Map"), Lam(f, leaf));
    }

    private LambdaExpr Lam(CompFor at, Expression body)
    {
        var statements = new List<Statement>
        {
            new ExpressionStatement(body) { Line = body.Line, Column = body.Column },
        };

        var plain = at.Pattern is NamePattern
        {
            Sub: null, Member: null, Type: null, Guard: null, When: null, Attrs: null,
        } np
            ? np.Name
            : null;

        if (plain is null)
        {
            var it = Fresh("__it");
            var binds = new List<Statement>();
            Bind(at.Pattern, Ident(it, at), at.Pattern.Attrs, binds, outerDone: false,
                 who: AstPrinter.Describe(at.Pattern));
            statements.InsertRange(0, binds);
            return new LambdaExpr(
                   new Parameter(it, Ident("object", at), at.Pattern),
                   new BlockExpr(statements) { Line = at.Line, Column = at.Column })
               { Line = at.Line, Column = at.Column };
        }

        return new LambdaExpr(
               new Parameter(plain, Ident("object", at)),
               new BlockExpr(statements) { Line = at.Line, Column = at.Column })
           { Line = at.Line, Column = at.Column };
    }

    private Statement BindPlace(Expression place, Expression value, AstNode at)
    {
        if (!_assignMode)
            throw Error(at, Messages.T("parse.pattern.place_requires_assignment"));

        return place switch
        {
            IndexExpr ix => ExprStmt(IndexWrite(ix, "=", value), at),

            MemberAccess ma => ExprStmt(
                new BinaryExpr(Lower(ma), "=", value) { Line = at.Line, Column = at.Column }, at),
            _ => throw Error(at, Messages.T("parse.parser.need_lvalue")),
        };
    }

    private Statement BindName(string name, Expression value, List<string>? attrs, AstNode at)
    {
        if (!_assignMode) return Define(name, null, value, attrs, at);
        if (attrs is [.., var bad])
            throw Error(at, Messages.T("parse.pattern.modifier_in_destructuring"));
        return new Assignment(name, value) { Line = at.Line, Column = at.Column };
    }

    private static Statement Define(string name, Expression? type, Expression value, List<string>? attrs, AstNode at)
        => attrs is [Attr.By] && type is null
            ? new SlotAssign(Ident(name, at), value, Define: true) { Line = at.Line, Column = at.Column }
            : new VarDefinition(name, type, value, attrs) { Line = at.Line, Column = at.Column };

    private Expression IndexWrite(IndexExpr ix, string op, Expression value)
    {

        value = Lower(value);

        var o = Fresh("__o");
        var i = Fresh("__i");
        var oid = Ident(o, ix);
        var iid = Ident(i, ix);
        var slot = Ident(Fresh("__v"), ix);

        Expression newValue = op is "=" or ":="
            ? value
            : new BinaryExpr(Call(Member(oid, "At"), iid), op[..^1], value) { Line = ix.Line, Column = ix.Column };

        var body = new List<Statement>
        {
            Define(slot.Name, null, newValue, null, ix),
            ExprStmt(Call(Call(Member(oid, "Set"), iid), slot), ix),
            ExprStmt(slot, ix),
        };

        var inner = new LambdaExpr(new Parameter(i, Ident("object", ix)), Block(body, ix))
            { Line = ix.Line, Column = ix.Column };
        var outer = new LambdaExpr(new Parameter(o, Ident("object", ix)), Block([ExprStmt(inner, ix)], ix))
            { Line = ix.Line, Column = ix.Column };
        return Call(Call(outer, Lower(ix.Object)), Lower(ix.Index));
    }

    private static Statement ExprStmt(Expression e, AstNode at)
        => new ExpressionStatement(e) { Line = at.Line, Column = at.Column };

    private Statement LowerReturn(ReturnStatement r)
    {
        if (_returnUsed.Count == 0)
            throw new NotSupportedException(Messages.T("lowering.internal_statement", nameof(ReturnStatement)));
        _returnUsed[^1] = true;
        var call = new CallExpr(Ident("__return", r), Lower(r.Value)) { Line = r.Line, Column = r.Column };
        return ExprStmt(call, r);
    }

    private Statement LowerJump(Statement s, int id, bool isBreak)
    {
        var ctx = _loops.FindLast(c => c.Id == id)
            ?? throw new NotSupportedException(Messages.T("lowering.internal_statement", s.GetType().Name));
        if (isBreak) ctx.BrkUsed = true; else ctx.ContUsed = true;
        var name = isBreak ? ctx.BrkName : ctx.ContName;
        var call = new CallExpr(Ident(name, s), new VoidLiteral { Line = s.Line, Column = s.Column })
            { Line = s.Line, Column = s.Column };
        return ExprStmt(call, s);
    }

    private Statement LowerLabeled(LabeledStatement ls)
    {
        var outer = _pendingLabel;
        _pendingLabel = ls.Label;
        List<Statement> inner;
        try
        {
            inner = Stmts([ls.Inner]);
        }
        finally
        {
            _pendingLabel = outer;
        }

        var body = Block(inner, ls);
        var call = CallCC("__brk_" + ls.Label, body, ls);
        return new ExpressionStatement(call) { Line = ls.Line, Column = ls.Column };
    }

    private LoopCtx OpenLoop(int id)
    {
        var ctx = new LoopCtx { Id = id, Label = _pendingLabel };
        if (_pendingLabel is not null) _pendingLabel = null;
        _loops.Add(ctx);
        return ctx;
    }

    private Expression LowerWhile(CallExpr outer, CallExpr inner, Expression cond, Expression body)
    {
        var ctx = OpenLoop(outer.LoopId);
        Expression condLowered;
        Expression bodyLowered;
        try
        {
            condLowered = Lower(cond);
            bodyLowered = Lower(body);
        }
        finally
        {
            _loops.RemoveAt(_loops.Count - 1);
        }

        if (ctx.ContUsed) bodyLowered = WrapLoopBody(bodyLowered, ctx.ContName, outer);
        var innerLowered = inner with { Function = Lower(inner.Function), Argument = condLowered, LoopId = 0 };
        Expression loop = outer with { Function = innerLowered, Argument = bodyLowered, LoopId = 0 };
        if (ctx.BrkUsed && ctx.Label is null) loop = CallCC(ctx.BrkName, AsBlock(loop, outer), outer);
        return loop;
    }

    private Expression LowerMemberLoop(CallExpr outer, MemberAccess ma, Expression obj, Expression body)
    {
        var objLowered = Lower(obj);
        var ctx = OpenLoop(outer.LoopId);
        Expression bodyLowered;
        try
        {
            bodyLowered = Lower(body);
        }
        finally
        {
            _loops.RemoveAt(_loops.Count - 1);
        }

        if (ctx.ContUsed) bodyLowered = WrapLoopBody(bodyLowered, ctx.ContName, outer);
        var fn = ma with { Object = objLowered };
        Expression loop = outer with { Function = fn, Argument = bodyLowered, LoopId = 0 };
        if (ctx.BrkUsed && ctx.Label is null) loop = CallCC(ctx.BrkName, AsBlock(loop, outer), outer);
        return loop;
    }

    private Expression WrapLoopBody(Expression body, string cont, AstNode at)
        => body is LambdaExpr lam
            ? lam with { Body = AsBlock(CallCC(cont, AsBlock(lam.Body, at), at), at) }
            : AsBlock(CallCC(cont, AsBlock(body, at), at), at);

    private static Expression CallCC(string name, BlockExpr body, AstNode at)
    {
        var param = new Parameter(name, Ident("object", at));
        var lam = new LambdaExpr(param, body) { Line = at.Line, Column = at.Column };
        return new CallExpr(Ident("callcc", at), lam) { Line = at.Line, Column = at.Column };
    }

    private BinaryExpr IncDec(UnaryExpr u)
        => new(Lower(u.Operand), u.Op == "++" ? "+=" : "-=",
               new NumberLiteral("1") { Line = u.Line, Column = u.Column })
        { Line = u.Line, Column = u.Column };

    private LambdaExpr Thunk(Expression e, AstNode at)
        => new(new Parameter("_", new IdentifierExpr("void") { Line = at.Line, Column = at.Column }), AsBlock(e, at))
            { Line = at.Line, Column = at.Column, Sugar = true };

    private BlockExpr AsBlock(Expression e, AstNode at)
        => e is BlockExpr b ? b : Block([new ExpressionStatement(e) { Line = e.Line, Column = e.Column }], at);

    private BlockExpr Block(List<Statement> stmts, AstNode at)
        => new(stmts) { Line = at.Line, Column = at.Column, Source = _source };

    private Expression Chain(ChainCompare c)
    {
        var names = new List<string>();
        for (var i = 0; i < c.Operands.Count; i++) names.Add(Fresh("__cm"));

        Expression Step(int i)
        {
            var raw = new BinaryExpr(Ident(names[i], c), c.Ops[i], Ident(names[i + 1], c))
                { Line = c.Line, Column = c.Column };
            var cmp = IsMemberOperator(c.Ops[i]) ? MemberCall(raw) : raw;

            var body = i + 2 == c.Operands.Count ? cmp : And(cmp, Step(i + 1), c);

            var lam = new LambdaExpr(new Parameter(names[i + 1], Ident("object", c)), AsBlock(body, c))
                { Line = c.Line, Column = c.Column, Sugar = true };

            return Call(lam, Lower(c.Operands[i + 1]));
        }

        var outer = new LambdaExpr(new Parameter(names[0], Ident("object", c)), AsBlock(Step(0), c))
            { Line = c.Line, Column = c.Column, Sugar = true };

        return Call(outer, Lower(c.Operands[0]));
    }

    private static CallExpr Call(Expression f, Expression arg)
        => new(f, arg) { Line = f.Line, Column = f.Column };

    private Expression Conditional(ConditionalExpr c)
        => Branch(Lower(c.Condition), Lower(c.WhenTrue), Lower(c.WhenFalse), c);

    private Expression Branch(Expression cond, Expression yes, Expression no, AstNode at)
        => Call(Call(cond, AsBlock(yes, at)), AsBlock(no, at));

    private Expression ShortCircuit(BinaryExpr b)
        => b.Op == "||"
            ? Or(Lower(b.Left), Lower(b.Right), b)
            : And(Lower(b.Left), Lower(b.Right), b);

    private Expression Or(Expression a, Expression b, AstNode at) => Branch(a, Ident("true", at), b, at);
    private Expression And(Expression a, Expression b, AstNode at) => Branch(a, b, Ident("false", at), at);

    private Expression IsType(Expression e, string type, AstNode at)
        => new BinaryExpr(e, ":", Ident(type, at)) { Line = at.Line, Column = at.Column };

    private Expression FString(FStringExpr f)
    {
        Expression chain = Lit("", f);
        foreach (var part in f.Parts)
        {
            Expression piece = part.Interp is { } x
                ? Call(Ident("string", (AstNode)x), x)
                : Lit(part.Text, f);
            chain = new BinaryExpr(chain, "+", piece) { Line = f.Line, Column = f.Column };
        }
        return Lower(chain);
    }

    private static IdentifierExpr Ident(string name, AstNode at)
        => new(name) { Line = at.Line, Column = at.Column };

    private SyntaxException Error(AstNode at, string message)
        => new(message, new SourceSpot(_source, at.Line, at.Column));
}
