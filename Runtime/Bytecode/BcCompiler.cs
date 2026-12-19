namespace Ravel.Runtime;

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

internal static class BcCompiler
{
    private sealed class BcCache
    {
        public bool Done;
        public BcChunk? Chunk;
    }

    private static readonly ConditionalWeakTable<BlockExpr, BcCache> Cache = new();
    private static readonly object CacheLock = new();

    public static BcChunk Compile(BlockExpr block)
    {
        lock (CacheLock)
        {
            var entry = Cache.GetOrCreateValue(block);
            if (entry.Done) return entry.Chunk!;

            var chunk = CompileChunk(block);
            RegisterTree(block, chunk);
            return chunk;
        }
    }

    internal static void Register(BlockExpr block, BcChunk chunk)
    {
        lock (CacheLock)
        {
            var entry = Cache.GetOrCreateValue(block);
            entry.Chunk = chunk;
            entry.Done = true;
        }
    }

    internal static void RegisterTree(BlockExpr block, BcChunk chunk)
    {
        Register(block, chunk);
        foreach (var sub in chunk.Blocks) RegisterTree(sub.Block, sub.Chunk);
        foreach (var lambda in chunk.Lambdas) RegisterTree(lambda.Node.Body, lambda.Chunk);
    }

    private static readonly ConditionalWeakTable<AstNode, BcCache> NodeCache = new();

    public static BcChunk CompileNode(AstNode node)
    {
        lock (CacheLock)
        {
            var entry = NodeCache.GetOrCreateValue(node);
            if (entry.Done) return entry.Chunk!;

            entry.Chunk = CompileNodeChunk(node);
            entry.Done = true;
            return entry.Chunk;
        }
    }

    private static BcChunk CompileNodeChunk(AstNode node)
    {
        var builder = new Builder(node is BlockExpr b ? b.Source : null);
        switch (node)
        {
            case Statement st:
                builder.CompileStatement(st, false);
                break;
            case Expression ex:
                builder.CompileExpr(ex);
                break;
            default:
                throw new RuntimeException(Messages.T("runtime.eval.unhandled_node_kind", node.GetType().Name));
        }

        return builder.Build();
    }

    private static BcChunk CompileChunk(BlockExpr block)
    {
        var builder = new Builder(block.Source);
        builder.CompileBody(block);
        return builder.Build();
    }

    private sealed class Builder
    {
        private readonly string? _source;
        private readonly List<BcIns> _code = [];
        private readonly List<int> _lines = [];
        private readonly List<int> _cols = [];
        private readonly List<RuntimeValue> _consts = [];
        private readonly List<string> _names = [];
        private readonly Dictionary<string, int> _nameIndex = new(StringComparer.Ordinal);
        private readonly List<VarDefinition> _defs = [];
        private readonly List<BcRangeInfo> _ranges = [];
        private readonly List<BcBlockInfo> _blocks = [];
        private readonly List<BcLambdaInfo> _lambdas = [];
        private readonly List<AstNode> _nodes = [];

        public Builder(string? source)
        {
            _source = source;
        }

        public void CompileBody(BlockExpr block)
        {
            var statements = block.Statements;
            for (int i = 0; i < statements.Count; i++)
            {
                var stmt = statements[i];
                bool hasNext = i < statements.Count - 1;
                CompileStatement(stmt, hasNext);
                if (hasNext)
                    Emit(BcOp.Pop, stmt.Line, stmt.Column);
            }
        }

        public void CompileStatement(Statement stmt, bool hasNext)
        {
            switch (stmt)
            {
                case ExpressionStatement es:
                    CompileExpr(es.Expr);
                    if (hasNext && es.Expr is IdentifierExpr or MemberAccess)
                        Emit(BcOp.WarnForgot, es.Line, es.Column);
                    break;

                case VarDefinition v:
                {
                    CompileExpr(v.Value);
                    int defIndex = _defs.Count;
                    _defs.Add(v);
                    Emit(BcOp.Define, v.Line, v.Column, defIndex);
                    break;
                }

                case Assignment a:
                    CompileExpr(a.Value);
                    Emit(BcOp.Assign, a.Line, a.Column, Intern(a.Name));
                    break;

                case DirectiveStatement d:
                    if (d.Name == "AutoImport" && d.Value != null)
                    {
                        CompileExpr(d.Value);
                        Emit(BcOp.SetAutoImport, d.Line, d.Column);
                    }
                    else
                    {
                        EmitConst(VoidVal.Instance, d.Line, d.Column);
                    }
                    break;

                case SlotAssign sa:
                    CompileSlotAssign(sa);
                    break;

                case ExpandStatement ex:
                    CompileExpr(ex.Target);
                    EmitMakeByteCodes(ex.Body is ExpressionStatement alone ? alone.Expr : ex.Body, ex.Line, ex.Column);
                    Emit(BcOp.Call, ex.Line, ex.Column);
                    break;

                default:
                    EmitFail(stmt, Messages.T("runtime.eval.unhandled_node_kind", stmt.GetType().Name));
                    break;
            }
        }

