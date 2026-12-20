namespace Ravel.Runtime;

public static class Attr
{
    public const string Readonly = "readonly";
    public const string Public = "public";
    public const string Private = "private";
    public const string Protected = "protected";
    public const string Internal = "internal";
    public const string Outdated = "outdated";
    public const string Unreadable = "unreadable";
    public const string By = "by";
    public const string Core = "core";

    public const string NoShadow = "no-shadow";

    public const string Local = "local";

    public static readonly IReadOnlySet<string> All = new HashSet<string>
    {
        Readonly, Public, Private, Protected, Internal, Outdated, Unreadable, By, Core, Local,
    };
}

public static class DefineFlags
{
    public const int Preset = 1;
    public const int Named = 2;
    public const int Readonly = 1 << 2;
    public const int Public = 1 << 3;
    public const int Private = 1 << 4;
    public const int Protected = 1 << 5;
    public const int Internal = 1 << 6;
    public const int Outdated = 1 << 7;
    public const int Unreadable = 1 << 8;
    public const int By = 1 << 9;
    public const int Core = 1 << 10;
    public const int Local = 1 << 11;
    public const int NoShadow = 1 << 12;

    public static readonly (int Bit, string Name)[] Attrs =
    [
        (Readonly, Attr.Readonly), (Public, Attr.Public), (Private, Attr.Private),
        (Protected, Attr.Protected), (Internal, Attr.Internal), (Outdated, Attr.Outdated),
        (Unreadable, Attr.Unreadable), (By, Attr.By), (Core, Attr.Core),
        (Local, Attr.Local), (NoShadow, Attr.NoShadow),
    ];

    public static int Of(string name) => name switch
    {
        Attr.Readonly => Readonly,
        Attr.Public => Public,
        Attr.Private => Private,
        Attr.Protected => Protected,
        Attr.Internal => Internal,
        Attr.Outdated => Outdated,
        Attr.Unreadable => Unreadable,
        Attr.By => By,
        Attr.Core => Core,
        Attr.Local => Local,
        Attr.NoShadow => NoShadow,
        _ => throw new InvalidOperationException("未知属性：" + name),
    };
}
