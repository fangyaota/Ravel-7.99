namespace Ravel.Runtime;

internal static class Limits
{
    internal static int MaxRepeatChars = 1 << 28;

    internal static int MaxBigBits = 1 << 24;

    internal static int MaxFrozenDepth = 256;

    internal static int MaxParseDepth = 200;

    internal static int MaxExprDepth = 400;

    internal static int MaxIncludeDepth = 32;

    internal static int MaxJsonDepth = 64;
}
