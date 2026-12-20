namespace Ravel.Runtime;

public record ObjectVal : RuntimeValue
{
    public ClassVal ClassType { get; internal set; }

    public virtual Scope Scope => _scope ??= new Values.MemberTable(this);

    private Scope? _scope;

    public ObjectVal(ClassVal? classType, Scope? scope)
    {
        ClassType = classType!;
        _scope = scope;

        if (scope is not null) scope.MemberOf = this;
    }

    private const int MaxFields = 8;

    internal const string ParentMember = "parent";
    internal const string RequiresMember = "requires";
    internal const string BlockMember = "block";
    internal const string NameMember = "name";
    internal const string InitMember = "init";
    internal const string ThisMember = "this";
    internal const string GetterMember = "Get";
    internal const string SetterMember = "Set";

    public override ObjectVal Type => ClassType;

    public override Scope MemberScope => Scope;

    public override bool HasOwnMembers => true;

    internal virtual bool IsFrozen => false;

    internal virtual bool FrozenEquals(ObjectVal other, int depth) => ReferenceEquals(this, other);

    internal virtual int FrozenHash(int depth) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    public bool IsClass => Type.IsAssignableTo(BuiltinClasses.Type);
    public ObjectVal? Parent => Scope.LookupField(ParentMember)?.Value as ObjectVal;

    public FunctionVal? ClassBody
    {
        get => Scope.LookupField(BlockMember)?.Value as FunctionVal;
        set
        {
            if (value != null)
                Scope.DefineOrReplace(BlockMember, value).SetAttr(Attr.Readonly);
        }
    }

    internal IReadOnlyList<FunctionVal> BodyExtras { get; set; } = [];

    internal bool IsSealed;

    internal List<ObjectVal>? Requires;

    public string? Name { get; set; }

    internal virtual string DisplayName => Name is { Length: > 0 } n ? n : "class";

    internal static bool IsMethodName(string n)
        => n is not (BlockMember or ParentMember or RequiresMember or NameMember or InitMember or ThisMember);

    public bool IsAssignableTo(ObjectVal target)
    {
        return ChainOrRequires(this, target, null);

        static bool ChainOrRequires(ObjectVal from, ObjectVal target, HashSet<ObjectVal>? seen)
        {
            var chain = new HashSet<ObjectVal>(ReferenceEqualityComparer.Instance);
            for (var t = from; t != null; t = t.Parent)
            {
                if (t == target) return true;
                if (!chain.Add(t))
                    throw new RuntimeException(Messages.T("runtime.class.parent_cycle", t.DisplayName), ErrorKind.Type);
                if (t.Requires is { Count: > 0 } reqs)
                {
                    seen ??= new HashSet<ObjectVal>(ReferenceEqualityComparer.Instance);
                    if (seen.Add(t))
                        foreach (var r in reqs)
                            if (ChainOrRequires(r, target, seen))
                                return true;
                }

                if (t.Parent == t) break;
            }

            return false;
        }
    }

    public static FunctionVal BindMethod(FunctionVal methodFn, RuntimeValue self)
    {
        var bound = (FunctionVal)methodFn.Body(self);
        bound.Name = methodFn.Name;
        return bound;
    }

    public override string ToString()
        => IsClass ? DisplayName
         : BuiltinClasses.ExceptionMessage(this) is { } msg ? msg
         : InstanceText();

    private string InstanceText()
    {
        var name = ClassType.DisplayName;
        var fields = new List<string>();
        foreach (var kv in Scope.Variables)
        {

            if (kv.Value.Value.IsClosure) continue;

            if (kv.Key is ParentMember or BlockMember
                or BuiltinClasses.InstanceMember or BuiltinClasses.ImplIdMember) continue;
            if (fields.Count == MaxFields) { fields.Add("..."); break; }
            fields.Add(kv.Key + " = " + Brief(kv.Value.Value));
        }

        return fields.Count == 0 ? name + " {}" : name + " { " + string.Join(", ", fields) + " }";
    }

    private static string Brief(RuntimeValue v) => v switch
    {

        ObjectVal { IsClass: true } o => o.DisplayName,

        FunctionVal f => f.ToString(),

        ListVal l => "[" + l.Elements.Count + " items]",
        SetVal s => "{" + s.Elements.Count + " items}",
        DictVal d => "{" + d.Entries.Count + " items}",

        ObjectVal o => o.Type.DisplayName + " {...}",
        _ => v.ToString() ?? "()",
    };

    public virtual bool Equals(ObjectVal? other) => ReferenceEquals(this, other);

    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
}
