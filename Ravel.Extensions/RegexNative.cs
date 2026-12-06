using System.Text.RegularExpressions;

namespace Ravel.Extensions;

using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

[RavelModule("Native")]
internal static class RegexNative
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);

    private static DictVal Shape(Match m)
    {
        var groups = new List<RuntimeValue>();
        foreach (Group g in m.Groups)
            groups.Add(g.Success ? new StringVal(g.Value) : Void);

        var named = new Dictionary<RuntimeValue, RuntimeValue>();
        foreach (var name in m.Groups.Keys)
        {
            if (int.TryParse(name, out _)) continue;
            var g = m.Groups[name];
            named[new StringVal(name)] = g.Success ? new StringVal(g.Value) : Void;
        }

        return new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
        {
            [new StringVal("value")] = new StringVal(m.Value),
            [new StringVal("index")] = IntVal.Of(m.Index),
            [new StringVal("length")] = IntVal.Of(m.Length),
            [new StringVal("groups")] = new ListVal(groups),
            [new StringVal("named")] = new DictVal(named),
        });
    }

    private static RegexOptions Flags(string flags)
    {
        var opts = RegexOptions.None;
        foreach (var c in flags)
            opts |= c switch
            {
                'i' => RegexOptions.IgnoreCase,
                'm' => RegexOptions.Multiline,
                's' => RegexOptions.Singleline,
                'x' => RegexOptions.IgnorePatternWhitespace,
                _ => throw Fail(Messages.T("ext.regex.unknown_flag", c), ErrorKind.Regex),
            };
        return opts;
    }

    private static RuntimeValue Guarded(string pattern, Func<RuntimeValue> body)
    {
        try
        {
            return body();
        }
        catch (RegexMatchTimeoutException)
        {
            throw Fail(
                Messages.T("ext.regex.timeout", RegexTimeout.TotalSeconds.ToString("0"), pattern), ErrorKind.Regex);
        }
        catch (ArgumentException ex)
        {
            throw Fail(Messages.T("ext.regex.bad_pattern", ex.Message), ErrorKind.Regex);
        }
    }

    private static string Str(RuntimeValue v, string what) => Text(v, what).Value;

    [RavelFn("RegexEscape")]
    public static RuntimeValue RegexEscape(RuntimeValue a)
        => new StringVal(Regex.Escape(Str(a, Messages.T("ext.regex.arg_text", "RegexEscape"))));

    [RavelFn("RegexIsMatch")]
    public static RuntimeValue RegexIsMatch(RuntimeValue p, RuntimeValue t, RuntimeValue f)
    {
        var pattern = Str(p, Messages.T("ext.regex.arg_pattern", "RegexIsMatch"));
        return Guarded(pattern, () =>
            new BoolVal(Regex.IsMatch(Str(t, Messages.T("ext.regex.arg_text", "RegexIsMatch")), pattern,
                Flags(Str(f, Messages.T("ext.regex.arg_options", "RegexIsMatch"))), RegexTimeout)));
    }

    [RavelFn("RegexMatch")]
    public static RuntimeValue RegexMatch(RuntimeValue p, RuntimeValue t, RuntimeValue f)
    {
        var pattern = Str(p, Messages.T("ext.regex.arg_pattern", "RegexMatch"));
        return Guarded(pattern, () =>
        {
            var m = Regex.Match(Str(t, Messages.T("ext.regex.arg_text", "RegexMatch")), pattern,
                Flags(Str(f, Messages.T("ext.regex.arg_options", "RegexMatch"))), RegexTimeout);
            return m.Success ? Shape(m) : Void;
        });
    }

    [RavelFn("RegexFindAll")]
    public static RuntimeValue RegexFindAll(RuntimeValue p, RuntimeValue t, RuntimeValue f)
    {
        var pattern = Str(p, Messages.T("ext.regex.arg_pattern", "RegexFindAll"));
        return Guarded(pattern, () =>
        {
            var found = new List<RuntimeValue>();
            foreach (Match m in Regex.Matches(Str(t, Messages.T("ext.regex.arg_text", "RegexFindAll")), pattern,
                         Flags(Str(f, Messages.T("ext.regex.arg_options", "RegexFindAll"))), RegexTimeout))
                found.Add(Shape(m));
            return new ListVal(found);
        });
    }

    [RavelFn("RegexReplace")]
    public static RuntimeValue RegexReplace(RuntimeValue p, RuntimeValue t, RuntimeValue f)
        => FunctionVal.From(r =>
        {
            var pattern = Str(p, Messages.T("ext.regex.arg_pattern", "RegexReplace"));
            return Guarded(pattern, () =>
                new StringVal(Regex.Replace(Str(t, Messages.T("ext.regex.arg_text", "RegexReplace")), pattern,
                    Str(r, Messages.T("ext.regex.arg_replacement", "RegexReplace")),
                    Flags(Str(f, Messages.T("ext.regex.arg_options", "RegexReplace"))), RegexTimeout)));
        });

    [RavelFn("RegexSplit")]
    public static RuntimeValue RegexSplit(RuntimeValue p, RuntimeValue t, RuntimeValue f)
    {
        var pattern = Str(p, Messages.T("ext.regex.arg_pattern", "RegexSplit"));
        return Guarded(pattern, () =>
            new ListVal([.. Regex.Split(Str(t, Messages.T("ext.regex.arg_text", "RegexSplit")), pattern,
                Flags(Str(f, Messages.T("ext.regex.arg_options", "RegexSplit"))), RegexTimeout)
                .Select(part => (RuntimeValue)new StringVal(part))]));
    }
}
