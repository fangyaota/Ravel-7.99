namespace Ravel.Runtime;

using static Ravel.Runtime.Interpreter;
using static Ravel.Runtime.SysKit;

internal static class SysCore
{
    [Sys("Property")]
    public static RuntimeValue MakeProperty(RuntimeValue g)
    {

        if (g is VoidVal) return BuiltinClasses.DefaultProperty();
        if (g is not FunctionVal gf) throw new RuntimeException(Messages.T("runtime.builtin.property_requires_getter", g.Type), ErrorKind.Argument);
        return FunctionVal.Direct(s => s is FunctionVal sf
            ? new PropertyVal(gf, sf)
            : throw new RuntimeException(Messages.T("runtime.builtin.property_requires_setter"), ErrorKind.Argument));
    }

    [Sys("Assert")]
    public static RuntimeValue Assert(RuntimeValue cond, RuntimeValue msg)
    {
        if (cond is not BoolVal b)
            throw new RuntimeException(Messages.T("runtime.builtin.assert_requires_bool", cond.Type), ErrorKind.Argument);
        if (!b.Value)
            throw new RuntimeException(msg is StringVal s ? s.Value : Messages.T("runtime.builtin.assertion_failed", Show(cond)), ErrorKind.Assert);
        return VoidVal.Instance;
    }

    [Sys("GetExceptionText")]
    public static RuntimeValue GetExceptionText(RuntimeValue key, RuntimeValue args)
    {
        var name = key is StringVal ks
            ? ks.Value
            : throw new RuntimeException(Messages.T("runtime.call.needs_argument_type",
                "GetExceptionText ", Messages.T("runtime.builtin.arg_string"), key.Type), ErrorKind.Argument);
        if (!Messages.Has(name))
            throw new RuntimeException(Messages.T("runtime.builtin.unknown_text_key", name), ErrorKind.Argument);
        var fill = args switch
        {
            ListVal list => list.Elements.Cast<object?>().ToArray(),
            VoidVal => Array.Empty<object?>(),
            _ => throw new RuntimeException(Messages.T("runtime.call.needs_argument_type",
                "GetExceptionText ", Messages.T("runtime.builtin.arg_list"), args.Type), ErrorKind.Argument)
        };
        return new StringVal(Messages.T(name, fill));
    }

    [Sys("Exit")]
    public static RuntimeValue Exit(RuntimeValue a) => throw new ExitException(As<StringVal>(a, Messages.T("runtime.builtin.arg_message", "exit")).Value);

    [Sys("RavelMod")]
    public static RuntimeValue RavelMod(Interpreter self, RuntimeValue a)
        => self.EnterModule(As<StringVal>(a, Messages.T("runtime.builtin.arg_module_name", "ravel")).Value);

    [Sys("WarnForgotCall")]
    public static RuntimeValue SetWarnForgotCall(Interpreter self, RuntimeValue a)
    {
        self.WarnForgotCall = As<BoolVal>(a, "WarnForgotCall").Value;
        return VoidVal.Instance;
    }

    [Sys("SetErrorHook")]
    public static RuntimeValue SetErrorHook(Interpreter self, RuntimeValue a)
    {
        self.ErrorHook = a as FunctionVal
            ?? throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", "SetErrorHook ", Messages.T("runtime.builtin.arg_function"), a.Type), ErrorKind.Argument);
        return VoidVal.Instance;
    }

    [Sys("Default")]
    public static RuntimeValue Default(RuntimeValue type)
        => type is ObjectVal t ? BuiltinClasses.DefaultValue(t)
            : throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", "default ", Messages.T("runtime.builtin.arg_type"), type.Type), ErrorKind.Argument);

    [Sys("RejectType")]
    public static RuntimeValue RejectType(RuntimeValue value, RuntimeValue type)
        => BuiltinClasses.NewException(Messages.T("runtime.builtin.reject_type", type, value.Type), ErrorKind.Type);

    [Sys("Unhandled")]
    public static RuntimeValue HandBack(Interpreter self, RuntimeValue e) => self.Unhandled(e);

    [Sys("LoadingState")]
    public static RuntimeValue LoadingState(Interpreter self, RuntimeValue _) => self.SnapshotLoading();

    [Sys("RestoreLoading")]
    public static RuntimeValue RestoreLoadingFrom(Interpreter self, RuntimeValue snap) => self.RestoreLoading(snap);

    [Sys("FormatError")]
    public static RuntimeValue FormatError(Interpreter self, RuntimeValue e)
    {
        var msg = BuiltinClasses.ExceptionMessage(e);
        return new StringVal(self.Handed is { } ex && ex.Message == msg
            ? ErrorReport.Format(ex)
            : msg ?? Show(e));
    }
}
