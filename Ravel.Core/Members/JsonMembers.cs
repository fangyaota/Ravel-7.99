namespace Ravel.Runtime;

using System.Linq;
using Newtonsoft.Json.Linq;
using Ravel.Runtime.Values;

internal static class JsonMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(JsonMembers), ObjectMembers.Set);

    [ClassMethod("Copy")]
    private static RuntimeValue Copy(RuntimeValue self) => BuiltinClasses.CopyValue(self);

    [ClassMethod("Kind")]
    private static RuntimeValue Kind(RuntimeValue self) => new StringVal(((JsonVal)self).Token.Type switch
    {
        JTokenType.Object => "object",
        JTokenType.Array => "array",
        JTokenType.String => "string",
        JTokenType.Integer or JTokenType.Float => "number",
        JTokenType.Boolean => "bool",
        _ => "null",
    });

    [ClassMethod("IsNull")]
    private static RuntimeValue IsNull(RuntimeValue self) => new BoolVal(
        ((JsonVal)self).Token.Type is JTokenType.Null or JTokenType.Undefined);

    [ClassMethod("Get")]
    private static RuntimeValue Get(RuntimeValue self, RuntimeValue arg)
    {
        var key = BuiltinClasses.TextArg(arg, Messages.T("runtime.what.key_of", "Json.Get"));
        return ((JsonVal)self).Token is JObject o && o.TryGetValue(key, out var child)
            ? new JsonVal(child)
            : throw new RuntimeException(Messages.T("runtime.json.get_key_missing", key, BuiltinClasses.KeysOf((JsonVal)self).Count), ErrorKind.Key);
    }

    [ClassMethod("GetOr")]
    private static RuntimeValue GetOr(RuntimeValue self, RuntimeValue arg)
    {
        var key = BuiltinClasses.TextArg(arg, Messages.T("runtime.what.key_of", "Json.GetOr"));
        return FunctionVal.Direct(dflt =>
            ((JsonVal)self).Token is JObject o && o.TryGetValue(key, out var child)
                ? new JsonVal(child)
                : BuiltinClasses.JsonOf(dflt));
    }

    [ClassMethod("Slice")]
    private static RuntimeValue Slice(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is not RangeVal rng)
            throw new RuntimeException(Messages.T("runtime.shared.slice_needs_range", arg.Type), ErrorKind.Argument);

        var arr = ((JsonVal)self).Token as JArray
            ?? throw new RuntimeException(Messages.T("runtime.json.needs_kind", "Json.Slice", Messages.T("runtime.what.array"), ((JsonVal)self).Token.Type), ErrorKind.Type);
        var (from, to, reverse) = Slices.Bounds(rng, arr.Count, "Json.Slice");
        IEnumerable<JToken> items = arr.Skip(from).Take(to - from);
        if (reverse) items = items.Reverse();
        return new JsonVal(new JArray([.. items.Select(t => t.DeepClone())]));
    }

    [ClassMethod("At")]
    private static RuntimeValue At(RuntimeValue self, RuntimeValue arg)
    {
        Slices.NeedIndex(arg);

        var i = BuiltinClasses.IntArg(arg, "Json.At");
        var arr = ((JsonVal)self).Token as JArray
            ?? throw new RuntimeException(Messages.T("runtime.json.needs_kind", "Json.At", Messages.T("runtime.what.array"), ((JsonVal)self).Token.Type), ErrorKind.Type);
        if (i < 0 || i >= arr.Count)
            throw new RuntimeException(Messages.T("runtime.shared.index_out_of_range", "Json.At", Messages.T("runtime.what.index", i), arr.Count), ErrorKind.Index);
        return new JsonVal(arr[i]);
    }

    [ClassMethod("Count")]
    private static RuntimeValue Count(RuntimeValue self) => IntVal.Of(((JsonVal)self).Token switch
    {
        JObject o => o.Count,
        JArray a => a.Count,
        var t => throw new RuntimeException(Messages.T("runtime.json.count_not_applicable", t.Type), ErrorKind.Type),
    });

    [ClassMethod("Keys")]
    private static RuntimeValue Keys(RuntimeValue self) => new ListVal([
        .. BuiltinClasses.KeysOf((JsonVal)self).Select(k => (RuntimeValue)new StringVal(k))]);

    [ClassMethod("ToString")]
    private static RuntimeValue Text(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is VoidVal) return new StringVal(BuiltinClasses.WriteJson(((JsonVal)self).Token, null));
        if (arg is not IntVal n)
            throw new RuntimeException(Messages.T("runtime.json.indent_needs_int", arg.Type), ErrorKind.Argument);
        if (n.Value < 0)
            throw new RuntimeException(Messages.T("runtime.json.indent_negative", n.Value), ErrorKind.Value);
        return new StringVal(BuiltinClasses.WriteJson(((JsonVal)self).Token, n.Value));
    }

    [ClassMethod("Extract")]
    private static RuntimeValue Extract(RuntimeValue self) => BuiltinClasses.FromJson(((JsonVal)self).Token);

    [ClassMethod("Set")]
    private static RuntimeValue Assign(RuntimeValue self, RuntimeValue arg)
    {
        var key = BuiltinClasses.TextArg(arg, Messages.T("runtime.what.key_of", "Json.Set"));
        return FunctionVal.Direct(v =>
        {
            BuiltinClasses.ObjOf(self, "Set")[key] = BuiltinClasses.ToToken(v);
            return VoidVal.Instance;
        });
    }

    [ClassMethod("SetAt")]
    private static RuntimeValue SetAt(RuntimeValue self, RuntimeValue arg)
    {
        var i = BuiltinClasses.IntArg(arg, "Json.SetAt");
        return FunctionVal.Direct(v =>
        {
            BuiltinClasses.ArrOf(self, "SetAt")[BuiltinClasses.InRange(self, i, "Json.SetAt")] = BuiltinClasses.ToToken(v);
            return VoidVal.Instance;
        });
    }

    [ClassMethod("Add")]
    private static RuntimeValue Add(RuntimeValue self, RuntimeValue arg)
    {
        BuiltinClasses.ArrOf(self, "Add").Add(BuiltinClasses.ToToken(arg));
        return VoidVal.Instance;
    }

    [ClassMethod("Remove")]
    private static RuntimeValue Remove(RuntimeValue self, RuntimeValue arg)
        => new BoolVal(BuiltinClasses.ObjOf(self, "Remove").Remove(BuiltinClasses.TextArg(arg, Messages.T("runtime.what.key_of", "Json.Remove"))));

    [ClassMethod("RemoveAt")]
    private static RuntimeValue RemoveAt(RuntimeValue self, RuntimeValue arg)
    {
        var i = BuiltinClasses.IntArg(arg, "Json.RemoveAt");
        BuiltinClasses.ArrOf(self, "RemoveAt").RemoveAt(BuiltinClasses.InRange(self, i, "Json.RemoveAt"));
        return VoidVal.Instance;
    }
}
