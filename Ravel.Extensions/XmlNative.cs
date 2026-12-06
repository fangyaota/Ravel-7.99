namespace Ravel.Extensions;

using System.Xml;
using System.Xml.Linq;
using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

[RavelModule("Native")]
internal static class XmlNative
{
    [RavelFn("XmlParse")]
    public static RuntimeValue XmlParse(RuntimeValue text) => Bad("解析 XML", () =>
    {
        var doc = XDocument.Parse(Text(text, "XmlParse 的文本").Value);
        var root = doc.Root ?? throw Fail("这段 XML 没有根元素");

        return Node(root) ?? throw Fail("这段 XML 的根不是元素");
    });

    [RavelFn("XmlRender")]
    public static RuntimeValue XmlRender(RuntimeValue node) => Bad("渲染 XML", () =>
        new StringVal(Build(Dict(node, "XmlRender 的节点")).ToString()));

    private static RuntimeValue? Node(XNode n) => n switch
    {
        XElement e => new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
        {
            [new StringVal("kind")] = new StringVal("element"),
            [new StringVal("name")] = new StringVal(e.Name.LocalName),
            [new StringVal("attrs")] = Attrs(e),
            [new StringVal("kids")] = new ListVal([.. e.Nodes().Select(Node).OfType<RuntimeValue>()]),
        }),

        XCData c => TextNode("text", c.Value),
        XText t => TextNode("text", t.Value),
        _ => null,
    };

    private static RuntimeValue TextNode(string kind, string value)
        => new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
        {
            [new StringVal("kind")] = new StringVal(kind),
            [new StringVal("text")] = new StringVal(value),
        });

    private static DictVal Attrs(XElement e)
        => new(e.Attributes().Where(a => !a.IsNamespaceDeclaration).ToDictionary(
            a => (RuntimeValue)new StringVal(a.Name.LocalName),
            a => (RuntimeValue)new StringVal(a.Value)));

    private static XNode Build(DictVal d)
    {
        if (OptText(d, "kind", "element") == "text") return new XText(OptText(d, "text", ""));

        var name = OptText(d, "name", "");
        if (name.Length == 0) throw Fail("XmlRender: 元素没有名字");

        var e = new XElement(name);
        if (Opt(d, "attrs") is DictVal attrs)
            foreach (var (k, v) in attrs.Entries)
                e.SetAttributeValue(Text(k, "属性名").Value, Show(v));

        if (Opt(d, "kids") is ListVal kids)
            foreach (var kid in kids.Elements)
                e.Add(Build(Dict(kid, "XmlRender 的子节点")));

        return e;
    }

    private static RuntimeValue Bad(string what, Func<RuntimeValue> body)
    {
        try
        {
            return body();
        }
        catch (Exception ex) when (ex is XmlException or FormatException or ArgumentException
                                   or InvalidOperationException)
        {

            throw Fail($"{what}失败: {ex.Message}");
        }
    }
}
