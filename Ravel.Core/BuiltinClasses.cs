namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal static partial class BuiltinClasses
{

    public static readonly ClassVal Object;

    public static readonly ClassVal Int;
    public static readonly ClassVal Real;
    public static readonly ClassVal Bool;
    public static readonly ClassVal String;
    public static readonly ClassVal Char;
    public static readonly ClassVal BigInt;
    public static readonly ClassVal Fraction;
    public static readonly ClassVal BigFraction;
    public static readonly ClassVal Range;

    public static readonly ClassVal Function;
    public static readonly ClassVal Block;
    public static readonly ClassVal Continuation;
    public static readonly ClassVal List;
    public static readonly ClassVal Set;
    public static readonly ClassVal Dict;

    public static readonly ClassVal Pair;

    public static readonly ClassVal Waitable;

    public static readonly ClassVal Void;

    public static readonly ClassVal Type;

    public static readonly ClassVal Exception;

    public static readonly ClassVal Json;

    public static readonly ClassVal ByteCodes;

    public static readonly ClassVal DotNetObject;

    public static readonly ClassVal DotNetType;
    public static readonly ClassVal Ravel;
    public static readonly ClassVal ScopeType;
    public static readonly ClassVal Property;

    public static readonly ClassVal Interface;
    public static readonly ClassVal BaseInterface;
    public static readonly ClassVal IValue;

    internal static readonly List<ClassVal> AllTypes = [];

    internal static bool Booting = true;

    private static int _builtinCount;

    static BuiltinClasses()
    {

        Object = New("Object");
        Function = New("Function");
        Int = New("Integer");
        Real = New("Real");
        Bool = New("Bool");
        String = New("String");
        Char = New("Char");
        BigInt = New("BigInt");
        Fraction = New("Fraction");
        BigFraction = New("BigFraction");
        Range = New("Range");
        Block = New("Block");
        Continuation = New("Continuation");
        List = New("List");
        Set = New("Set");
        Dict = New("Dict");
        Pair = New("Pair");
        Waitable = New("Waitable");
        Void = New("Void");
        Type = New("Type");
        Ravel = New("Ravel");
        ScopeType = New("Scope");
        Property = New("Property");
        Interface = New("Interface");
        BaseInterface = New("BaseInterface");
        IValue = New("IValue");
        Exception = New("Exception");

        foreach (var e in ErrorClasses) e.Type = New(e.Name);
        Json = New("Json");
        ByteCodes = New("ByteCodes");
        DotNetObject = New("DotNetObject");
        DotNetType = New("DotNetType");

        Link(Object, Object, Type);
        Link(Function, Object, Type);

        Link(Int, Object, Type);
        Link(Real, Object, Type);
        Link(Bool, Function, Type);
        Link(String, Object, Type);
        Link(Char, Object, Type);
        Link(BigInt, Object, Type);
        Link(Fraction, Object, Type);
        Link(BigFraction, Object, Type);
        Link(Range, Object, Type);

        Link(Block, Function, Type);
        Link(Continuation, Function, Type);
        Link(List, Object, Type);
        Link(Set, Object, Type);
        Link(Dict, Object, Type);
        Link(Pair, Object, Type);
        Link(Waitable, Object, Type);

        Link(Void, Object, Type);

        Link(Type, Function, Type);

        Link(Ravel, Object, Type);
        Link(ScopeType, Object, Type);
        Link(Property, Object, Type);
        Link(Exception, Object, Type);

        foreach (var e in ErrorClasses) Link(e.Type, Exception, Type);
        Link(Json, Object, Type);
        Link(ByteCodes, Object, Type);

        Link(DotNetObject, Object, Type);
        Link(DotNetType, Object, Type);

        Link(BaseInterface, Object, Interface);

        Link(IValue, BaseInterface, Interface);
        Link(Interface, Type, Type);

        AttachMembers();

        RegisterOperators();

        RegisterMethods();

        RegisterInitializers();

        InstallTypeInit();

        InstallInterfaceInit();

        foreach (var t in new[]
                 {
                     Object, Int, Real, Bool, String, Char, BigInt,
                     Fraction, BigFraction, Range, Function, Block, Continuation,
                     List, Set, Dict, Pair, Waitable, Void, Type, Interface, BaseInterface, IValue,
                     Ravel, Exception, Json, DotNetObject, DotNetType, ScopeType, Property,
                 })
            AllTypes.Add(t);

        foreach (var e in ErrorClasses) AllTypes.Add(e.Type);

        _builtinCount = AllTypes.Count;

        SealBuiltins();

        Booting = false;
    }

    private static void AttachMembers()
    {

        Object.Members = ObjectOperatorMembers.Set;
        Void.Members = VoidOperatorMembers.Set;
        Ravel.Members = ModuleMembers.Set;
        Int.Members = IntegerMembers.Set;

        Real.Members = RealMembers.Set;
        BigInt.Members = BigIntMembers.Set;
        Fraction.Members = FractionMembers.Set;
        BigFraction.Members = BigFractionMembers.Set;

        Function.Members = MemberSet.Combine(FunctionOperatorMembers.Set, FunctionMembers.Set);
        var function = Function.Members;
        Type.Members = MemberSet.Combine(TypeMembers.Set, function);
        Bool.Members = MemberSet.Combine(BoolMembers.Set, function);
        Block.Members = function;
        Continuation.Members = function;

        String.Members = MemberSet.Combine(StringOperatorMembers.Set, StringMembers.Set);
        Char.Members = MemberSet.Combine(CharOperatorMembers.Set, CharMembers.Set);
        Range.Members = RangeMembers.Set;
        List.Members = ListMembers.Set;
        Set.Members = SetMembers.Set;
        Dict.Members = DictMembers.Set;
        Pair.Members = PairMembers.Set;
        ScopeType.Members = ScopeMembers.Set;
        Property.Members = PropertyMembers.Set;

        Json.Members = JsonMembers.Set;
        ByteCodes.Members = ByteCodesMembers.Set;
        DotNetObject.Members = DotNetObjectMembers.Set;
        DotNetType.Members = DotNetTypeMembers.Set;

        Interface.Members = Type.Members;

        BaseInterface.Members = InterfaceMembers.Set;
        IValue.Members = InterfaceMembers.Set;
    }

    private static void SealBuiltins()
    {

        ClassVal[] values =
        [
            Int, Real, BigInt, Fraction, BigFraction, String, Char, Bool, Void, Range, Pair,
        ];
        foreach (var v in values)
        {
            v.IsValueLike = true;
            v.IsSealed = true;
        }

        foreach (var c in new[] { List, Set, Dict, Pair })
            c.IsSealed = true;

        IValue.IsSealed = true;
    }

    private static BlockVal PresetCtor(RuntimeValue caster)
    {
        var chunk = new BcChunk
        {
            Source = "<preset>",
            RootEnd = 2,
            Code = [new BcIns(BcOp.LdCst, 0), new BcIns(BcOp.Define, 0, DefineFlags.Preset | DefineFlags.Protected)],
            Lines = [1, 1],
            Cols = [1, 1],
            Consts = [caster],
            Names = [ObjectVal.InitMember],
        };
        return new BlockVal(chunk, new Scope());
    }

    internal static void SetCtor(ClassVal cls, System.Reflection.MethodInfo factory)
        => BuiltinCtor(cls, FunctionVal.Direct(arg => ClassRegistry.Call(factory, [arg])));

    internal static void BuiltinCtor(ObjectVal type, RuntimeValue caster)
        => type.ClassBody = PresetCtor(caster);

    private static BlockVal StringCtorBody()
    {
        var scope = new Scope();
        scope.Define("object", Object);
        var chunk = new BcChunk
        {
            Source = "<string-ctor>",
            RootEnd = 4,
            Code =
            [
                new BcIns(BcOp.Load, 0),
                new BcIns(BcOp.DefLam, 1, 0),
                new BcIns(BcOp.MkBlk, 1, 5),
                new BcIns(BcOp.Assign, 3),
                new BcIns(BcOp.Load, 1),
                new BcIns(BcOp.GetMbr, 2),
                new BcIns(BcOp.LdCst, 0),
                new BcIns(BcOp.Call),
            ],
            Lines = [1, 1, 1, 1, 1, 1, 1, 1],
            Cols = [9, 8, 8, 1, 17, 17, 28, 17],
            Consts = [VoidVal.Instance],
            Names = ["object", "v", "ToString", "init"],
        };
        return new BlockVal(chunk, scope);
    }

    internal static RuntimeValue BindProperty(RuntimeValue prop, RuntimeValue self)
        => prop is PropertyVal pv && (pv.Getter is ISelfBinding || pv.Setter is ISelfBinding)
            ? pv with { Getter = BoundFn(pv.Getter, self), Setter = BoundFn(pv.Setter, self) }
            : prop;

    private static FunctionVal BoundFn(FunctionVal f, RuntimeValue self)
        => f is ISelfBinding ? ObjectVal.BindMethod(f, self) : f;

    internal static Variable? ClassBySlot(RuntimeValue obj, string name)
        => obj.MemberScope.LookupField(name) is { } v && v.HasAttr(Attr.By) ? v : null;

    internal static void ClassSideMember(ObjectVal type, string name, BuiltinMethodVal impl)
    {
        impl.Name = name;
        type.Scope.DefineOrReplace(name, impl).SetAttr(Attr.Readonly);
    }

    internal static readonly BlockVal EmptyBody =
        new(new BcChunk
        {
            RootEnd = 0,
            Code = [],
            Lines = [],
            Cols = [],
            Consts = [],
            Names = [],
        }, new Scope());

    private static void InstallTypeInit()
    {

        BuiltinCtor(Type, new NativeClosure("_", Object, (scope, param) => param switch
        {
            ObjectVal { IsClass: true } parent => FunctionVal.Direct(body => Install(scope, parent, body)),
            FunctionVal => Install(scope, Object, param),
            _ => throw new RuntimeException(
                Messages.T("runtime.class.body_needs_parent_or_block", param.Type), ErrorKind.Argument),
        }));
    }

    internal static bool SealedUp(ObjectVal t) => SealedAncestor(t) != null;

    private static ObjectVal? SealedAncestor(ObjectVal t)
    {
        for (var cur = t; cur != null; cur = cur.Parent)
        {
            if (cur.IsSealed) return cur;
            if (ReferenceEquals(cur.Parent, cur)) break;
        }

        return null;
    }

    private static ClassVal Install(Scope scope, ObjectVal parent, RuntimeValue body)
    {

        if (SealedAncestor(parent) is { } seal)
            throw new RuntimeException(
                parent == seal
                    ? Messages.T("runtime.class.sealed_not_inheritable", seal.DisplayName)
                    : Messages.T("runtime.class.sealed_not_inheritable_chain", seal.DisplayName, parent.DisplayName),
                ErrorKind.Access);

        var pieces = BodyPieces(body);
        var blk = pieces[0];

        for (var t = parent; t != null; t = t.Parent)
        {
            if (t.ClassBody is { } cb && IsShared(pieces, cb))
                throw new RuntimeException(
                    Messages.T("runtime.class.code_block_attached_twice"), ErrorKind.Value);
            foreach (var extra in t.BodyExtras)
                if (IsShared(pieces, extra))
                    throw new RuntimeException(
                        Messages.T("runtime.class.code_block_attached_twice_append"), ErrorKind.Value);
            if (ReferenceEquals(t.Parent, t)) break;
        }

        if (scope.Lookup(ObjectVal.ThisMember).Value is not ClassVal self)
            throw new RuntimeException(Messages.T("runtime.class.type_is_interface"), ErrorKind.Type);

        if (parent.Type.IsAssignableTo(Interface) && !self.Type.IsAssignableTo(Interface))
            throw new RuntimeException(
                Messages.T("runtime.class.parent_must_be_class", parent.DisplayName), ErrorKind.Type);

        self.Scope.DefineOrReplace(ObjectVal.ParentMember, parent).SetAttr(Attr.Readonly);
        self.Scope.DefineOrReplace(ObjectVal.BlockMember, blk).SetAttr(Attr.Readonly);
        self.Name = "";
        self.BodyExtras = pieces.Count > 1 ? pieces[1..] : [];
        AllTypes.Add(self);

        if (parent is ClassVal parentType) self.Members = parentType.Members;

        return self;
    }

    private static bool IsShared(List<FunctionVal> pieces, FunctionVal body)
        => pieces.Any(p => ReferenceEquals(p, body));

    private static List<FunctionVal> BodyPieces(RuntimeValue body)
    {
        var pieces = new List<FunctionVal>();
        Walk(body);
        return pieces;

        void Walk(RuntimeValue v)
        {
            switch (v)
            {
                case BlockVal b:
                    pieces.Add(b);
                    break;

                case LambdaVal lam:
                    pieces.Add(lam);
                    break;
                case ComposeVal { IsPrepend: true } c when Piece(c.Block) is { } pb:
                    pieces.Add(pb);
                    Walk(c.Original);
                    break;
                case ComposeVal c when Piece(c.Block) is { } sb:
                    Walk(c.Original);
                    pieces.Add(sb);
                    break;
                default:
                    throw new RuntimeException(Messages.T("runtime.class.code_block_required"), ErrorKind.Argument);
            }
        }

        static FunctionVal? Piece(FunctionVal f) => f is BlockVal or LambdaVal ? f : null;
    }

    internal static ClassVal New(string name)
    {
        var t = new ClassVal(null, null);
        t.Name = name;
        ByName[name] = t;
        return t;
    }

    private static readonly Dictionary<string, ClassVal> ByName = [];

    internal static void AddType(ClassVal cls)
    {
        if (!AllTypes.Contains(cls)) AllTypes.Add(cls);
        if (AllTypes.Count > _builtinCount) _builtinCount = AllTypes.Count;
    }

    internal static ClassVal ClassOf(string name, string? what = null)
        => ByName.TryGetValue(name, out var t)
            ? t
            : throw new RuntimeException(Messages.T("runtime.class.no_such_builtin_class", what ?? Messages.T("runtime.class.what_type"), name), ErrorKind.Name);

    internal static ClassVal? ClassOrNull(string name)
        => ByName.TryGetValue(name, out var t) ? t : null;

    internal static void Link(ObjectVal t, ObjectVal parent, ClassVal meta)
    {
        t.ClassType = meta;
        t.Scope.DefineOrReplace(ObjectVal.ParentMember, parent).SetAttr(Attr.Readonly);
    }

    internal static void ResetUserTypes()
    {
        AllTypes.RemoveRange(_builtinCount, AllTypes.Count - _builtinCount);
        BumpRegistry();
    }

    internal static (List<ClassVal> Types, int Builtin) SnapshotAllTypes()
        => ([.. AllTypes], _builtinCount);

    internal static void RestoreAllTypes(List<ClassVal> types, int builtin)
    {
        AllTypes.Clear();
        AllTypes.AddRange(types);
        _builtinCount = builtin;
    }

    internal static List<BodyStep> CollectBodies(ObjectVal type)
    {
        var layers = new List<List<BodyStep>>();
        for (var t = type; ; t = t.Parent)
        {
            if (t == null) break;
            var body = t.ClassBody;
            if (body == null) break;
            var steps = new List<BodyStep> { new(body, body.CaptureScope, t as ClassVal) };
            foreach (var extra in t.BodyExtras) steps.Add(new(extra, body.CaptureScope, t as ClassVal));
            layers.Add(steps);
            if (t.Parent == t) break;
        }

        layers.Reverse();
        return [.. layers.SelectMany(s => s)];
    }
}

internal readonly record struct BodyStep(FunctionVal Body, Scope Lexical, ClassVal? Owner);
