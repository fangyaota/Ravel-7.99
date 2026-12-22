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

    private sealed class ConstComparer : IEqualityComparer<RuntimeValue>
    {
        public static readonly ConstComparer Instance = new();

        public bool Equals(RuntimeValue? x, RuntimeValue? y)
        {
            if (ReferenceEquals(x, y)) return true;
            if (x is null || y is null || x.GetType() != y.GetType()) return false;
            return (x, y) switch
            {
                (IntVal a, IntVal b) => a.Value == b.Value,
                (RealVal a, RealVal b) => BitConverter.DoubleToInt64Bits(a.Value) == BitConverter.DoubleToInt64Bits(b.Value),
                (BigIntVal a, BigIntVal b) => a.Value == b.Value,
                (StringVal a, StringVal b) => string.Equals(a.Value, b.Value, StringComparison.Ordinal),
                (CharVal a, CharVal b) => a.Value == b.Value,
                (BoolVal a, BoolVal b) => a.Value == b.Value,
                (VoidVal, VoidVal) => true,
                _ => false,
            };
        }

        public int GetHashCode(RuntimeValue obj) => obj switch
        {
            IntVal a => a.Value,
            RealVal a => BitConverter.DoubleToInt64Bits(a.Value).GetHashCode(),
            BigIntVal a => a.Value.GetHashCode(),
            StringVal a => string.GetHashCode(a.Value, StringComparison.Ordinal),
            CharVal a => a.Value,
            BoolVal a => a.Value ? 1 : 0,
            VoidVal => 0,
            _ => RuntimeHelpers.GetHashCode(obj),
        };
    }
    private static readonly object CacheLock = new();

    public static BcChunk Compile(BlockExpr block)
    {
        lock (CacheLock)
        {
            var entry = Cache.GetOrCreateValue(block);
            if (entry.Done) return entry.Chunk!;

            var chunk = CompileChunk(block);
            entry.Chunk = chunk;
            entry.Done = true;
            return chunk;
        }
    }

    private static BcChunk CompileChunk(BlockExpr block)
    {
        var builder = new Builder(block.Source);
        builder.CompileBody(block);
        return builder.BuildRoot();
    }

    private sealed class Segment
    {
        public readonly List<BcIns> Code = [];
        public readonly List<int> Lines = [];
        public readonly List<int> Cols = [];
    }

    private static int ConstKind(RuntimeValue v) => v switch
    {
        VoidVal => 0,
        BoolVal => 1,
        IntVal => 2,
        RealVal => 3,
        BigIntVal => 4,
        StringVal => 5,
        CharVal => 6,
        _ => 7,
    };

    private static int CompareConst(RuntimeValue a, RuntimeValue b)
    {
        int ka = ConstKind(a), kb = ConstKind(b);
        if (ka != kb) return ka.CompareTo(kb);
        switch (a)
        {
            case BoolVal x when b is BoolVal y: return x.Value.CompareTo(y.Value);
            case IntVal x when b is IntVal y: return x.Value.CompareTo(y.Value);
            case RealVal x when b is RealVal y:
                int r = x.Value.CompareTo(y.Value);
                return r != 0 ? r : BitConverter.DoubleToInt64Bits(x.Value).CompareTo(BitConverter.DoubleToInt64Bits(y.Value));
            case BigIntVal x when b is BigIntVal y: return x.Value.CompareTo(y.Value);
            case StringVal x when b is StringVal y: return string.CompareOrdinal(x.Value, y.Value);
            case CharVal x when b is CharVal y: return x.Value.CompareTo(y.Value);
            default: return 0;
        }
    }

    internal static void SortTables(BcChunk chunk)
    {
        if (chunk.Names.Length > 1)
        {
            var names = chunk.Names;
            var order = new int[names.Length];
            for (var i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (a, b) => string.CompareOrdinal(names[a], names[b]));
            var map = new int[names.Length];
            var sorted = new string[names.Length];
            for (var i = 0; i < order.Length; i++)
            {
                map[order[i]] = i;
                sorted[i] = names[order[i]];
            }
            var code = chunk.Code;
            for (var i = 0; i < code.Length; i++)
            {
                var ins = code[i];
                switch (ins.Op)
                {
                    case BcOp.Define:
                    case BcOp.Assign:
                    case BcOp.Load:
                    case BcOp.GetMbr:
                    case BcOp.CalMbr:
                    case BcOp.DefLam:
                    case BcOp.GetSlV:
                    case BcOp.GetSlM:
                    case BcOp.ChkMbr:
                    case BcOp.SetMbr:
                    case BcOp.SetSlV:
                    case BcOp.SetSlM:
                    case BcOp.Reject:
                        code[i] = new BcIns(ins.Op, map[ins.A], ins.B);
                        break;
                    case BcOp.AsgnOp:
                    case BcOp.BegMbr:
                        code[i] = new BcIns(ins.Op, map[ins.A], map[ins.B]);
                        break;
                }
            }
            chunk.Names = sorted;
        }
        if (chunk.Consts.Length > 1)
        {
            var consts = chunk.Consts;
            var order = new int[consts.Length];
            for (var i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (a, b) => CompareConst(consts[a], consts[b]));
            var map = new int[consts.Length];
            var sorted = new RuntimeValue[consts.Length];
            for (var i = 0; i < order.Length; i++)
            {
                map[order[i]] = i;
                sorted[i] = consts[order[i]];
            }
            var code = chunk.Code;
            for (var i = 0; i < code.Length; i++)
            {
                if (code[i].Op == BcOp.LdCst)
                    code[i] = new BcIns(BcOp.LdCst, map[code[i].A], code[i].B);
            }
            chunk.Consts = sorted;
        }
    }

    internal sealed class Builder
    {
        private readonly string? _source;
        private readonly List<(Segment Segment, Segment Owner, int CodeIndex)> _pending = [];
        private Segment _cur = new();
        private readonly List<RuntimeValue> _consts = [];
        private readonly Dictionary<RuntimeValue, int> _constIndex = new(ConstComparer.Instance);
        private readonly List<string> _names = [];
        private readonly Dictionary<string, int> _nameIndex = new(StringComparer.Ordinal);
        private readonly List<(Segment Segment, int CodeIndex, int Target)> _jumps = [];
        private Dictionary<string, bool> _flags = new(StringComparer.Ordinal);
        private Dictionary<string, object?>? _extensionState;

        public string? Source => _source;

        public bool GetFlag(string name) => _flags.TryGetValue(name, out var value) && value;

        public void SetFlag(string name, bool value) => _flags[name] = value;

        internal object? GetExtensionState(string name)
            => _extensionState is not null && _extensionState.TryGetValue(name, out var value) ? value : null;

        internal void SetExtensionState(string name, object? value)
            => (_extensionState ??= new Dictionary<string, object?>(StringComparer.Ordinal))[name] = value;

        public Builder(string? source)
        {
            _source = source;
        }

        private void CompileNestedNode(AstNode node, Segment owner, int codeIndex)
        {
            var saved = _cur;
            var savedFlags = _flags;
            _flags = new Dictionary<string, bool>(_flags);
            var seg = new Segment();
            _cur = seg;
            switch (node)
            {
                case Statement st:
                    CompileStatement(st, false);
                    break;
                case Expression ex:
                    CompileExpr(ex);
                    break;
                default:
                    EmitFail(node, Messages.T("runtime.eval.unhandled_node_kind", node.GetType().Name));
                    break;
            }
            _cur = saved;
            _flags = savedFlags;
            _pending.Add((seg, owner, codeIndex));
        }

        private void CompileNestedBlock(BlockExpr block, Segment owner, int codeIndex)
        {
            var saved = _cur;
            var seg = new Segment();
            _cur = seg;
            CompileBody(block);
            _cur = saved;
            _pending.Add((seg, owner, codeIndex));
        }

        private void CompileNestedLambda(LambdaExpr lam, Segment owner, int codeIndex)
        {
            var saved = _cur;
            var seg = new Segment();
            _cur = seg;
            CompileBody(lam.Body);
            _cur = saved;
            _pending.Add((seg, owner, codeIndex));
        }

        public void CompileBody(BlockExpr block)
        {
            var savedFlags = _flags;
            _flags = new Dictionary<string, bool>(_flags);
            try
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
            finally
            {
                _flags = savedFlags;
            }
        }

        public void CompileStatement(Statement stmt, bool hasNext)
        {
            switch (stmt)
            {
                case ExpressionStatement es:
                    CompileExpr(es.Expr);
                    if (hasNext && es.Expr is IdentifierExpr or MemberAccess)
                        Emit(BcOp.WarnFn, es.Line, es.Column);
                    break;

                case VarDefinition v:
                {
                    CompileExpr(v.Value);
                    int flags = (v.Preset ? DefineFlags.Preset : 0) | (v.Named ? DefineFlags.Named : 0);
                    if (v.Attrs != null)
                        foreach (var a in v.Attrs) flags |= DefineFlags.Of(a);
                    Emit(BcOp.Define, v.Line, v.Column, Intern(v.Name), flags);
                    break;
                }

                case Assignment a:
                    CompileExpr(a.Value);
                    Emit(BcOp.Assign, a.Line, a.Column, Intern(a.Name));
                    break;

                case SlotAssign sa:
                    CompileSlotAssign(sa);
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
                    EmitConst(NumberValue.MakeNumber(nn), nn.Line, nn.Column);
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
                    Emit(BcOp.GetMbr, ma.Line, ma.Column, Intern(ma.Member));
                    break;

                case CallExpr c:
                    if (CompilerExtensions.TryCompileCall(this, c))
                        break;
                    if (c.Function is MemberAccess callMember)
                    {
                        CompileExpr(callMember.Object);
                        CompileExpr(c.Argument);
                        Emit(BcOp.CalMbr, c.Line, c.Column, Intern(callMember.Member));
                        break;
                    }

                    CompileExpr(c.Function);
                    CompileExpr(c.Argument);
                    Emit(BcOp.Call, c.Line, c.Column);
                    break;

                case BinaryExpr b:
                    CompileBinary(b);
                    break;

                case ListLiteral l:
                    foreach (var element in l.Elements) CompileExpr(element);
                    Emit(BcOp.MkList, l.Line, l.Column, l.Elements.Count);
                    break;

                case SetLiteral s:
                    foreach (var element in s.Elements) CompileExpr(element);
                    Emit(BcOp.MkSet, s.Line, s.Column, s.Elements.Count);
                    break;

                case DictLiteral d:
                    foreach (var entry in d.Entries)
                    {
                        CompileExpr(entry.Key);
                        CompileExpr(entry.Value);
                    }
                    Emit(BcOp.MkDict, d.Line, d.Column, d.Entries.Count);
                    break;

                case RangeExpr r:
                {
                    if (r.Lo != null) CompileExpr(r.Lo);
                    if (r.Hi != null) CompileExpr(r.Hi);
                    int flags = (r.Lo != null ? BcRangeFlags.HasLo : 0)
                        | (r.Hi != null ? BcRangeFlags.HasHi : 0)
                        | (r.StartClosed ? BcRangeFlags.StartClosed : 0)
                        | (r.EndClosed ? BcRangeFlags.EndClosed : 0);
                    Emit(BcOp.MkRng, r.Line, r.Column, flags);
                    break;
                }

                case BlockExpr b:
                {
                    int codeIndex = _cur.Code.Count;
                    Emit(BcOp.MkBlk, b.Line, b.Column);
                    CompileNestedBlock(b, _cur, codeIndex);
                    break;
                }

                case LambdaExpr l:
                {
                    CompileExpr(l.Param.Type);
                    int flags = 0;
                    if (l.Param.Attrs != null)
                        foreach (var a in l.Param.Attrs) flags |= DefineFlags.Of(a);
                    Emit(BcOp.DefLam, l.Line, l.Column, Intern(l.Param.Name), flags);
                    int codeIndex = _cur.Code.Count;
                    Emit(BcOp.MkBlk, l.Line, l.Column);
                    CompileNestedLambda(l, _cur, codeIndex);
                    break;
                }

                case SlotExpr slot:
                {
                    if (slot.Path is IdentifierExpr id)
                    {
                        Emit(BcOp.GetSlV, slot.Line, slot.Column, Intern(id.Name));
                        break;
                    }

                    if (slot.Path is MemberAccess ma)
                    {
                        CompileExpr(ma.Object);
                        Emit(BcOp.GetSlM, slot.Line, slot.Column, Intern(ma.Member));
                        break;
                    }

                    EmitFail(slot, Messages.T("runtime.eval.unhandled_node_kind", "SlotExpr"));
                    break;
                }

                case DirectiveExpr d:
                {
                    var feature = CompilerExtensions.Find(d.Name);
                    if (feature is null || !feature.OnCompileDirective(new CompilerCodegenContext(this), d))
                        EmitConst(VoidVal.Instance, d.Line, d.Column);
                    break;
                }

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
                Emit(BcOp.AsgnOp, b.Line, b.Column, Intern(target2.Name), Intern(b.Op[..^1]));
                return;
            }

            if (b.Left is MemberAccess ma)
            {
                if (b.Op is "=" or ":=")
                {
                    int define = b.Op == ":=" ? 1 : 0;
                    CompileExpr(ma.Object);
                    Emit(BcOp.ChkMbr, b.Line, b.Column, Intern(ma.Member), define);
                    CompileExpr(b.Right);
                    Emit(BcOp.SetMbr, b.Line, b.Column, Intern(ma.Member), define);
                    return;
                }

                if (b.Op is "+=" or "-=" or "*=" or "/=" or "%=")
                {
                    CompileExpr(ma.Object);
                    CompileExpr(b.Right);
                    Emit(BcOp.BegMbr, b.Line, b.Column, Intern(ma.Member), Intern(b.Op[..^1]));
                    for (int i = 0; i < 3; i++)
                        Emit(BcOp.ResMbr, b.Line, b.Column);
                    return;
                }
            }

            if (Lowering.IsMemberOperator(b.Op))
            {
                CompileExpr(b.Left);
                CompileExpr(b.Right);
                Emit(BcOp.CalMbr, b.Line, b.Column, Intern(b.Op));
                return;
            }

            EmitFail(b, Messages.T("runtime.eval.unhandled_node_kind", "BinaryExpr"));
        }

        private void CompileSlotAssign(SlotAssign sa)
        {
            if (sa.Path is IdentifierExpr id)
            {
                CompileExpr(sa.Value);
                Emit(BcOp.SetSlV, sa.Line, sa.Column, Intern(id.Name), sa.Define ? 1 : 0);
                return;
            }

            if (sa.Path is MemberAccess ma)
            {
                CompileExpr(ma.Object);
                CompileExpr(sa.Value);
                Emit(BcOp.SetSlM, sa.Line, sa.Column, Intern(ma.Member), sa.Define ? 1 : 0);
                return;
            }

            EmitFail(sa, Messages.T("runtime.eval.unhandled_node_kind", "SlotAssign"));
        }

        public void CompileInlineBlock(BlockExpr block)
        {
            if (block.Statements.Count == 0)
            {
                EmitConst(VoidVal.Instance, block.Line, block.Column);
                return;
            }

            CompileBody(block);
        }

        public int EmitJump(BcOp op, int line, int column)
        {
            int index = _cur.Code.Count;
            Emit(op, line, column);
            return index;
        }

        public void JumpTo(int jumpIndex, int target)
            => _jumps.Add((_cur, jumpIndex, target));

        public int Mark() => _cur.Code.Count;

        private void EmitFail(AstNode node, string message)
            => Emit(BcOp.Reject, node.Line, node.Column, Intern(message));

        internal void EmitMakeByteCodes(AstNode node, int line, int column)
        {
            int codeIndex = _cur.Code.Count;
            Emit(BcOp.MkCode, line, column);
            CompileNestedNode(node, _cur, codeIndex);
        }

        public int InternConst(RuntimeValue value)
        {
            if (!_constIndex.TryGetValue(value, out var index))
            {
                index = _consts.Count;
                _consts.Add(value);
                _constIndex[value] = index;
            }
            return index;
        }

        public void EmitConst(RuntimeValue value, int line, int column)
            => Emit(BcOp.LdCst, line, column, InternConst(value));

        public int Intern(string name)
        {
            if (!_nameIndex.TryGetValue(name, out var index))
            {
                index = _names.Count;
                _names.Add(name);
                _nameIndex[name] = index;
            }
            return index;
        }

        public void Emit(BcOp op, int line, int column, int a = 0, int b = 0)
        {
            _cur.Code.Add(new BcIns(op, a, b));
            _cur.Lines.Add(line);
            _cur.Cols.Add(column);
        }

        public BcChunk BuildRoot()
        {
            var code = new List<BcIns>();
            var lines = new List<int>();
            var cols = new List<int>();
            void Append(Segment seg)
            {
                code.AddRange(seg.Code);
                lines.AddRange(seg.Lines);
                cols.AddRange(seg.Cols);
            }

            Append(_cur);
            int rootEnd = code.Count;
            var offsets = new Dictionary<Segment, int> { [_cur] = 0 };
            var spans = new List<(int Entry, int End)>();
            foreach (var pending in _pending)
            {
                int entry = code.Count;
                offsets[pending.Segment] = entry;
                Append(pending.Segment);
                int end = code.Count;
                spans.Add((entry, end));
            }

            for (var i = 0; i < _pending.Count; i++)
            {
                var pending = _pending[i];
                var (entry, end) = spans[i];
                int at = offsets[pending.Owner] + pending.CodeIndex;
                var existing = code[at];
                code[at] = new BcIns(existing.Op, entry - (at + 1), end - (at + 1));
            }

            foreach (var (segment, codeIndex, target) in _jumps)
            {
                int at = offsets[segment] + codeIndex;
                var existing = code[at];
                code[at] = new BcIns(existing.Op, target - (codeIndex + 1), existing.B);
            }

            var chunk = new BcChunk
            {
                Source = _source,
                RootEnd = rootEnd,
                Code = code.ToArray(),
                Lines = lines.ToArray(),
                Cols = cols.ToArray(),
                Consts = _consts.ToArray(),
                Names = _names.ToArray(),
            };
            SortTables(chunk);
            return chunk;
        }
    }
}
