namespace Ravel.Runtime;

using static Ravel.Runtime.Interpreter;
using static Ravel.Runtime.SysKit;

internal static class SysOutput
{
    [Sys("WriteLine")]
    public static RuntimeValue WriteLineToOut(RuntimeValue a)
    {
        Console.WriteLine(Show(a));
        return VoidVal.Instance;
    }

    [Sys("Write")]
    public static RuntimeValue WriteToOut(RuntimeValue a)
    {
        Console.Write(Show(a));
        return VoidVal.Instance;
    }

    [Sys("ReadLine")]
    public static RuntimeValue ReadLineFromIn(RuntimeValue _) => new StringVal(Console.ReadLine() ?? "");

    [Sys("WriteErr")]
    public static RuntimeValue WriteToErr(RuntimeValue a)
    {
        Console.Error.Write(Show(a));
        return VoidVal.Instance;
    }

    [Sys("WriteLineErr")]
    public static RuntimeValue WriteLineToErr(RuntimeValue a)
    {
        Console.Error.WriteLine(Show(a));
        return VoidVal.Instance;
    }

    [Sys("ReadAllInput")]
    public static RuntimeValue ReadAllInput(RuntimeValue _) => new StringVal(Console.In.ReadToEnd());

    [Sys("CaptureStart")]
    public static RuntimeValue CaptureStart(RuntimeValue _)
    {
        if (_capture is not null) return VoidVal.Instance;

        _savedOut = Console.Out;
        _capture = new StringWriter();
        Console.SetOut(_capture);
        return VoidVal.Instance;
    }

    [Sys("CaptureEnd")]
    public static RuntimeValue CaptureEnd(RuntimeValue _)
    {
        if (_capture is not { } buffer) return new StringVal("");

        Console.SetOut(_savedOut ?? Console.Out);
        _capture = null;
        _savedOut = null;
        return new StringVal(buffer.ToString());
    }

    private static StringWriter? _capture;
    private static TextWriter? _savedOut;

    [Sys("ReadKey")]
    public static RuntimeValue ReadKey(RuntimeValue _)
    {
        ConsoleKeyInfo k;
        try
        {
            k = Console.ReadKey(intercept: true);
        }
        catch (InvalidOperationException)
        {
            return VoidVal.Instance;
        }

        var name = KeyName(k);
        return name is null ? VoidVal.Instance : new StringVal(name);
    }

    [Sys("ScreenClear")]
    public static RuntimeValue ScreenClear(RuntimeValue _) => Screen(() => Console.Clear());

    [Sys("CursorTo")]
    public static RuntimeValue CursorTo(RuntimeValue a, RuntimeValue b) => Screen(() =>
    {
        var r = BuiltinClasses.IntArg(a, Messages.T("runtime.io.arg_row", "CursorTo"));
        var c = BuiltinClasses.IntArg(b, Messages.T("runtime.io.arg_col", "CursorTo"));
        Console.SetCursorPosition(Math.Clamp(c, 0, Math.Max(0, SafeWidth() - 1)),
                                  Math.Clamp(r, 0, Math.Max(0, SafeHeight() - 1)));
    });

    [Sys("CursorShow")]
    public static RuntimeValue CursorShow(RuntimeValue a)
        => Screen(() => Console.CursorVisible = a is BoolVal { Value: true });

    private static RuntimeValue Screen(Action body)
    {
        try
        {
            body();
        }
        catch (IOException)
        {

        }

        return VoidVal.Instance;
    }

    private static int SafeWidth()
    {
        try
        {
            var w = Console.WindowWidth;
            return w > 0 ? w : 80;
        }
        catch (IOException)
        {
            return 80;
        }
    }

    private static int SafeHeight()
    {
        try
        {
            var h = Console.WindowHeight;
            return h > 0 ? h : 24;
        }
        catch (IOException)
        {
            return 24;
        }
    }

    private static string? KeyName(ConsoleKeyInfo k)
    {
        var mods = "";
        if (k.Modifiers.HasFlag(ConsoleModifiers.Control)) mods += "ctrl+";
        if (k.Modifiers.HasFlag(ConsoleModifiers.Alt)) mods += "alt+";
        if (k.Modifiers.HasFlag(ConsoleModifiers.Shift)) mods += "shift+";

        var named = k.Key switch
        {
            ConsoleKey.Enter => "enter",
            ConsoleKey.Tab => "tab",
            ConsoleKey.Backspace => "backspace",
            ConsoleKey.Delete => "delete",
            ConsoleKey.Escape => "esc",
            ConsoleKey.UpArrow => "up",
            ConsoleKey.DownArrow => "down",
            ConsoleKey.LeftArrow => "left",
            ConsoleKey.RightArrow => "right",
            ConsoleKey.Home => "home",
            ConsoleKey.End => "end",
            ConsoleKey.PageUp => "pgup",
            ConsoleKey.PageDown => "pgdn",
            ConsoleKey.Insert => "insert",
            >= ConsoleKey.F1 and <= ConsoleKey.F12 => "f" + (k.Key - ConsoleKey.F1 + 1),
            _ => null,
        };

        if (named is not null) return mods + named;

        return !char.IsControl(k.KeyChar) ? k.KeyChar.ToString() : mods.Length > 0 ? mods.TrimEnd('+') : null;
    }
}
