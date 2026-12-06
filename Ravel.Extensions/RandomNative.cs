using System.Security.Cryptography;

namespace Ravel.Extensions;

using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

[RavelModule("Native")]
internal static class RandomNative
{
    [RavelFn("NewRandom")]
    public static RuntimeValue NewRandom(RuntimeValue a) => Guarded(Messages.T("ext.random.op_new_source"), () =>
    {
        var seed = Int(a, Messages.T("ext.random.arg_seed", "NewRandom"));
        var rng = new Random(seed);
        return NumberSource(() => rng.Next(1 << 30));
    });

    [RavelFn("SharedRandom")]
    public static RuntimeValue SharedRandom(RuntimeValue _)
        => NumberSource(() => Random.Shared.Next(1 << 30));

    [RavelFn("XoshiroRandom")]
    public static RuntimeValue XoshiroRandom(RuntimeValue a) => Guarded(Messages.T("ext.random.op_new_source"), () =>
    {
        var seed = Int(a, Messages.T("ext.random.arg_seed", "XoshiroRandom"));
        var rng = new Xoshiro256(seed);
        return NumberSource(rng.Next30);
    });

    [RavelFn("RandomBytes")]
    public static RuntimeValue RandomBytes(RuntimeValue a) => Guarded(Messages.T("ext.random.op_bytes"), () =>
    {
        var n = Int(a, Messages.T("ext.random.arg_count", "RandomBytes"));
        if (n < 0) throw Fail(Messages.T("ext.random.negative_count", n), ErrorKind.Value);
        var buf = new byte[n];
        RandomNumberGenerator.Fill(buf);
        return BytesList(buf);
    });

    public static FunctionVal NumberSource(Func<int> next) => Closure("_", _ => IntVal.Of(next()));
}
