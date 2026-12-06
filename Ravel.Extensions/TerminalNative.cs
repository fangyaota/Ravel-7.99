namespace Ravel.Extensions;

using Spectre.Console;
using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

[RavelModule("Native")]
internal static class TerminalNative
{
    [RavelFn("TerminalRender")]
    public static RuntimeValue TerminalRender(RuntimeValue markup, RuntimeValue ansi) => Bad(Messages.T("ext.terminal.op_render"), () =>
    {
        var w = new StringWriter();
        Screen(w, ansi is BoolVal { Value: true }).Markup(Text(markup, Messages.T("ext.terminal.arg_markup", "TerminalRender")).Value);
        return new StringVal(w.ToString());
    });

    [RavelFn("TerminalStrip")]
    public static RuntimeValue TerminalStrip(RuntimeValue markup) => Bad(Messages.T("ext.terminal.op_strip"), () =>
        new StringVal(Markup.Remove(Text(markup, Messages.T("ext.terminal.arg_markup", "TerminalStrip")).Value)));

    [RavelFn("TerminalEscape")]
    public static RuntimeValue TerminalEscape(RuntimeValue text) => Bad(Messages.T("ext.terminal.op_escape"), () =>
        new StringVal(Markup.Escape(Text(text, Messages.T("ext.terminal.arg_text", "TerminalEscape")).Value)));

    [RavelFn("TerminalTty")]
    public static RuntimeValue TerminalTty(RuntimeValue _) => new BoolVal(!Console.IsOutputRedirected);

    [RavelFn("TerminalWidth")]
    public static RuntimeValue TerminalWidth(RuntimeValue _) => IntVal.Of(Width());

    [RavelFn("TerminalPanel")]
    public static RuntimeValue TerminalPanel(RuntimeValue lines, RuntimeValue ansi) => Bad(Messages.T("ext.terminal.op_panel"), () =>
    {
        var text = string.Join("\n", Elements(lines, Messages.T("ext.terminal.arg_lines", "TerminalPanel"))
            .Select(l => Text(l, Messages.T("ext.terminal.arg_line", "TerminalPanel")).Value));

        var w = new StringWriter();
        var console = Screen(w, ansi is BoolVal { Value: true });
        console.Profile.Width = Width();
        console.Write(new Panel(text));
        return new StringVal(w.ToString());
    });

    [RavelFn("TerminalAsk")]
    public static RuntimeValue TerminalAsk(RuntimeValue prompt) => Bad(Messages.T("ext.terminal.op_ask"), () =>
        new StringVal(Live().Prompt(new TextPrompt<string>(Text(prompt, Messages.T("ext.terminal.arg_prompt", "TerminalAsk")).Value).AllowEmpty())));

    [RavelFn("TerminalConfirm")]
    public static RuntimeValue TerminalConfirm(RuntimeValue prompt) => Bad(Messages.T("ext.terminal.op_ask"), () =>
        new BoolVal(Live().Confirm(Text(prompt, Messages.T("ext.terminal.arg_prompt", "TerminalConfirm")).Value, defaultValue: true)));

    [RavelFn("TerminalChoose")]
    public static RuntimeValue TerminalChoose(RuntimeValue question, RuntimeValue choices) => Bad(Messages.T("ext.terminal.op_choose"), () =>
    {
        var options = Elements(choices, Messages.T("ext.terminal.arg_options", "TerminalChoose")).Select(c => Text(c, Messages.T("ext.terminal.arg_options", "TerminalChoose")).Value);
        return new StringVal(Live().Prompt(
            new SelectionPrompt<string>().Title(Text(question, Messages.T("ext.terminal.arg_question", "TerminalChoose")).Value).AddChoices(options)));
    });

    [RavelFn("TerminalAskDefault")]
    public static RuntimeValue TerminalAskDefault(RuntimeValue prompt, RuntimeValue dflt) => Bad(Messages.T("ext.terminal.op_ask"), () =>
        new StringVal(Live().Prompt(new TextPrompt<string>(Text(prompt, Messages.T("ext.terminal.arg_prompt", "TerminalAskDefault")).Value)
            .DefaultValue(Text(dflt, Messages.T("ext.terminal.arg_default_value", "TerminalAskDefault")).Value))));

    [RavelFn("TerminalConfirmDefault")]
    public static RuntimeValue TerminalConfirmDefault(RuntimeValue prompt, RuntimeValue dflt) => Bad(Messages.T("ext.terminal.op_ask"), () =>
        new BoolVal(Live().Confirm(Text(prompt, Messages.T("ext.terminal.arg_prompt", "TerminalConfirmDefault")).Value,
                                   defaultValue: dflt is BoolVal { Value: true })));

    [RavelFn("TerminalMenu")]
    public static RuntimeValue TerminalMenu(RuntimeValue title, RuntimeValue items) => Bad(Messages.T("ext.terminal.op_menu"), () =>
    {
        var options = Elements(items, Messages.T("ext.terminal.arg_options", "TerminalMenu"))
            .Select(c => Text(c, Messages.T("ext.terminal.arg_options", "TerminalMenu")).Value)
            .ToList();

        var prompt = new SelectionPrompt<int>()
            .Title(Text(title, Messages.T("ext.terminal.arg_title", "TerminalMenu")).Value)
            .EnableSearch()
            .PageSize(6)
            .MoreChoicesText(Messages.T("ext.terminal.more_choices"))
            .SearchPlaceholderText(Messages.T("ext.terminal.search_placeholder"))
            .UseConverter(i => $"{i}: {options[i]}")
            .AddChoices(Enumerable.Range(0, options.Count));

        return IntVal.Of(Live().Prompt(prompt));
    });

    private static int Width()
    {
        try
        {
            var n = Console.WindowWidth;
            return n > 0 ? n : 80;
        }
        catch (IOException)
        {
            return 80;
        }
    }

    private static IAnsiConsole Screen(TextWriter w, bool ansi) => AnsiConsole.Create(new AnsiConsoleSettings
    {
        Ansi = ansi ? AnsiSupport.Yes : AnsiSupport.No,
        ColorSystem = ansi ? ColorSystemSupport.Standard : ColorSystemSupport.NoColors,
        Out = new AnsiConsoleOutput(w),
    });

    private static IAnsiConsole Live() => AnsiConsole.Create(new AnsiConsoleSettings
    {
        Ansi = AnsiSupport.Detect,
        ColorSystem = ColorSystemSupport.Detect,
        Out = new AnsiConsoleOutput(Console.Out),
    });

    private static RuntimeValue Bad(string what, Func<RuntimeValue> body)
    {
        try
        {
            return body();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException
                                   or IOException or NotSupportedException)
        {
            throw Fail(Messages.T("ext.terminal.operation_failed", what, ex.Message));
        }
    }
}
