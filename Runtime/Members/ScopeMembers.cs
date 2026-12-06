namespace Ravel.Runtime;

using System.Linq;
using Ravel.Runtime.Values;

internal static class ScopeMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(ScopeMembers), ObjectMembers.Set);

    [ClassMethod("Push")]
    private static RuntimeValue Push(RuntimeValue self)
    {
        var scope = ((ScopeVal)self).Inner;
        return new ScopeVal(scope.Push());
    }

    [ClassMethod("Define")]
    private static RuntimeValue Define(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is not StringVal name)
            throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", "Define ", Messages.T("runtime.what.string_name"), arg.Type), ErrorKind.Argument);
        var scope = ((ScopeVal)self).Inner;
        return FunctionVal.From(value =>
        {
            scope.Define(name.Value, value);
            return VoidVal.Instance;
        });
    }

    [ClassMethod("Lookup")]
    private static RuntimeValue Lookup(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is not StringVal name)
            throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", "Lookup ", Messages.T("runtime.what.string_name"), arg.Type), ErrorKind.Argument);
        return Wrap(((ScopeVal)self).Inner.Lookup(name.Value));
    }

    [ClassMethod("Remove")]
    private static RuntimeValue Remove(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is not StringVal name)
            throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", "Remove ", Messages.T("runtime.what.string_name"), arg.Type), ErrorKind.Argument);
        ((ScopeVal)self).Inner.RemoveHere(name.Value);
        return VoidVal.Instance;
    }

    [ClassMethod("Keys")]
    private static RuntimeValue Keys(RuntimeValue self)
        => new ListVal([.. ((ScopeVal)self).Inner.MemberNames.Select(n => (RuntimeValue)new StringVal(n))]);

    [ClassMethod("Values")]
    private static RuntimeValue Values(RuntimeValue self)
    {
        var scope = ((ScopeVal)self).Inner;
        var outv = new List<RuntimeValue>();
        foreach (var name in scope.MemberNames) outv.Add(Wrap(PropertyOf(scope, name)));
        return new ListVal(outv);
    }

    [ClassMethod("Count")]
    private static RuntimeValue Count(RuntimeValue self) => IntVal.Of(((ScopeVal)self).Inner.MemberNames.Count());

    [ClassMethod("Variables")]
    private static RuntimeValue Variables(RuntimeValue self)
    {
        var scope = ((ScopeVal)self).Inner;
        var d = new Dictionary<RuntimeValue, RuntimeValue>();
        foreach (var name in scope.MemberNames) d[new StringVal(name)] = Wrap(PropertyOf(scope, name));
        return new DictVal(d);
    }

    private static Variable PropertyOf(Scope scope, string name)
        => scope.LookupField(name) ?? throw new InvalidOperationException($"成员表列出了 '{name}',却查不到它的槽");

    private static PropertyVal Wrap(Variable vr)
        => new(
            FunctionVal.From(_ => vr.Value),
            FunctionVal.From(v =>
            {
                vr.Assign(v);
                return VoidVal.Instance;
            }),
            vr);
}
