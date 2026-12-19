namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal static class ByteCodesMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(ByteCodesMembers), ObjectMembers.Set);

    [ClassProperty("Kind")]
    private static RuntimeValue Kind(RuntimeValue self) => new StringVal(((ByteCodesVal)self).Kind);

    [ClassProperty("Line")]
    private static RuntimeValue Line(RuntimeValue self) => IntVal.Of(((ByteCodesVal)self).Line);

    [ClassProperty("Column")]
    private static RuntimeValue Column(RuntimeValue self) => IntVal.Of(((ByteCodesVal)self).Column);

    [ClassMethod("Names")]
    private static RuntimeValue Names(RuntimeValue self)
    {
        var items = new List<RuntimeValue>();
        foreach (var name in ((ByteCodesVal)self).Values.Keys) items.Add(new StringVal(name));
        return new ListVal(items);
    }

    [ClassMethod("Get")]
    private static RuntimeValue Get(RuntimeValue self, RuntimeValue arg)
    {
        var name = BuiltinClasses.Arg<StringVal>(arg, "Get ", Messages.T("runtime.what.string_name"));
        var tree = (ByteCodesVal)self;
        return tree.Values.TryGetValue(name.Value, out var v)
            ? v
            : throw new RuntimeException(Messages.T("runtime.bytecodes.no_field", tree.Kind, name.Value), ErrorKind.Key);
    }

    [ClassMethod("With")]
    private static RuntimeValue With(RuntimeValue self, RuntimeValue arg)
    {
        var patch = BuiltinClasses.Arg<DictVal>(arg, "With ", Messages.T("runtime.what.type_dict"));
        var tree = (ByteCodesVal)self;
        var picks = new List<KeyValuePair<string, RuntimeValue>>();

        foreach (var kv in patch.Entries)
        {
            if (kv.Key is not StringVal key)
                throw new RuntimeException(Messages.T("runtime.bytecodes.field_needs_name", tree.Kind), ErrorKind.Key);
            picks.Add(new KeyValuePair<string, RuntimeValue>(key.Value, kv.Value));
        }

        return tree.Patch(picks);
    }

    [ClassMethod("Children")]
    private static RuntimeValue Children(RuntimeValue self)
    {
        var items = new List<RuntimeValue>();
        foreach (var kid in ((ByteCodesVal)self).Kids) items.Add(kid);
        return new ListVal(items);
    }

    [ClassProperty("Evaluate")]
    private static RuntimeValue Evaluate(RuntimeValue self)
        => new ControlFunction(ControlKind.ByteCodesEval, 1, RList<RuntimeValue>.Empty.Add(self));

    [ClassMethod("Text")]
    private static RuntimeValue Text(RuntimeValue self) => new StringVal(ByteCodes.Source((ByteCodesVal)self));
}
