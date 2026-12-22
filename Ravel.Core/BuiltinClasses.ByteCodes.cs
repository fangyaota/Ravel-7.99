namespace Ravel.Runtime;

internal static partial class BuiltinClasses
{
    private static void RegisterByteCodesMethods()
    {
        ClassSideMember(ByteCodes, "FromString",
            new BuiltinMethodVal((_, a) => ParseByteCodes(TextArg(a, "ByteCodes.FromString"))));
        ClassSideMember(ByteCodes, "FromLines",
            new BuiltinMethodVal((_, a) => FunctionVal.Direct((b, c) => ParseByteCodesTables(a, b, c))));
    }

    private static ByteCodesVal ParseByteCodes(string text)
    {
        if (!Ravb.TryParse(text, out var data, out var error))
            throw new RuntimeException(Messages.T("runtime.bytecodes.parse_error", error), ErrorKind.Value);
        var chunk = new BcChunk
        {
            RootEnd = data.RootEnd,
            Code = data.Code,
            Lines = data.Lines,
            Cols = data.Cols,
            Consts = data.Consts,
            Names = data.Names,
        };
        return new ByteCodesVal(chunk, 0, data.RootEnd);
    }

    private static ByteCodesVal ParseByteCodesTables(RuntimeValue constsArg, RuntimeValue namesArg, RuntimeValue linesArg)
    {
        if (constsArg is not ListVal constList)
            throw BadArg("ByteCodes.FromLines ", Messages.T("runtime.bytecodes.const_array"), constsArg.Type);
        if (namesArg is not ListVal nameList)
            throw BadArg("ByteCodes.FromLines ", Messages.T("runtime.bytecodes.name_array"), namesArg.Type);
        if (linesArg is not ListVal lineList)
            throw BadArg("ByteCodes.FromLines ", Messages.T("runtime.bytecodes.instruction_array"), linesArg.Type);

        var names = new string[nameList.Elements.Count];
        for (var i = 0; i < nameList.Elements.Count; i++)
            names[i] = nameList.Elements[i] is StringVal name
                ? name.Value
                : throw BadArg("ByteCodes.FromLines ", Messages.T("runtime.bytecodes.name_array"), nameList.Elements[i].Type);

        var lines = new List<string>(lineList.Elements.Count);
        foreach (var element in lineList.Elements)
            lines.Add(element is StringVal line
                ? line.Value
                : throw BadArg("ByteCodes.FromLines ", Messages.T("runtime.bytecodes.instruction_array"), element.Type));

        if (!Ravb.TryParseInstructions(string.Join('\n', lines), [.. constList.Elements], names, out var data, out var error))
            throw new RuntimeException(Messages.T("runtime.bytecodes.parse_error", error), ErrorKind.Value);
        var chunk = new BcChunk
        {
            RootEnd = data.RootEnd,
            Code = data.Code,
            Lines = data.Lines,
            Cols = data.Cols,
            Consts = data.Consts,
            Names = data.Names,
        };
        return new ByteCodesVal(chunk, 0, data.RootEnd);
    }
}