        public void CompileExpr(Expression expr)
        {
            switch (expr)
            {
                case NumberLiteral nn:
                    EmitConst(Interpreter.MakeNumber(nn), nn.Line, nn.Column);
                    break;

                case StringLiteral ss:
                {
                    var packed = ss.Packed ??= new StringVal(ss.Value);
                    EmitConst(packed, ss.Line, ss.Column);
                    break;
                }

                case CharLiteral cc:
                    EmitConst(new CharVal(cc.Value), cc.Line, cc.Column);
                    break;

                case VoidLiteral vl:
                    EmitConst(VoidVal.Instance, vl.Line, vl.Column);
                    break;

                case LiteralExpr le:
                    EmitConst(le.Value, le.Line, le.Column);
                    break;

                case IdentifierExpr id:
                    Emit(BcOp.Load, id.Line, id.Column, Intern(id.Name));
                    break;

                case MemberAccess ma:
                    CompileExpr(ma.Object);
                    Emit(BcOp.GetMember, ma.Line, ma.Column, Intern(ma.Member));
                    break;

                case CallExpr c:
                    CompileExpr(c.Function);
                    CompileExpr(c.Argument);
                    Emit(BcOp.Call, c.Line, c.Column);
                    break;

                case BinaryExpr b:
                    CompileBinary(b);
                    break;

                case PipeExpr p:
                    CompileExpr(p.Right);
                    CompileExpr(p.Left);
                    Emit(BcOp.Pipe, p.Line, p.Column);
                    break;

                case ListLiteral l:
                    foreach (var element in l.Elements) CompileExpr(element);
                    Emit(BcOp.MakeList, l.Line, l.Column, l.Elements.Count);
                    break;

                case SetLiteral s:
                    foreach (var element in s.Elements) CompileExpr(element);
                    Emit(BcOp.MakeSet, s.Line, s.Column, s.Elements.Count);
                    break;

                case DictLiteral d:
                    foreach (var entry in d.Entries)
                    {
                        CompileExpr(entry.Key);
                        CompileExpr(entry.Value);
                    }
                    Emit(BcOp.MakeDict, d.Line, d.Column, d.Entries.Count);
                    break;

                case RangeExpr r:
                {
                    if (r.Lo != null) CompileExpr(r.Lo);
                    if (r.Hi != null) CompileExpr(r.Hi);
                    int rangeIndex = _ranges.Count;
                    _ranges.Add(new BcRangeInfo(r.Lo != null, r.Hi != null, r.StartClosed, r.EndClosed));
                    Emit(BcOp.MakeRange, r.Line, r.Column, rangeIndex);
                    break;
                }

                case BlockExpr b:
                {
                    var child = CompileChunk(b);
                    int blockIndex = _blocks.Count;
                    _blocks.Add(new BcBlockInfo(b, child));
                    Emit(BcOp.MakeBlock, b.Line, b.Column, blockIndex);
                    break;
                }

                case LambdaExpr l:
                {
                    CompileExpr(l.Param.Type);
                    var child = CompileChunk(l.Body);
                    int lambdaIndex = _lambdas.Count;
                    _lambdas.Add(new BcLambdaInfo(l, child) { Signature = AstPrinter.Signature(l) });
                    Emit(BcOp.MakeLambda, l.Line, l.Column, lambdaIndex);
                    break;
                }

                case UnaryExpr u:
                    CompileExpr(u.Operand);
                    Emit(BcOp.UnaryThrow, u.Line, u.Column, Intern(u.Op));
                    break;

                case SlotExpr slot:
                {
                    if (slot.Path is IdentifierExpr id)
                    {
                        Emit(BcOp.SlotVar, slot.Line, slot.Column, Intern(id.Name));
                        break;
                    }

                    if (slot.Path is MemberAccess ma)
                    {
                        CompileExpr(ma.Object);
                        Emit(BcOp.SlotMember, slot.Line, slot.Column, Intern(ma.Member));
                        break;
                    }

                    EmitFail(slot, Messages.T("runtime.eval.unhandled_node_kind", "SlotExpr"));
                    break;
                }

                case ExpandExpr ee:
                    CompileExpr(ee.Target);
                    EmitMakeByteCodes(ee.Body, ee.Line, ee.Column);
                    Emit(BcOp.Call, ee.Line, ee.Column);
                    break;

                default:
                    EmitFail(expr, Messages.T("runtime.eval.unhandled_node_kind", expr.GetType().Name));
                    break;
            }
        }

