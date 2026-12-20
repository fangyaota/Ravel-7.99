namespace Ravel.Runtime;

internal static partial class BuiltinClasses
{

    private static int Generation(ObjectVal impl)
        => impl.Scope.LookupField(GenerationMember)?.Value is IntVal g ? g.Value : 0;

    private static bool IsLiveEntry(RuntimeValue entry, out ObjectVal impl)
    {
        impl = null!;
        if (entry is not ListVal e || e.Elements.Count < 2) return false;
        if (e.Elements[0] is not ObjectVal o) return false;
        impl = o;
        return e.Elements[1] is IntVal g && g.Value == Generation(o);
    }

    private static IEnumerable<ObjectVal> LiveImplementations(IInterpreter interp)
    {
        for (var s = interp.CurrentScope; s != null; s = s.Parent)
        {
            if (s.LookupField(UseRegMember)?.Value is not ListVal reg) continue;

            for (var i = reg.Elements.Count - 1; i >= 0; i--)
                if (IsLiveEntry(reg.Elements[i], out var impl))
                    yield return impl;
        }
    }

    internal static TraitHit? TraitSlot(IInterpreter interp, RuntimeValue receiver, string name,
                                        bool allowPlain = false)
    {

        if (name == InstanceMember) return null;

        if (receiver.MemberScope.LookupField(name) != null) return null;

        foreach (var impl in LiveImplementations(interp))
        {
            if (impl.Scope.LookupField(TargetMember)?.Value is not ObjectVal target) continue;
            if (!receiver.Type.IsAssignableTo(target)) continue;

            var slot = impl.Scope.LookupField(name);
            if (slot == null) continue;

            if (slot.HasAttr(Attr.By)) return new TraitHit(impl, receiver, slot);

            if (allowPlain && ObjectVal.IsMethodName(name) && !slot.HasAttr(Attr.Unreadable))
                return new TraitHit(impl, receiver, slot);
            continue;
        }

        return null;
    }

    internal static PropertyVal Activate(IInterpreter interp, in TraitHit hit)
    {

        var prop = interp.SlotProperty(hit.Slot.Value, hit.Slot.Name, "getter/setter");

        var getterChain = CaptureOf(prop.Getter);
        var shared = getterChain != null && ReferenceEquals(getterChain, CaptureOf(prop.Setter))
            ? Activation(getterChain, hit)
            : null;

        return prop with
        {
            Getter = ActivateFn(prop.Getter, shared, hit),
            Setter = ActivateFn(prop.Setter, shared, hit),
            Var = null,
        };
    }

    internal static RuntimeValue BindPlain(in TraitHit hit)
        => hit.Slot.Value is FunctionVal f ? ActivateFn(f, null, hit) : hit.Slot.Value;

    private static FunctionVal ActivateFn(FunctionVal f, Scope? shared, in TraitHit hit)
    {
        var chain = CaptureOf(f);
        if (chain == null) return f;

        var act = shared ?? Activation(chain, hit);
        return f switch
        {
            LambdaVal lam => lam with { CaptureScope = act },
            BlockVal blk => blk with { CaptureScope = act },
            _ => f,
        };
    }

    private static Scope Activation(Scope chain, in TraitHit hit)
    {
        var act = new Scope(chain);
        act.Define(InstanceActiveMember, hit.Receiver);
        act.Define(ImplActiveMember, ImplId(hit.Impl)).SetAttr(Attr.Unreadable);
        return act;
    }

    private static Scope? CaptureOf(FunctionVal f) => f switch
    {
        LambdaVal lam => lam.CaptureScope,
        BlockVal blk => blk.CaptureScope,
        _ => null,
    };

    internal static RuntimeValue Implements(IInterpreter interp, ObjectVal cls)
    {
        var found = new List<RuntimeValue>();

        if (cls is ClassVal self && self.IsValueLike)
            found.AddRange(InterfaceClosure(IValue));

        foreach (var impl in LiveImplementations(interp))
        {
            if (impl.Scope.LookupField(TargetMember)?.Value is not ObjectVal target) continue;
            if (!cls.IsAssignableTo(target)) continue;

            foreach (var face in InterfaceClosure(impl.Type))
                if (!found.Any(x => ReferenceEquals(x, face)))
                    found.Add(face);
        }

        return new ListVal(found);
    }

    private static List<ObjectVal> InterfaceClosure(ObjectVal type)
    {
        var found = new List<ObjectVal>();
        for (var t = type; t != null; t = t.Parent)
        {
            if (t.Type.IsAssignableTo(Interface) && !found.Any(x => ReferenceEquals(x, t)))
                found.Add(t);
            if (t.Parent == t) break;
        }

        return found;
    }

    internal static RuntimeValue Implementors(IInterpreter interp, ObjectVal trait)
    {
        var found = new List<RuntimeValue>();

        if (IValue.IsAssignableTo(trait))
            foreach (var t in AllTypes)
                if (t.IsValueLike && !found.Any(x => ReferenceEquals(x, t)))
                    found.Add(t);

        foreach (var impl in LiveImplementations(interp))
        {

            if (!impl.Type.IsAssignableTo(trait)) continue;
            if (impl.Scope.LookupField(TargetMember)?.Value is not ObjectVal target) continue;
            if (found.Any(x => ReferenceEquals(x, target))) continue;
            found.Add(target);
        }

        return new ListVal(found);
    }

    internal static bool HasTrait(IInterpreter interp, ObjectVal cls, ObjectVal trait)
    {

        if (ReferenceEquals(trait, IValue)) return cls is ClassVal c && c.IsValueLike;

        if (interp.SawScopedUse) return HasTraitSlow(interp, cls, trait);

        var v = _registryVersion;
        if (interp.HasTraitMemoVersion != v)
        {
            interp.HasTraitMemo.Clear();
            interp.HasTraitMemoVersion = v;
        }

        if (interp.HasTraitMemo.TryGetValue((cls, trait), out var hit)) return hit;

        var r = HasTraitSlow(interp, cls, trait);
        interp.HasTraitMemo[(cls, trait)] = r;
        return r;
    }

    private static bool HasTraitSlow(IInterpreter interp, ObjectVal cls, ObjectVal trait)
    {
        foreach (var impl in LiveImplementations(interp))

            if (impl.Type == trait
                && impl.Scope.LookupField(TargetMember)?.Value is ObjectVal target
                && cls.IsAssignableTo(target))
                return true;

        return false;
    }

    private static int _registryVersion;

    private static void BumpRegistry() => _registryVersion++;
}

internal readonly record struct TraitHit(ObjectVal Impl, RuntimeValue Receiver, Variable Slot);
