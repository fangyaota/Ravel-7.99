namespace Ravel.Runtime;

using System.Reflection;
using System.Runtime.ExceptionServices;

[AttributeUsage(AttributeTargets.Method)]
public sealed class RavelPropertyAttribute(string name) : Attribute
{
    public string Name { get; } = name;
    public bool ReadOnly { get; set; }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class ClassMethodAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class ClassPropertyAttribute(string name) : Attribute
{
    public string Name { get; } = name;
    public bool ReadOnly { get; set; }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class ClassPropertySetterAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class ClassCtorAttribute : Attribute;

[AttributeUsage(AttributeTargets.Method)]
public sealed class ClassOpAttribute(string op) : Attribute
{
    public string Op { get; } = op;

    public bool ReadOnly { get; set; }
}

[AttributeUsage(AttributeTargets.Field)]
public sealed class ClassValueAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

internal static class ClassRegistry
{
    internal static FunctionVal Fn(IInterpreter? self, MethodInfo m)
    {
        var ps = m.GetParameters();
        var takesSelf = ps.Length > 0 && typeof(IInterpreter).IsAssignableFrom(ps[0].ParameterType);
        var arity = ps.Length - (takesSelf ? 1 : 0);
        if (arity is < 1 or > 3 || ps.Skip(takesSelf ? 1 : 0).Any(p => p.ParameterType != typeof(RuntimeValue)))
            throw new InvalidOperationException(Messages.T("runtime.class.bad_signature", Messages.T("runtime.class.function_label", m.Name)));

        if (takesSelf && self is null)
            throw new InvalidOperationException(Messages.T("runtime.class.interpreter_required", m.Name));

        if (takesSelf)
        {
            var me = self!;
            return arity switch
            {
                1 => FunctionVal.Direct(a => Call(m, [me, a])),
                2 => FunctionVal.Direct((a, b) => Call(m, [me, a, b])),
                _ => FunctionVal.Direct((a, b, c) => Call(m, [me, a, b, c])),
            };
        }

        return arity switch
        {
            1 => FunctionVal.Direct(m.CreateDelegate<Func<RuntimeValue, RuntimeValue>>()),
            2 => FunctionVal.Direct(m.CreateDelegate<Func<RuntimeValue, RuntimeValue, RuntimeValue>>()),
            _ => FunctionVal.Direct(m.CreateDelegate<Func<RuntimeValue, RuntimeValue, RuntimeValue, RuntimeValue>>()),
        };
    }

    internal static RuntimeValue Call(MethodInfo m, object?[] args)
    {
        try
        {
            return (RuntimeValue)m.Invoke(null, args)!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    internal static PropertyVal PropertyOf(IInterpreter? self, MethodInfo m)
    {
        var acc = Fn(self, m);
        if (m.GetCustomAttribute<RavelPropertyAttribute>() is { ReadOnly: true })
            return new PropertyVal(acc, FunctionVal.Direct(_ => throw new RuntimeException(Messages.T("runtime.builtin.property_requires_setter"), ErrorKind.Argument)));
        return new PropertyVal(acc, acc);
    }

    internal static BuiltinMethodVal Bind(ClassVal cls, MethodInfo m, string name)
    {
        var ps = m.GetParameters();
        var takesInterp = ps.Length > 0 && typeof(IInterpreter).IsAssignableFrom(ps[0].ParameterType);
        if (takesInterp) ps = ps[1..];
        if (ps.Length == 0 || ps[0].ParameterType != typeof(RuntimeValue) || ps.Length > 3)
            throw new InvalidOperationException(Messages.T("runtime.class.method_bad_signature", cls.DisplayName, name));

        if (takesInterp)
        {
            Func<IInterpreter, RuntimeValue, RuntimeValue, RuntimeValue> withInterp = ps.Length switch
            {
                1 => (IInterpreter i, RuntimeValue s, RuntimeValue a) => a is VoidVal
                    ? Call(m, [i, s])
                    : throw new RuntimeException(
                        Messages.T("runtime.class.method_takes_no_args", cls.DisplayName, name, a.Type),
                        ErrorKind.Argument),
                2 => (IInterpreter i, RuntimeValue s, RuntimeValue a) => Call(m, [i, s, a]),
                _ => (IInterpreter i, RuntimeValue s, RuntimeValue a)
                    => FunctionVal.Direct(b => Call(m, [i, s, a, b])),
            };

            return new BuiltinMethodVal((s, a) => withInterp(
                    RuntimeHost.Current ?? throw new RuntimeException(
                        Messages.T("runtime.class.call_requires_interpreter", name), ErrorKind.Error), s, a))
            {
                Name = name,
                WithInterp = withInterp,
            };
        }

        return new BuiltinMethodVal(ps.Length switch
        {

            1 => (s, a) => a is VoidVal
                ? Call(m, [s])
                : throw new RuntimeException(
                    Messages.T("runtime.class.method_takes_no_args", cls.DisplayName, name, a.Type),
                    ErrorKind.Argument),
            2 => (s, a) => Call(m, [s, a]),
            _ => (s, a) => FunctionVal.Direct(b => Call(m, [s, a, b])),
        })
        { Name = name };
    }
}
