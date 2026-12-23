namespace Ravel.Runtime;

public readonly record struct DefineSite(object? Owner, int Index);

public class Scope(Scope? parent = null)
{
    private Dictionary<string, Variable>? _vars;
    public Scope? Parent { get; private set; } = parent;

    public bool? AutoImportHere { get; set; }

    public bool AutoImportEnabled
    {
        get
        {
            for (var s = this; s != null; s = s.Parent)
                if (s.AutoImportHere is { } flag) return flag;
            return true;
        }
    }

    public void Reparent(Scope parent) => Parent = parent;

    private Variable? Find(string name)
    {
        for (var current = this; current != null; current = current.Parent)
            if (current.LookupHere(name) is { } v)
            {

                if (current != this && v.HasAttr(Attr.Local)) continue;
                return v;
            }

        return null;
    }

    protected virtual Variable? LookupHere(string name)
        => _vars is { } d && d.TryGetValue(name, out var v) ? v : null;

    internal RuntimeValue? TableOf { get; set; }

    internal FunctionVal? Caller { get; set; }

    internal string? LastTraceSource;

    internal int LastTraceLine;

    internal virtual Scope? InstanceScope => null;

    public virtual Variable Define(string name, RuntimeValue initialValue, DefineSite site = default)
    {

        if (_vars is { } had && had.TryGetValue(name, out var existing)
            && !(site.Owner != null && existing.Site == site))
            throw new RuntimeException(
                Messages.T("runtime.scope.already_defined", name));

        if (TableOf is { } owner && _vars?.ContainsKey(name) != true
            && owner.MemberScope.LookupField(name) is not null)
            throw new RuntimeException(
                Messages.T("runtime.scope.shadows_member", name, " " + owner.Type + Messages.T("runtime.scope.member_suffix")));

        if (!BuiltinClasses.Booting && _vars?.ContainsKey(name) != true)
        {
            var pinnedSlot = LookupField(name);
            if (pinnedSlot is not null && pinnedSlot.HasAttr(Attr.NoShadow))
                throw new RuntimeException(
                    Messages.T("runtime.scope.shadows_member", name, Messages.T("runtime.scope.inherited_member")), ErrorKind.Access);
        }
        var v = new Variable(name, initialValue) { Site = site };
        (_vars ??= [])[name] = v;
        return v;
    }

    public virtual Variable DefineOrReplace(string name, RuntimeValue initialValue)
    {

        if (_vars is { } had && had.TryGetValue(name, out var old) && old.HasAttr(Attr.Readonly))
            throw new RuntimeException(Messages.T("runtime.scope.readonly_redefine", name), ErrorKind.Access);
        var v = new Variable(name, initialValue);
        (_vars ??= [])[name] = v;
        return v;
    }

    public void RemoveHere(string name) => _vars?.Remove(name);

    public Variable Lookup(string name)
        => Find(name) ?? LookupField(name) ?? throw new RuntimeException(Messages.T("runtime.scope.undefined_variable", name), ErrorKind.Name);

    public Variable? TryLookup(string name) => Find(name);

    public virtual void Assign(string name, RuntimeValue value)
    {
        if (Find(name) is { } v)
        {
            v.Assign(value);
            return;
        }

        if (TableOf is { } owner && owner.MemberScope.LookupField(name) is { } inherited)
        {
            (_vars ??= [])[name] = new Variable(name, value);
            return;
        }

        throw new RuntimeException(Messages.T("runtime.scope.assignment_to_undefined", name), ErrorKind.Name);
    }

    public Scope Push() => new(this);
    public bool Contains(string name) => _vars?.ContainsKey(name) ?? false;

    protected IEnumerable<KeyValuePair<string, Variable>> StoredHere
        => _vars ?? Enumerable.Empty<KeyValuePair<string, Variable>>();

    protected void PutHere(string name, Variable v) => (_vars ??= [])[name] = v;

    public virtual IEnumerable<KeyValuePair<string, Variable>> Variables
        => _vars ?? Enumerable.Empty<KeyValuePair<string, Variable>>();

    public virtual IEnumerable<string> MemberNames
    {
        get
        {
            if (_vars is { } d)
                foreach (var name in d.Keys) yield return name;
            if (MemberOf is not { } owner) yield break;

            var seen = _vars is { } stored ? new HashSet<string>(stored.Keys) : new HashSet<string>();
            if (owner.Type is ClassVal type)
            {
                if (type.Members is { } members)
                    foreach (var name in members.Names)
                        if (seen.Add(name)) yield return name;
                foreach (var name in ObjectMembers.Any.Names)
                    if (seen.Add(name)) yield return name;
            }
        }
    }

    internal RuntimeValue? MemberOf { get; set; }

    internal Variable? OwnField(string name) => Stored(name);

    protected Variable? Stored(string name)
        => _vars is { } d && d.TryGetValue(name, out var v) ? v : null;

    public virtual Variable? LookupField(string name)
        => Stored(name) ?? (MemberOf is { } owner ? OwnerMember(owner, name) : null);

    private static Variable? OwnerMember(RuntimeValue owner, string name)
        => owner.Type is ClassVal type
            ? type.Members?.Create(type, name) ?? ObjectMembers.Any.Create(type, name)
            : null;

    public Variable? LookupVar(string name) => LookupVar(name, out _);

    public Variable? LookupVar(string name, out ObjectVal? owner)
    {
        owner = null;
        var v = TryLookup(name);
        if (v != null) return v;
        var thisVar = TryLookup(ObjectVal.ThisMember);
        if (thisVar?.Value is not ObjectVal obj) return null;
        owner = obj;
        return obj.Scope.LookupField(name);
    }
}
