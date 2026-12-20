namespace Ravel.Runtime;

internal static class SysModule
{
    public static void Fill(Interpreter self, Scope scope)
    {
        Types(scope);
        Constants(scope);
        Controls(scope);
        Properties(self, scope);
        SysRegistry.Register(self, (name, fn) => Def(scope, name, BuiltinClasses.Function, fn));
    }

    private static void Def(Scope scope, string name, ObjectVal type, RuntimeValue value) => scope.Define(name, value);

    private static void DefType(Scope scope, string name, ObjectVal type) => Def(scope, name, BuiltinClasses.Type, type);

    private static void DefControl(Scope scope, string name, ControlTemplate template, int arity)
        => Def(scope, name, BuiltinClasses.Function, new ControlFunction(template, arity, RList<RuntimeValue>.Empty));

    private static void Properties(Interpreter self, Scope scope)
    {
        var getter = FunctionVal.Direct(_ => self.ReferencesPath);
        var setter = FunctionVal.Direct(v => { self.SetReferencesPath(v); return VoidVal.Instance; });
        var vr = scope.Define("ReferencesPath", new PropertyVal(getter, setter));
        vr.SetAttr(Attr.By);

        Limit(scope, "MaxRepeatChars", () => Limits.MaxRepeatChars, v => Limits.MaxRepeatChars = v);
        Limit(scope, "MaxBigBits", () => Limits.MaxBigBits, v => Limits.MaxBigBits = v);
        Limit(scope, "MaxFrozenDepth", () => Limits.MaxFrozenDepth, v => Limits.MaxFrozenDepth = v);
        Limit(scope, "MaxParseDepth", () => Limits.MaxParseDepth, v => Limits.MaxParseDepth = v);
        Limit(scope, "MaxExprDepth", () => Limits.MaxExprDepth, v => Limits.MaxExprDepth = v);
        Limit(scope, "MaxIncludeDepth", () => Limits.MaxIncludeDepth, v => Limits.MaxIncludeDepth = v);
        Limit(scope, "MaxJsonDepth", () => Limits.MaxJsonDepth, v => Limits.MaxJsonDepth = v);
    }

    private static void Limit(Scope scope, string name, Func<int> get, Action<int> set)
    {
        var getter = FunctionVal.Direct(_ => IntVal.Of(get()));
        var setter = FunctionVal.Direct(v =>
        {
            if (v is not IntVal iv)
                throw new RuntimeException(Messages.T("runtime.builtin.limit_needs_int", "System." + name, v.Type), ErrorKind.Argument);
            if (iv.Value < 1)
                throw new RuntimeException(Messages.T("runtime.builtin.limit_needs_positive", "System." + name, iv.Value), ErrorKind.Argument);
            set(iv.Value);
            return VoidVal.Instance;
        });
        var vr = scope.Define(name, new PropertyVal(getter, setter));
        vr.SetAttr(Attr.By);
    }

    private static void Types(Scope scope)
    {
        DefType(scope, "Integer", BuiltinClasses.Int);
        DefType(scope, "String", BuiltinClasses.String);
        DefType(scope, "Char", BuiltinClasses.Char);
        DefType(scope, "Bool", BuiltinClasses.Bool);
        DefType(scope, "Real", BuiltinClasses.Real);
        DefType(scope, "BigInteger", BuiltinClasses.BigInt);
        DefType(scope, "Fraction", BuiltinClasses.Fraction);
        DefType(scope, "BigFraction", BuiltinClasses.BigFraction);
        DefType(scope, "Scope", BuiltinClasses.ScopeType);
        DefType(scope, "Range", BuiltinClasses.Range);
        DefType(scope, "List", BuiltinClasses.List);
        DefType(scope, "Set", BuiltinClasses.Set);
        DefType(scope, "Dict", BuiltinClasses.Dict);
        DefType(scope, "Pair", BuiltinClasses.Pair);
        DefType(scope, "Waitable", BuiltinClasses.Waitable);
        DefType(scope, "Object", BuiltinClasses.Object);

        DefType(scope, "Ravel", BuiltinClasses.Ravel);
        DefType(scope, "ByteCodes", BuiltinClasses.ByteCodes);
        DefType(scope, "Function", BuiltinClasses.Function);
        DefType(scope, "Continuation", BuiltinClasses.Continuation);
        DefType(scope, "Void", BuiltinClasses.Void);
        DefType(scope, "Type", BuiltinClasses.Type);
        DefType(scope, "Interface", BuiltinClasses.Interface);
        DefType(scope, "IValue", BuiltinClasses.IValue);
        DefType(scope, "BaseInterface", BuiltinClasses.BaseInterface);
        DefType(scope, "Exception", BuiltinClasses.Exception);

        foreach (var e in BuiltinClasses.ErrorClasses) DefType(scope, e.Name, e.Type);
        DefType(scope, "Json", BuiltinClasses.Json);
    }

    private static void Constants(Scope scope)
    {
        Def(scope, "True", BuiltinClasses.Bool, new BoolVal(true));
        Def(scope, "False", BuiltinClasses.Bool, new BoolVal(false));

        Def(scope, "NaN", BuiltinClasses.Real, new RealVal(double.NaN));
        Def(scope, "Inf", BuiltinClasses.Real, new RealVal(double.PositiveInfinity));
    }

    private static void Controls(Scope scope)
    {

        DefControl(scope, "With", ControlTemplates.With, 2);
        DefControl(scope, "CallCC", ControlTemplates.CallCC, 1);
        DefControl(scope, "Using", ControlTemplates.Using, 1);
        DefControl(scope, "Eval", ControlTemplates.Eval, 1);
        DefControl(scope, "Export", ControlTemplates.Export, 1);

    }
}
