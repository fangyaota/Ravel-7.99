namespace Ravel.Runtime;

internal static partial class BuiltinClasses
{

    internal static DotNetVal V(RuntimeValue self) => (DotNetVal)self;

    internal static Type T(RuntimeValue self) => ((DotNetTypeVal)self).DotNetType;
}
