using System.Globalization;
using System.Numerics;

namespace Ravel.Runtime;

using static Ravel.Runtime.Interpreter;
using static Ravel.Runtime.SysKit;

internal static class SysTime
{
    [Sys("NowMs")]
    public static RuntimeValue NowMs(RuntimeValue _)
        => new BigIntVal(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    [Sys("TimeParts")]
    public static RuntimeValue TimeParts(RuntimeValue a)
    {
        var t = LocalTime(a, "TimeParts");
        return new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
        {
            [new StringVal("year")] = IntVal.Of(t.Year),
            [new StringVal("month")] = IntVal.Of(t.Month),
            [new StringVal("day")] = IntVal.Of(t.Day),
            [new StringVal("hour")] = IntVal.Of(t.Hour),
            [new StringVal("minute")] = IntVal.Of(t.Minute),
            [new StringVal("second")] = IntVal.Of(t.Second),
            [new StringVal("millisecond")] = IntVal.Of(t.Millisecond),

            [new StringVal("weekday")] = IntVal.Of((int)t.DayOfWeek),
        });
    }

    [Sys("MakeTime")]
    public static RuntimeValue MakeTime(RuntimeValue a) => Pure(Messages.T("runtime.time.op_make_time"), () =>
    {
        var d = As<DictVal>(a, Messages.T("runtime.time.arg_parts", "MakeTime"));
        int Part(string k, int dflt) =>
            d.Entries.TryGetValue(new StringVal(k), out var v) && v is IntVal i ? i.Value : dflt;
        var t = new DateTime(Part("year", 1970), Part("month", 1), Part("day", 1),
                             Part("hour", 0), Part("minute", 0), Part("second", 0),
                             DateTimeKind.Local).AddMilliseconds(Part("millisecond", 0));
        return new BigIntVal(new DateTimeOffset(t).ToUnixTimeMilliseconds());
    });

    [Sys("Sleep")]
    public static RuntimeValue Sleep(RuntimeValue a) => Fs(Messages.T("runtime.time.op_sleep"), () =>
    {
        var ms = BuiltinClasses.IntArg(a, Messages.T("runtime.time.arg_ms", "Sleep"));
        if (ms > 0) Thread.Sleep(ms);
        return VoidVal.Instance;
    });

    [Sys("FormatTime")]
    public static RuntimeValue FormatTime(RuntimeValue a, RuntimeValue b) => Pure(Messages.T("runtime.time.op_format_time"), () =>
        new StringVal(LocalTime(a, "FormatTime").ToString(
            As<StringVal>(b, Messages.T("runtime.time.arg_format", "FormatTime")).Value, CultureInfo.InvariantCulture)));

    [Sys("ParseTime")]
    public static RuntimeValue ParseTime(RuntimeValue a, RuntimeValue b) => Pure(Messages.T("runtime.time.op_parse_time"), () =>
    {
        var text = As<StringVal>(a, Messages.T("runtime.time.arg_text", "ParseTime")).Value;
        var fmt = As<StringVal>(b, Messages.T("runtime.time.arg_format", "ParseTime")).Value;

        if (!DateTime.TryParseExact(text, fmt, CultureInfo.InvariantCulture,
                                    DateTimeStyles.None, out var t))
            throw new RuntimeException(Messages.T("runtime.time.parse_format_mismatch",text), ErrorKind.Value);
        return new BigIntVal(new DateTimeOffset(t).ToUnixTimeMilliseconds());
    });

    private const long MinMs = -62135596800000L;
    private const long MaxMs = 253402300799999L;

    public static DateTime LocalTime(RuntimeValue v, string what)
    {
        BigInteger ms = v switch
        {
            BigIntVal b => b.Value,
            IntVal i => i.Value,
            _ => throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", Messages.T("runtime.time.arg_ms", what), " bigint", v.Type), ErrorKind.Argument),
        };
        if (ms < MinMs || ms > MaxMs)
            throw new RuntimeException(Messages.T("runtime.time.out_of_range", v), ErrorKind.Value);
        return DateTimeOffset.FromUnixTimeMilliseconds((long)ms).LocalDateTime;
    }
}
