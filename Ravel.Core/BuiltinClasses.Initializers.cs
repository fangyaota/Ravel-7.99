namespace Ravel.Runtime;

internal static partial class BuiltinClasses
{

    private static void RegisterInitializers()
    {

        BuiltinCtor(Object, DefaultCtor());
        IntCaster = MakeCaster(CastToInt);
        BuiltinCtor(Int, IntCaster);
        BuiltinCtor(Real, MakeCaster(CastToFloat));
        BuiltinCtor(Bool, MakeCaster(CastToBool));
        String.ClassBody = StringCtorBody();
        BuiltinCtor(Char, MakeCaster(CastToChar));
        BuiltinCtor(BigInt, MakeCaster(CastToBigInt));
        BuiltinCtor(Fraction, MakeCaster(CastToFraction));
        BuiltinCtor(BigFraction, MakeCaster(CastToBigFraction));
        Exception.ClassBody = ExceptionBody();

        foreach (var e in ErrorClasses) e.Type.ClassBody = ExceptionBody();
        BuiltinCtor(Json, MakeCaster(CastToJson));
        BuiltinCtor(ByteCodes, MakeCaster(ByteCodesCtor));

        BuiltinCtor(Function, FunctionVal.Direct(v => v is VoidVal
            ? EmptyFunction()
            : throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", "function ", Messages.T("runtime.builtin.arg_function"), v.Type), ErrorKind.Argument)));
        BuiltinCtor(List, MakeDefaultCaster(List));

        BuiltinCtor(Continuation, FunctionVal.Direct(val => val switch
        {
            VoidVal => ContinuationVal.Default,
            ContinuationVal c => c,
            FunctionVal f => new ContinuationVal((Frame?)null, f),
            _ => throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", "Continuation ", Messages.T("runtime.builtin.arg_function"), val.Type), ErrorKind.Argument),
        }));

        BuiltinCtor(Pair, FunctionVal.Direct(k => FunctionVal.Direct(v => (RuntimeValue)BuiltinClasses.MakePair(k, v))));
        BuiltinCtor(Set, MakeDefaultCaster(Set));
        BuiltinCtor(Dict, MakeDefaultCaster(Dict));

    }

    private static FunctionVal DefaultCtor()
        => new NativeClosure("_", Object, (scope, _) => scope.Lookup(ObjectVal.ThisMember).Value);

    internal static FunctionVal? IntCaster;

    internal static FunctionVal MakeCaster(Func<RuntimeValue, RuntimeValue> cast)
        => FunctionVal.Direct(cast);

    private static FunctionVal MakeDefaultCaster(ObjectVal type)
        => MakeCaster(_ => throw new RuntimeException(Messages.T("runtime.call.type_not_constructible", type.DisplayName), ErrorKind.Type));

    private static IntVal FromBig(System.Numerics.BigInteger v)
        => v >= int.MinValue && v <= int.MaxValue
            ? IntVal.Of((int)v)
            : throw new RuntimeException(Messages.T("runtime.operator.value_out_of_int_range", v), ErrorKind.Value);

    private static IntVal FromDouble(double v)
    {
        if (double.IsNaN(v)) throw new RuntimeException(Messages.T("runtime.class.nan_to_int_invalid"), ErrorKind.Value);
        if (v < int.MinValue || v > int.MaxValue)

            throw new RuntimeException(Messages.T("runtime.operator.value_out_of_int_range", new RealVal(v)), ErrorKind.Value);
        return IntVal.Of((int)v);
    }

    internal static RuntimeValue CastToInt(RuntimeValue val)
    {
        if (val is IntVal i) return i;

        if (val is CharVal ch) return IntVal.Of(ch.Value);
        if (val is StringVal s)
        {
            if (int.TryParse(s.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n)) return IntVal.Of(n);
            throw new RuntimeException(Messages.T("runtime.interop.conversion_failed", $"'{s.Value}'", "int"), ErrorKind.Value);
        }

        if (val is BoolVal b) return IntVal.Of(b.Value ? 1 : 0);
        if (val is RealVal f) return FromDouble(f.Value);
        if (val is BigIntVal bi) return FromBig(bi.Value);

        if (val is FractionVal fr) return FromBig((System.Numerics.BigInteger)fr.Num / fr.Den);
        if (val is BigFractionVal bfr) return FromBig(bfr.Num / bfr.Den);
        throw new RuntimeException(Messages.T("runtime.interop.conversion_failed", val.Type, "int"), ErrorKind.Type);
    }

    internal static RuntimeValue CastToFloat(RuntimeValue val)
    {
        if (val is IntVal i) return new RealVal(i.Value);
        if (val is RealVal f) return f;

        if (val is BigIntVal bi) return new RealVal((double)bi.Value);
        if (val is StringVal s)
        {
            if (double.TryParse(s.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n)) return new RealVal(n);
            throw new RuntimeException(Messages.T("runtime.interop.conversion_failed", $"'{s.Value}'", "real"), ErrorKind.Value);
        }

        throw new RuntimeException(Messages.T("runtime.interop.conversion_failed", val.Type, "real"), ErrorKind.Type);
    }

    internal static RuntimeValue CastToBool(RuntimeValue val)
        => val is BoolVal b ? b
            : throw new RuntimeException(Messages.T("runtime.interop.conversion_failed", val.Type, "bool"), ErrorKind.Type);

    internal static RuntimeValue CastToString(RuntimeValue val)
        => val is StringVal s ? s
            : new StringVal(val.ToString());

    internal static RuntimeValue CastToChar(RuntimeValue val) => val switch
    {
        CharVal c => c,
        IntVal i => i.Value is >= 0 and <= char.MaxValue
            ? new CharVal((char)i.Value)
            : throw new RuntimeException(Messages.T("runtime.class.char_codepoint_out_of_range", i.Value), ErrorKind.Value),
        StringVal s when s.Value.Length == 1 => new CharVal(s.Value[0]),
        StringVal s => throw new RuntimeException(Messages.T("runtime.class.char_needs_single_char", s.Value.Length), ErrorKind.Value),
        _ => throw new RuntimeException(Messages.T("runtime.class.char_conversion_invalid", val.Type), ErrorKind.Type),
    };

    internal static RuntimeValue CastToBigInt(RuntimeValue val)
    {
        if (val is IntVal i) return new BigIntVal(i.Value);
        if (val is BigIntVal bi) return bi;
        if (val is StringVal s)
        {
            if (System.Numerics.BigInteger.TryParse(s.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n)) return new BigIntVal(n);
            throw new RuntimeException(Messages.T("runtime.interop.conversion_failed", $"'{s.Value}'", "bigint"), ErrorKind.Value);
        }

        if (val is RealVal f)

            return double.IsNaN(f.Value) || double.IsInfinity(f.Value)
                ? throw new RuntimeException(Messages.T("runtime.interop.conversion_failed", f, "bigint"), ErrorKind.Value)
                : new BigIntVal((System.Numerics.BigInteger)f.Value);
        throw new RuntimeException(Messages.T("runtime.interop.conversion_failed", val.Type, "bigint"), ErrorKind.Type);
    }

    internal static RuntimeValue CastToFraction(RuntimeValue val)
    {

        if (val is IntVal i)
            return FunctionVal.Direct(d =>
                d is not IntVal dd ? throw new RuntimeException(Messages.T("runtime.class.fraction_denominator_needs_int"), ErrorKind.Type)
                : dd.Value != 0 ? new FractionVal(i.Value, dd.Value)
                : throw new RuntimeException(Messages.T("runtime.class.fraction_zero_denominator"), ErrorKind.ZeroDivision));
        if (val is FractionVal f) return f;
        if (val is StringVal s)
        {
            var p = s.Value.Split('/');
            if (p.Length == 2 && int.TryParse(p[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) && int.TryParse(p[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var d) && d != 0)
                return new FractionVal(n, d);
            throw new RuntimeException(Messages.T("runtime.class.fraction_string_invalid", s.Value), ErrorKind.Value);
        }

        throw new RuntimeException(Messages.T("runtime.interop.conversion_failed", val.Type, "fraction"), ErrorKind.Type);
    }

    internal static RuntimeValue CastToBigFraction(RuntimeValue val)
    {
        static System.Numerics.BigInteger GetBi(RuntimeValue v) => v is IntVal i ? i.Value : ((BigIntVal)v).Value;
        if (val is IntVal || val is BigIntVal)
            return FunctionVal.Direct(d =>
                d is not (IntVal or BigIntVal) ? throw new RuntimeException(Messages.T("runtime.class.bigfraction_denominator_needs_int"), ErrorKind.Type)
                : GetBi(d).IsZero ? throw new RuntimeException(Messages.T("runtime.class.bigfraction_zero_denominator"), ErrorKind.ZeroDivision)
                : new BigFractionVal(GetBi(val), GetBi(d)));
        if (val is FractionVal fr) return new BigFractionVal(fr.Num, fr.Den);
        if (val is BigFractionVal bf) return bf;
        throw new RuntimeException(Messages.T("runtime.interop.conversion_failed", val.Type, "bigfraction"), ErrorKind.Type);
    }

    private static BlockVal ExceptionBody()
    {
        var ctor = new NativeClosure("msg", Object, (scope, val) =>
        {
            var self = (ObjectVal)scope.Lookup(ObjectVal.ThisMember).Value;
            var msg = val switch
            {
                VoidVal => "",
                StringVal s => s.Value,
                _ => val.ToString() ?? "",
            };
            self.Scope.DefineOrReplace(MessageMember, new StringVal(msg));
            return self;
        });

        var chunk = new BcChunk
        {
            Source = "<preset>",
            RootEnd = 5,
            Code =
            [
                new BcIns(BcOp.LdCst, 0),
                new BcIns(BcOp.Define, 0, DefineFlags.Preset),
                new BcIns(BcOp.Pop),
                new BcIns(BcOp.LdCst, 1),
                new BcIns(BcOp.Define, 1, DefineFlags.Preset),
            ],
            Lines = [1, 1, 1, 1, 1],
            Cols = [1, 1, 1, 1, 1],
            Consts = [new StringVal(""), ctor],
            Names = [MessageMember, ObjectVal.InitMember],
        };
        return new BlockVal(chunk, new Scope());
    }

    internal const string MessageMember = "Message";

    internal static string? ExceptionMessage(RuntimeValue v)
        => v is ObjectVal { IsClass: false } o && o.ClassType.IsAssignableTo(Exception)
            ? o.Scope.LookupField(MessageMember)?.Value.ToString()
            : null;

    internal static RuntimeValue DefaultValue(ObjectVal type)
    {
        if (type == Int) return IntVal.Of(0);
        if (type == Real) return new RealVal(0);
        if (type == Bool) return BoolVal.False;
        if (type == String) return new StringVal("");
        if (type == Char) return new CharVal('\0');
        if (type == BigInt) return new BigIntVal(0);
        if (type == Fraction) return new FractionVal(0, 1);
        if (type == BigFraction) return new BigFractionVal(0, 1);
        if (type == List) return new ListVal([]);
        if (type == Set) return new SetVal([]);
        if (type == Dict) return new DictVal([]);
        if (type == Function) return EmptyFunction();
        if (type == Continuation) return ContinuationVal.Default;
        throw new RuntimeException(Messages.T("runtime.class.no_default_value", type.DisplayName), ErrorKind.Type);
    }

}
