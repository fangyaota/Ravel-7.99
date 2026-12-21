using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Ravel.Runtime;

public record JsonVal : RuntimeValue
{
    public JToken Token { get; init; }

    public override ObjectVal Type => BuiltinClasses.Json;

    public JsonVal(JToken token, Scope? members = null)
        => Token = token;

    public override string ToString() => Token.ToString(Formatting.None);
}
