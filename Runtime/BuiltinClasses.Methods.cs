namespace Ravel.Runtime;

using System.Linq;

internal static partial class BuiltinClasses
{

    private static void RegisterMethods()
    {
        RegisterJsonMethods();

    }

    internal static string TextArg(RuntimeValue a, string what) => a switch
    {
        StringVal s => s.Value,
        CharVal c => c.Value.ToString(),
        _ => throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", what + " ", " string 或 char 参数", a.Type), ErrorKind.Argument),
    };

    internal static bool CanBeKey(ObjectVal t) => t is ClassVal c && c.IsValueLike;

    internal static PropertyVal DefaultProperty()
        => new(EmptyFunction(), FunctionVal.From(_ => VoidVal.Instance));

    internal static FunctionVal EmptyFunction() => FunctionVal.From(_ => VoidVal.Instance);

    private static RuntimeValue Rebind(RuntimeValue value, Scope dst) => value switch
    {
        LambdaVal lam => lam with { CaptureScope = dst },
        PropertyVal pv => pv with { Getter = RebindFn(pv.Getter, dst), Setter = RebindFn(pv.Setter, dst) },
        _ => value,
    };

    private static FunctionVal RebindFn(FunctionVal f, Scope dst) => f switch
    {
        LambdaVal lam => lam with { CaptureScope = dst },
        BlockVal blk => blk with { CaptureScope = dst },
        _ => f,
    };

    internal static RuntimeValue CopyValue(RuntimeValue v) => v switch
    {

        ListVal l => CopyTableInto(new ListVal([.. l.Elements]), l),
        SetVal s => CopyTableInto(new SetVal([.. s.Elements]), s),
        DictVal d => CopyTableInto(new DictVal(new Dictionary<RuntimeValue, RuntimeValue>(d.Entries)), d),

        JsonVal j => CopyTableInto(new JsonVal(j.Token), j),

        FunctionVal or ModuleVal or PropertyVal or ScopeVal => v,
        ObjectVal o => CopyObject(o),
        _ => v,
    };

    internal static bool HasOwnTable(RuntimeValue v)
        => v is ObjectVal and not (FunctionVal or ModuleVal or PropertyVal or ScopeVal);

    internal static ObjectVal CopyObject(ObjectVal src)
        => CopyTableInto(new ObjectVal(src.ClassType, null), src);

    private static T CopyTableInto<T>(T copy, ObjectVal src) where T : ObjectVal
    {
        var dst = copy.Scope;

        if (src.Scope.Parent is { } lexical) dst.Reparent(lexical);
        foreach (var kv in src.Scope.Variables)
        {
            var value = Rebind(kv.Value.Value, dst);

            var v = dst.DefineOrReplace(kv.Key, value);
            foreach (var a in kv.Value.Attrs) v.SetAttr(a);
        }

        dst.DefineOrReplace(ObjectVal.ThisMember, copy);
        return copy;
    }
}
