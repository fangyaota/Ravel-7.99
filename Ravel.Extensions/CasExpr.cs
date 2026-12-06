namespace Ravel.Extensions;

using AngouriMath;
using Ravel.Runtime;

public record CasExprVal : RuntimeValue
{
    public Entity E { get; }

    public CasExprVal(Entity e) => E = e;

    public override ObjectVal Type => PluginKit.ClassOf("Expr", Messages.T("ext.cas.arg_symbolic_expr"));

    public override string ToString() => E.ToString();
}

[RavelModule("Cas")]
[RavelClass("Expr", Implements = "IValue")]
internal static class CasExprClass
{
    [ClassCtor]
    public static RuntimeValue New(RuntimeValue src) => CasNative.Wrap(CasNative.Parse(src, "Cas.Expr"));

    [ClassOp("+")] public static RuntimeValue Add(RuntimeValue a, RuntimeValue b)
        => CasNative.Guard(() => CasNative.Wrap(CasNative.Get(a, "+") + CasNative.Get(b, "+")));

    [ClassOp("-")] public static RuntimeValue Sub(RuntimeValue a, RuntimeValue b)
        => CasNative.Guard(() => CasNative.Wrap(CasNative.Get(a, "-") - CasNative.Get(b, "-")));

    [ClassOp("*")] public static RuntimeValue Mul(RuntimeValue a, RuntimeValue b)
        => CasNative.Guard(() => CasNative.Wrap(CasNative.Get(a, "*") * CasNative.Get(b, "*")));

    [ClassOp("/")] public static RuntimeValue Div(RuntimeValue a, RuntimeValue b)
        => CasNative.Guard(() => CasNative.Wrap(CasNative.Get(a, "/") / CasNative.Get(b, "/")));

    [ClassOp("**")] public static RuntimeValue Pow(RuntimeValue a, RuntimeValue b)
        => CasNative.Guard(() => CasNative.Wrap(MathS.Pow(CasNative.Get(a, "**"), CasNative.Get(b, "**"))));

    [ClassOp("==")] public static RuntimeValue Eq(RuntimeValue a, RuntimeValue b)
        => CasNative.Guard(() => new BoolVal(CasNative.Get(a, "==").Equals(CasNative.Get(b, "=="))));

    [ClassOp("!=")] public static RuntimeValue Ne(RuntimeValue a, RuntimeValue b)
        => CasNative.Guard(() => new BoolVal(!CasNative.Get(a, "!=").Equals(CasNative.Get(b, "!="))));

    [ClassMethod("Simplify")] public static RuntimeValue Simplify(RuntimeValue self)
        => CasNative.Simplify(self);

    [ClassMethod("Expand")] public static RuntimeValue Expand(RuntimeValue self)
        => CasNative.Expand(self);

    [ClassMethod("Factor")] public static RuntimeValue Factor(RuntimeValue self)
        => CasNative.Factor(self);

    [ClassMethod("Diff")] public static RuntimeValue Diff(RuntimeValue self, RuntimeValue v)
        => CasNative.Diff(self, v);

    [ClassMethod("DiffN")] public static RuntimeValue DiffN(RuntimeValue self, RuntimeValue v, RuntimeValue n)
        => CasNative.DiffN(self, v, n);

    [ClassMethod("Integrate")] public static RuntimeValue Integrate(RuntimeValue self, RuntimeValue v)
        => CasNative.Integrate(self, v);

    [ClassMethod("Limit")] public static RuntimeValue Limit(RuntimeValue self, RuntimeValue v, RuntimeValue at)
        => CasNative.Limit(self, v, at);

    [ClassMethod("Solve")] public static RuntimeValue Solve(RuntimeValue self, RuntimeValue v)
        => CasNative.Solve(self, v);

    [ClassMethod("Subst")] public static RuntimeValue Subst(RuntimeValue self, RuntimeValue v, RuntimeValue val)
        => CasNative.Subst(self, v, val);

    [ClassMethod("Eval")] public static RuntimeValue Eval(RuntimeValue self)
        => CasNative.Eval(self);

    [ClassMethod("Latex")] public static RuntimeValue Latex(RuntimeValue self)
        => CasNative.Latex(self);

    [ClassMethod("Text")] public static RuntimeValue Text(RuntimeValue self)
        => CasNative.Guard(() => new StringVal(CasNative.Get(self, "Text").ToString()));
}
