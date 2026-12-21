using System.Collections.Generic;
using System.Linq;

namespace Ravel.Runtime.Values;

public class VirtualScope(RuntimeValue owner, bool writable = false) : Scope
{
    protected RuntimeValue Owner { get; } = owner;

    protected bool Writable { get; } = writable;

    protected virtual ClassVal? ClassType => Owner.Type as ClassVal;

    private readonly Dictionary<string, Variable> _made = [];

    public override Variable? LookupField(string name)
    {
        if (Stored(name) is { } here) return here;
        if (_made.TryGetValue(name, out var cached)) return cached;

        if (ClassType is { } type)
        {
            if (type.Members?.Create(type, name) is { } own) { _made[name] = own; return own; }

            if (name == ObjectVal.InitMember && type.IsValueLike && type.Members?.Ctor is { } ctor)
            {
                var slot = new Variable(name, ctor);
                slot.SetAttr(Attr.Protected);
                _made[name] = slot;
                return slot;
            }

            if (ObjectMembers.Any.Create(type, name) is { } inherited)
            {
                _made[name] = inherited;
                return inherited;
            }
        }

        return null;
    }

    public override IEnumerable<string> MemberNames
    {
        get
        {
            var seen = new HashSet<string>();
            foreach (var name in StoredHere.Select(kv => kv.Key))
                if (seen.Add(name)) yield return name;

            if (ClassType is { } type)
            {
                if (type.Members is { } own)
                {
                    foreach (var name in own.Names)
                        if (seen.Add(name)) yield return name;
                    if (type.IsValueLike && own.Ctor is not null && seen.Add(ObjectVal.InitMember))
                        yield return ObjectVal.InitMember;
                }

                foreach (var name in ObjectMembers.Any.Names)
                    if (seen.Add(name)) yield return name;
            }
        }
    }

    public override IEnumerable<KeyValuePair<string, Variable>> Variables => StoredHere;

    public override Variable Define(string name, RuntimeValue initialValue, DefineSite site = default)
        => Writable
            ? base.Define(name, initialValue, site)
            : throw new RuntimeException(Messages.T("runtime.scope.value_members_write", Messages.T("runtime.scope.verb_define"), name), ErrorKind.Access);

    public override Variable DefineOrReplace(string name, RuntimeValue initialValue)
        => Writable
            ? base.DefineOrReplace(name, initialValue)
            : throw new RuntimeException(Messages.T("runtime.scope.value_members_write", Messages.T("runtime.scope.verb_replace"), name), ErrorKind.Access);

    public override void Assign(string name, RuntimeValue value)
    {
        if (!Writable)
            throw new RuntimeException(Messages.T("runtime.scope.value_members_read_only"), ErrorKind.Access);

        var slot = LookupField(name);
        if (slot is null)
            throw new RuntimeException(Messages.T("runtime.scope.assignment_to_undefined", name), ErrorKind.Name);

        slot.Assign(value);
    }
}

internal sealed class MemberTable(RuntimeValue self) : VirtualScope(self, writable: true);

internal class ValueTable(RuntimeValue value) : VirtualScope(value);

internal sealed class TypeTable(ClassVal type) : VirtualScope(type)
{
    protected override ClassVal? ClassType => type;
}