        private void CompileBinary(BinaryExpr b)
        {
            if (b.Left is IdentifierExpr target && b.Op == "=")
            {
                CompileExpr(b.Right);
                Emit(BcOp.Assign, b.Line, b.Column, Intern(target.Name));
                return;
            }

            if (b.Left is IdentifierExpr && b.Op == ":=")
            {
                EmitFail(b, Messages.T("runtime.eval.definition_used_as_expression"));
                return;
            }

            if (b.Left is IdentifierExpr target2
                && OperatorSymbols.AssignOps.Contains(b.Op))
            {
                CompileExpr(b.Left);
                CompileExpr(b.Right);
                Emit(BcOp.CompoundAssign, b.Line, b.Column, Intern(target2.Name), Intern(b.Op[..^1]));
                return;
            }

            if (b.Left is MemberAccess ma)
            {
                if (b.Op is "=" or ":=")
                {
                    int define = b.Op == ":=" ? 1 : 0;
                    CompileExpr(ma.Object);
                    Emit(BcOp.MemberCheck, b.Line, b.Column, Intern(ma.Member), define);
                    CompileExpr(b.Right);
                    Emit(BcOp.SetMember, b.Line, b.Column, Intern(ma.Member), define);
                    return;
                }

                if (b.Op is "+=" or "-=" or "*=" or "/=" or "%=")
                {
                    CompileExpr(ma.Object);
                    CompileExpr(b.Right);
                    Emit(BcOp.CompoundMemberBegin, b.Line, b.Column, Intern(ma.Member), Intern(b.Op[..^1]));
                    for (int i = 0; i < 4; i++)
                        Emit(BcOp.CompoundMemberResume, b.Line, b.Column);
                    return;
                }
            }

            if (Lowering.IsMemberOperator(b.Op))
            {
                CompileExpr(b.Left);
                Emit(BcOp.GetMember, b.Line, b.Column, Intern(b.Op));
                CompileExpr(b.Right);
                Emit(BcOp.Call, b.Line, b.Column);
                return;
            }

            EmitFail(b, Messages.T("runtime.eval.unhandled_node_kind", "BinaryExpr"));
        }

        private void CompileSlotAssign(SlotAssign sa)
        {
            if (sa.Path is IdentifierExpr id)
            {
                CompileExpr(sa.Value);
                Emit(BcOp.SlotAssignVar, sa.Line, sa.Column, Intern(id.Name), sa.Define ? 1 : 0);
                return;
            }

            if (sa.Path is MemberAccess ma)
            {
                CompileExpr(ma.Object);
                CompileExpr(sa.Value);
                Emit(BcOp.SlotAssignMember, sa.Line, sa.Column, Intern(ma.Member), sa.Define ? 1 : 0);
                return;
            }

            EmitFail(sa, Messages.T("runtime.eval.unhandled_node_kind", "SlotAssign"));
        }

        private void EmitFail(AstNode node, string message)
            => Emit(BcOp.Fail, node.Line, node.Column, Intern(message));

        private void EmitMakeByteCodes(AstNode node, int line, int column)
        {
            int index = _nodes.Count;
            _nodes.Add(node);
            Emit(BcOp.MakeByteCodes, line, column, index);
        }

        private void EmitConst(RuntimeValue value, int line, int column)
        {
            int index = _consts.Count;
            _consts.Add(value);
            Emit(BcOp.Const, line, column, index);
        }

        private int Intern(string name)
        {
            if (!_nameIndex.TryGetValue(name, out var index))
            {
                index = _names.Count;
                _names.Add(name);
                _nameIndex[name] = index;
            }
            return index;
        }

        private void Emit(BcOp op, int line, int column, int a = 0, int b = 0)
        {
            _code.Add(new BcIns(op, a, b));
            _lines.Add(line);
            _cols.Add(column);
        }

        public BcChunk Build() => new()
        {
            Source = _source,
            Code = _code.ToArray(),
            Lines = _lines.ToArray(),
            Cols = _cols.ToArray(),
            Consts = _consts.ToArray(),
            Names = _names.ToArray(),
            Defs = _defs.ToArray(),
            Ranges = _ranges.ToArray(),
            Blocks = _blocks.ToArray(),
            Lambdas = _lambdas.ToArray(),
            Nodes = _nodes.ToArray(),
        };
    }
}
