namespace Ravel.Runtime;

public record ModuleVal : RuntimeValue
{
    public ModuleVal(string label, Scope moduleScope)
    {
        Label = label;
        Scope = moduleScope;
        moduleScope.MemberOf = this;
    }

    public static ModuleVal WithOwnTable(string label, Scope parent, IInterpreter owner)
    {
        var table = new Scope(parent);
        var mv = new ModuleVal(label, table) { Owner = owner };
        table.TableOf = mv;
        return mv;
    }

    public string Label { get; init; }

    public Scope Scope { get; }

    public override ObjectVal Type => BuiltinClasses.Ravel;

    public override Scope MemberScope => Scope;

    public override bool HasOwnMembers => true;

    public List<string> ReferencePaths { get; set; } = [];

    internal IInterpreter? Owner { get; set; }

    internal override string DisplayName => Label;

    public override string ToString() => $"<module {Label}>";
}
