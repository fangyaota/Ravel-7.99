namespace Ravel.Runtime;

using System.Linq;

internal static partial class BuiltinClasses
{

    private static void RegisterMethods()
    {
        RegisterJsonMethods();
        RegisterByteCodesMethods();

    }

    internal static bool CanBeKey(ObjectVal t) => t is ClassVal c && c.IsValueLike;

    internal static PropertyVal DefaultProperty()
        => new(EmptyFunction(), FunctionVal.Direct(_ => VoidVal.Instance));

    internal static FunctionVal EmptyFunction() => FunctionVal.Direct(_ => VoidVal.Instance);

    internal static RuntimeValue CopyValue(RuntimeValue v) => v switch
    {

        ListVal l => new ListVal([.. l.Elements]),
        SetVal s => new SetVal([.. s.Elements]),
        DictVal d => new DictVal(new Dictionary<RuntimeValue, RuntimeValue>(d.Entries)),

        JsonVal j => new JsonVal(j.Token),
        _ => v,
    };

    internal static bool HasOwnTable(RuntimeValue v)
        => v is ObjectVal and not FunctionVal;
}
