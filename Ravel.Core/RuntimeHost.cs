namespace Ravel.Runtime;

public interface IInterpreter
{
    Scope GlobalScope { get; }
    Scope CurrentScope { get; set; }
    bool SawScopedUse { get; set; }
    int HasTraitMemoVersion { get; set; }
    Dictionary<(ObjectVal Cls, ObjectVal Trait), bool> HasTraitMemo { get; }
    bool IsUnsafe { get; }
    RuntimeValue? ActiveInstance(Scope? start, int implId);
    bool CheckFieldAccess(Variable field, RuntimeValue obj);
    FunctionVal PropertyGetter(RuntimeValue prop, string owner);
    PropertyVal SlotProperty(RuntimeValue prop, string owner, string what);
    IReadOnlyList<ModuleVal> ResolveReferences(ModuleVal mv);
}

public static class RuntimeHost
{
    [ThreadStatic] private static IInterpreter? _current;

    public static IInterpreter? Current
    {
        get => _current;
        set => _current = value;
    }
}
