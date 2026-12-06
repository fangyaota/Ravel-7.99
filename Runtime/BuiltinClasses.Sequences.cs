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
        _ => throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", what + " ", "一个容器（list / set / dict / 栈 / 队列 / 堆 …）", v.Type), ErrorKind.Argument),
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
            : throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", what + " ", " int 参数", a.Type), ErrorKind.Argument);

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
