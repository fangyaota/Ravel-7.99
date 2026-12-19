using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Ravel.Runtime;

internal static partial class BuiltinClasses
{
    internal static JToken ToJson(RuntimeValue v, int depth = 0)
    {
        if (depth > Limits.MaxJsonDepth)
            throw new RuntimeException(Messages.T("runtime.json.nesting_too_deep", Limits.MaxJsonDepth), ErrorKind.Value);

        return v switch
        {
            DictVal d => new JObject(d.Entries.Select(kv =>
                new JProperty(((StringVal)kv.Key).Value, ToJson(kv.Value, depth + 1)))),
            ListVal l => new JArray(l.Elements.Select(x => ToJson(x, depth + 1))),
            SetVal s => new JArray(s.Elements.Select(x => ToJson(x, depth + 1))),
            IntVal i => new JValue(i.Value),
            RealVal f when double.IsFinite(f.Value) => new JValue(f.Value),
            RealVal f => throw new RuntimeException(Messages.T("runtime.json.non_finite", f.Value), ErrorKind.Value),
            BigIntVal b => new JValue(b.Value),
            StringVal s => new JValue(s.Value),
            CharVal c => new JValue(c.Value.ToString()),
            BoolVal b => new JValue(b.Value),
            VoidVal => JValue.CreateNull(),
            _ => throw new RuntimeException(Messages.T("runtime.json.value_not_representable", v.Type), ErrorKind.Value),
        };
    }

    private static RuntimeValue CastToJson(RuntimeValue v)
        => v is JsonVal j ? j : new JsonVal(ToJson(v));

    internal static RuntimeValue FromJson(JToken t) => t switch
    {
        JObject o => new DictVal(o.Properties().ToDictionary(
            p => (RuntimeValue)new StringVal(p.Name), p => FromJson(p.Value))),
        JArray a => new ListVal([.. a.Select(FromJson)]),
        JValue v => v.Type switch
        {
            JTokenType.Integer => AsInt(v.Value),
            JTokenType.Float => new RealVal(Convert.ToDouble(v.Value)),
            JTokenType.String => new StringVal(v.Value as string ?? ""),
            JTokenType.Boolean => new BoolVal(v.Value is true),
            JTokenType.Null or JTokenType.Undefined => VoidVal.Instance,
            _ => throw new RuntimeException(Messages.T("runtime.json.extract_unsupported", v.Type), ErrorKind.Value),
        },
        _ => throw new RuntimeException(Messages.T("runtime.json.extract_unsupported", t.Type), ErrorKind.Value),
    };

    private static RuntimeValue AsInt(object? o) => o switch
    {
        int i => IntVal.Of(i),
        long l => l is >= int.MinValue and <= int.MaxValue ? IntVal.Of((int)l) : new BigIntVal(l),
        ulong u => u <= int.MaxValue ? IntVal.Of((int)u) : new BigIntVal(u),
        System.Numerics.BigInteger bi => bi >= int.MinValue && bi <= int.MaxValue
            ? IntVal.Of((int)bi) : new BigIntVal(bi),
        _ => throw new RuntimeException(Messages.T("runtime.json.extract_unknown_integer", o), ErrorKind.Value),
    };

    private static JsonVal ParseJson(string text)
    {
        using var reader = new JsonTextReader(new StringReader(text))
        {
            DateParseHandling = DateParseHandling.None,
            FloatParseHandling = FloatParseHandling.Double,
        };
        try
        {
            var token = JToken.ReadFrom(reader);
            EnsureFinite(token);
            if (reader.Read())
                throw new RuntimeException(Messages.T("runtime.json.trailing_content"), ErrorKind.Value);
            return new JsonVal(token);
        }
        catch (JsonReaderException ex)
        {

            throw new RuntimeException(
                Messages.T("runtime.json.parse_error",ex.LineNumber + 1,ex.LinePosition + 1), ErrorKind.Value);
        }
    }

    private static void EnsureFinite(JToken t)
    {
        if (t is JValue self) CheckFinite(self);
        else if (t is JContainer c)
            foreach (var v in c.DescendantsAndSelf())
                if (v is JValue jv) CheckFinite(jv);
    }

    private static void CheckFinite(JValue v)
    {
        if (v.Type == JTokenType.Float && v.Value is double d && !double.IsFinite(d))
            throw new RuntimeException(Messages.T("runtime.json.non_finite", d), ErrorKind.Value);
    }

    internal static string WriteJson(JToken t, int? indent)
    {
        if (indent is not { } n) return t.ToString(Formatting.None);

        using var sw = new StringWriter();
        using (var w = new JsonTextWriter(sw)
        {
            Formatting = Formatting.Indented,
            Indentation = n,
            IndentChar = ' ',
        })
        {
            t.WriteTo(w);
        }

        return sw.ToString();
    }

    internal static JsonVal JsonOf(RuntimeValue v) => new(ToJson(v));

    private static void RegisterJsonMethods()
    {

        ClassSideMember(Json, "FromString",
            new BuiltinMethodVal((_, a) => ParseJson(TextArg(a, "Json.FromString"))));

    }

    internal static List<string> KeysOf(JsonVal j) => j.Token is JObject o
        ? [.. o.Properties().Select(p => p.Name)]
        : throw new RuntimeException(Messages.T("runtime.json.needs_kind", "Json.Keys", Messages.T("runtime.what.type_object"), j.Token.Type), ErrorKind.Type);

    internal static JObject ObjOf(RuntimeValue s, string what) => ((JsonVal)s).Token as JObject
        ?? throw new RuntimeException(Messages.T("runtime.json.needs_kind", $"Json.{what}", Messages.T("runtime.what.type_object"), ((JsonVal)s).Token.Type), ErrorKind.Type);

    internal static JArray ArrOf(RuntimeValue s, string what) => ((JsonVal)s).Token as JArray
        ?? throw new RuntimeException(Messages.T("runtime.json.needs_kind", $"Json.{what}", Messages.T("runtime.what.array"), ((JsonVal)s).Token.Type), ErrorKind.Type);

    internal static int InRange(RuntimeValue s, int i, string what)
    {
        var n = ((JArray)((JsonVal)s).Token).Count;
        if (i < 0 || i >= n)
            throw new RuntimeException(Messages.T("runtime.shared.index_out_of_range", what, Messages.T("runtime.what.index", i), n), ErrorKind.Index);
        return i;
    }

    internal static JToken ToToken(RuntimeValue v) => v is JsonVal j ? j.Token : ToJson(v);
}
