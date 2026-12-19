namespace Ravel.Extensions;

using System.Xml;
using System.Xml.Linq;
using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

[RavelModule("Native")]
internal static class XmlNative
{
    private static int MaxDepth = 512;

    [RavelFn("XmlMaxDepth")]
    public static RuntimeValue XmlMaxDepth(RuntimeValue a)
    {
        if (a is not VoidVal) MaxDepth = Limit("Xml.MaxDepth", a);
        return IntVal.Of(MaxDepth);
    }

    [RavelFn("XmlParse")]
    public static RuntimeValue XmlParse(RuntimeValue text) => Bad(Messages.T("ext.xml.op_parse"), () =>
    {
        var doc = XDocument.Parse(Text(text, Messages.T("ext.xml.arg_text", "XmlParse")).Value);
        var root = doc.Root ?? throw Fail(Messages.T("ext.xml.no_root"));

        return Node(root, 0) ?? throw Fail(Messages.T("ext.xml.root_not_element"));
    });

    [RavelFn("XmlRender")]
    public static RuntimeValue XmlRender(RuntimeValue node) => Bad(Messages.T("ext.xml.op_render"), () =>
        new StringVal(Build(Dict(node, Messages.T("ext.xml.arg_node", "XmlRender")), 0).ToString()));

    private static RuntimeValue? Node(XNode n, int depth)
    {
        if (depth > MaxDepth)
            throw Fail(Messages.T("xml.too_deep", MaxDepth), ErrorKind.Value);

        return n switch
        {
            XElement e => new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
            {
                [new StringVal("kind")] = new StringVal("element"),
                [new StringVal("name")] = new StringVal(e.Name.LocalName),
                [new StringVal("attrs")] = Attrs(e),
                [new StringVal("kids")] = new ListVal([.. e.Nodes().Select(k => Node(k, depth + 1)).OfType<RuntimeValue>()]),
            }),

            XCData c => TextNode("text", c.Value),
            XText t => TextNode("text", t.Value),
            _ => null,
        };
    }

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

    private static XNode Build(DictVal d, int depth)
    {
        if (depth > MaxDepth)
            throw Fail(Messages.T("xml.too_deep", MaxDepth), ErrorKind.Value);

        if (OptText(d, "kind", "element") == "text") return new XText(OptText(d, "text", ""));

        var name = OptText(d, "name", "");
        if (name.Length == 0) throw Fail(Messages.T("ext.xml.element_unnamed"));

        var e = new XElement(name);
        if (Opt(d, "attrs") is DictVal attrs)
            foreach (var (k, v) in attrs.Entries)
                e.SetAttributeValue(Text(k, Messages.T("ext.xml.arg_attr_name")).Value, Show(v));

        if (Opt(d, "kids") is ListVal kids)
            foreach (var kid in kids.Elements)
                e.Add(Build(Dict(kid, Messages.T("ext.xml.arg_child_node", "XmlRender")), depth + 1));

        return e;
    }

    private static readonly GuardRule[] Faults =
    [
        GuardRule.Keyed(ex => ex is XmlException or FormatException or ArgumentException
            or InvalidOperationException, ErrorKind.Value, "ext.xml.operation_failed"),
    ];

    private static RuntimeValue Bad(string what, Func<RuntimeValue> body) => Guarded(what, body, Faults);
}
