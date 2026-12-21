namespace Ravel.Runtime;

using System.Globalization;

internal sealed class DecompileException(string message) : Exception(message);

internal static class Decompiler
{
    internal static string FromFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".ravc" => FromRavc(path),
            ".ravb" => FromRavb(path),
            _ => throw new DecompileException(Messages.T("cli.decompile.unsupported", ext)),
        };
    }

    private static string FromRavc(string path)
    {
        var cache = Ravc.TryReadRaw(path)
                    ?? throw new DecompileException(Messages.T("cli.decompile.corrupt", path));
        return Print(DecompileSegment(cache.Chunk, 0, cache.Chunk.RootEnd));
    }

    private static string FromRavb(string path)
    {
        var text = File.ReadAllText(path);
        if (!Ravb.TryParse(text, out var data, out var error))
            throw new DecompileException(error);
        var chunk = new BcChunk
        {
            RootEnd = data.RootEnd,
            Code = data.Code,
            Lines = new int[data.Code.Length],
            Cols = new int[data.Code.Length],
            Consts = data.Consts,
            Names = data.Names,
        };
        return Print(DecompileSegment(chunk, 0, chunk.RootEnd));
    }

    private static string Print(List<Statement> statements)
    {
        return AstPrinter.Program(new Program(statements), verbatim: true) + "\n";
    }

    private static List<Statement> DecompileSegment(BcChunk chunk, int entry, int end)
    {
        if (entry < 0 || end < entry || end > chunk.Code.Length)
            throw new DecompileException(Messages.T("runtime.decompile.bad_op",
                entry.ToString(CultureInfo.InvariantCulture) + ".." + end.ToString(CultureInfo.InvariantCulture)));
        return new Reader(chunk, entry, end).Read();
    }

    private sealed class Reader(BcChunk chunk, int entry, int end)
    {
        private readonly List<object> _stack = [];
        private readonly List<Statement> _done = [];
        private (string Name, List<string>? Attrs)? _pending;

        public List<Statement> Read()
        {
            for (var ip = entry; ip < end; ip++) Step(chunk.Code[ip]);
            if (_pending is not null)
                throw new DecompileException(Messages.T("runtime.decompile.pending_lambda"));
            if (_stack.Count > 1)
                throw new DecompileException(Messages.T("runtime.decompile.not_expression"));
            if (_stack.Count == 1) _done.Add(ToStatement(_stack[0]));
            return _done;
        }

        private string Name(int index) => index >= 0 && index < chunk.Names.Length
            ? chunk.Names[index]
            : throw new DecompileException(Messages.T("runtime.decompile.bad_op", "#" + index));

        private void Step(BcIns ins)
        {
            switch (ins.Op)
            {
                case BcOp.LdCst:
                {
                    var value = ins.A >= 0 && ins.A < chunk.Consts.Length
                        ? chunk.Consts[ins.A]
                        : throw new DecompileException(Messages.T("runtime.decompile.bad_const", "#" + ins.A));
                    if (value is RealVal r && !double.IsFinite(r.Value))
                        throw new DecompileException(Messages.T("runtime.decompile.bad_const", "NaN"));
                    Push(new LiteralExpr(value));
                    break;
                }
                case BcOp.Load:
                    Push(new IdentifierExpr(Name(ins.A)));
                    break;
                case BcOp.Define:
                {
                    var value = PopExpr();
                    PushStmt(new VarDefinition(Name(ins.A), null, value, DecodeAttrs(ins.B),
                        (ins.B & DefineFlags.Named) != 0)
                    {
                        Preset = (ins.B & DefineFlags.Preset) != 0,
                    });
                    break;
                }
                case BcOp.Assign:
                    PushStmt(new Assignment(Name(ins.A), PopExpr()));
                    break;
                case BcOp.GetMbr:
                    Push(new MemberAccess(PopExpr(), Name(ins.A)));
                    break;
                case BcOp.SetMbr:
                {
                    var value = PopExpr();
                    var obj = PopExpr();
                    Push(new BinaryExpr(new MemberAccess(obj, Name(ins.A)), ins.B != 0 ? ":=" : "=", value));
                    break;
                }
                case BcOp.Call:
                {
                    var arg = Pop();
                    var fn = PopExpr();
                    if (arg is ExpandBody body)
                    {
                        if (body.Expression is { } expression) Push(new ExpandExpr(fn, expression));
                        else PushStmt(new ExpandStatement(fn, body.Statement!));
                    }
                    else Push(new CallExpr(fn, ExpectExpression(arg)));
                    break;
                }
                case BcOp.CalMbr:
                {
                    var arg = Pop();
                    var obj = PopExpr();
                    var fn = new MemberAccess(obj, Name(ins.A));
                    if (arg is ExpandBody body)
                    {
                        if (body.Expression is { } expression) Push(new ExpandExpr(fn, expression));
                        else PushStmt(new ExpandStatement(fn, body.Statement!));
                    }
                    else Push(new CallExpr(fn, ExpectExpression(arg)));
                    break;
                }
                case BcOp.AsgnOp:
                {
                    var right = PopExpr();
                    PopExpr();
                    Push(new BinaryExpr(new IdentifierExpr(Name(ins.A)), Name(ins.B) + "=", right));
                    break;
                }
                case BcOp.Pop:
                    _done.Add(ToStatement(Pop()));
                    break;
                case BcOp.MkList:
                    Push(new ListLiteral(PopMany(ins.A)));
                    break;
                case BcOp.MkSet:
                    Push(new SetLiteral(PopMany(ins.A)));
                    break;
                case BcOp.MkDict:
                {
                    var entries = new List<DictEntry>();
                    for (var i = 0; i < ins.A; i++)
                    {
                        var value = PopExpr();
                        entries.Add(new DictEntry(PopExpr(), value));
                    }
                    entries.Reverse();
                    Push(new DictLiteral(entries));
                    break;
                }
                case BcOp.MkRng:
                {
                    var hi = (ins.A & BcRangeFlags.HasHi) != 0 ? PopExpr() : null;
                    var lo = (ins.A & BcRangeFlags.HasLo) != 0 ? PopExpr() : null;
                    Push(new RangeExpr(lo, hi,
                        (ins.A & BcRangeFlags.StartClosed) != 0,
                        (ins.A & BcRangeFlags.EndClosed) != 0));
                    break;
                }
                case BcOp.MkBlk:
                    if (_pending is { } pending)
                    {
                        _pending = null;
                        Pop();
                        Push(new LambdaExpr(new Parameter(pending.Name, new IdentifierExpr("object")) { Attrs = pending.Attrs },
                            new BlockExpr(DecompileSegment(chunk, ins.A, ins.B))));
                    }
                    else
                    {
                        Push(new BlockExpr(DecompileSegment(chunk, ins.A, ins.B)));
                    }
                    break;
                case BcOp.DefLam:
                    _pending = (Name(ins.A), DecodeAttrs(ins.B));
                    break;
                case BcOp.SetAut:
                    PushStmt(new DirectiveStatement("AutoImport", PopExpr()));
                    break;
                case BcOp.WarnFn:
                    break;
                case BcOp.MkCode:
                {
                    var body = DecompileSegment(chunk, ins.A, ins.B);
                    if (body.Count != 1)
                        throw new DecompileException(Messages.T("runtime.decompile.expand_statement_body"));
                    Push(body[0] is ExpressionStatement es
                        ? new ExpandBody(es.Expr, null)
                        : new ExpandBody(null, body[0]));
                    break;
                }
                case BcOp.GetSlV:
                    Push(new SlotExpr(new IdentifierExpr(Name(ins.A))));
                    break;
                case BcOp.GetSlM:
                    Push(new SlotExpr(new MemberAccess(PopExpr(), Name(ins.A))));
                    break;
                case BcOp.SetSlV:
                    PushStmt(new SlotAssign(new IdentifierExpr(Name(ins.A)), PopExpr(), ins.B != 0));
                    break;
                case BcOp.SetSlM:
                {
                    var value = PopExpr();
                    var target = PopExpr();
                    PushStmt(new SlotAssign(new MemberAccess(target, Name(ins.A)), value, ins.B != 0));
                    break;
                }
                case BcOp.Reject:
                    throw new DecompileException(Messages.T("runtime.decompile.reject", Name(ins.A)));
                case BcOp.ChkMbr:
                case BcOp.ResMbr:
                    break;
                case BcOp.BegMbr:
                {
                    var right = PopExpr();
                    var obj = PopExpr();
                    Push(new BinaryExpr(new MemberAccess(obj, Name(ins.A)), Name(ins.B) + "=", right));
                    break;
                }
                default:
                    throw new DecompileException(Messages.T("runtime.decompile.bad_op", ins.Op.ToString()));
            }
        }

        private void Push(object item) => _stack.Add(item);

        private void PushStmt(Statement statement) => _stack.Add(new StatementBody(statement));

        private object Pop()
        {
            if (_stack.Count == 0)
                throw new DecompileException(Messages.T("runtime.decompile.not_expression"));
            var item = _stack[^1];
            _stack.RemoveAt(_stack.Count - 1);
            return item;
        }

        private Expression PopExpr() => ExpectExpression(Pop());

        private static Expression ExpectExpression(object item) => item as Expression
            ?? throw new DecompileException(Messages.T("runtime.decompile.not_expression"));

        private List<Expression> PopMany(int count)
        {
            var values = new List<Expression>();
            for (var i = 0; i < count; i++) values.Add(PopExpr());
            values.Reverse();
            return values;
        }

        private static Statement ToStatement(object item) => item switch
        {
            StatementBody body => body.Statement,
            ExpandBody { Expression: { } e } => new ExpressionStatement(e),
            ExpandBody { Statement: { } s } => s,
            Expression expr => new ExpressionStatement(expr),
            _ => throw new DecompileException(Messages.T("runtime.decompile.not_expression")),
        };

        private static List<string>? DecodeAttrs(int flags)
        {
            List<string>? attrs = null;
            foreach (var (bit, name) in DefineFlags.Attrs)
                if ((flags & bit) != 0) (attrs ??= []).Add(name);
            return attrs;
        }
    }

    private abstract record StackItem;

    private sealed record StatementBody(Statement Statement) : StackItem;

    private sealed record ExpandBody(Expression? Expression, Statement? Statement) : StackItem;
}
