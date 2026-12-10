namespace Ravel.Runtime;

using System.Linq;

internal static partial class BuiltinClasses
{
    internal static List<RuntimeValue> ElementsOf(RuntimeValue v, string what) => v switch
    {
        ListVal l => [.. l.Elements],
        SetVal s => [.. s.Elements],

        DictVal d => [.. d.Entries.Select(e => (RuntimeValue)new PairVal(e.Key, e.Value))],

        PairVal pr => [pr.Key, pr.Value],

        _ when v.MemberScope.LookupField("ToList")?.Value is BuiltinMethodVal m
              && m.Impl(v, VoidVal.Instance) is ListVal l => [.. l.Elements],
        _ => throw BadArg(what + " ", Messages.T("runtime.what.container_argument"), v.Type),
    };

    internal static ListVal SortByKey(IEnumerable<RuntimeValue> xs, Func<RuntimeValue, RuntimeValue> key)
    {
        var list = xs.ToList();
        if (list.Count > 0)
            foreach (var x in list)
                Less(key(x), key(list[0]));

        var cmp = Comparer<RuntimeValue>.Create((a, b) =>
            Less(key(a), key(b)) ? -1 : Less(key(b), key(a)) ? 1 : 0);
        try
        {
            return new ListVal([.. list.OrderBy(x => x, cmp)]);
        }
        catch (InvalidOperationException)
        {
            throw new RuntimeException(Messages.T("runtime.class.sort_incomparable_types"), ErrorKind.Type);
        }
    }

    internal static int IntArg(RuntimeValue a, string what)
        => a is IntVal i
            ? i.Value
            : throw BadArg(what + " ", Messages.T("runtime.what.int_param"), a.Type);

    internal static bool Less(RuntimeValue a, RuntimeValue b)
    {
        if (a.MemberScope.LookupField("<")?.Value is BuiltinMethodVal m)
            try
            {
                if (m.Impl(a, b) is BoolVal r) return r.Value;
            }
            catch (RuntimeException)
            {

            }

        throw new RuntimeException(Messages.T("runtime.operator.incomparable_types", a.Type, b.Type), ErrorKind.Type);
    }
}
