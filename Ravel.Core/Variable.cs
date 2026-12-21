namespace Ravel.Runtime;

public class Variable(string name, RuntimeValue initialValue)
{
    public string Name { get; } = name;
    internal DefineSite Site { get; set; }
    internal ClassVal? DeclaredClass { get; set; }
    public RuntimeValue Value { get; private set; } = initialValue;
    private int _attrs;

    public bool HasAttr(string a) => (_attrs & DefineFlags.Of(a)) != 0;
    public void SetAttr(string a) => _attrs |= DefineFlags.Of(a);
    public IEnumerable<string> Attrs
    {
        get
        {
            foreach (var (bit, name) in DefineFlags.Attrs)
                if ((_attrs & bit) != 0) yield return name;
        }
    }

    public void Assign(RuntimeValue newValue)
    {
        CheckWritable();
        Value = newValue;
    }

    public void CheckWritable()
    {
        if (HasAttr(Attr.Readonly)) throw new RuntimeException(Messages.T("runtime.scope.assignment_to_readonly", Name), ErrorKind.Access);
    }

    public void ReplaceSlot(RuntimeValue newValue)
    {
        CheckWritable();
        Value = newValue;
    }

    public override string ToString() => Name + " = " + Value;
}
