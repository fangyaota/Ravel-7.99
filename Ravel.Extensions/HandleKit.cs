namespace Ravel.Extensions;

using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

internal sealed class HandleIds
{
    private readonly object _sync = new();
    private int _next;

    public int Take()
    {
        lock (_sync) return ++_next;
    }
}

internal static class HandleKit<T> where T : class
{
    private static readonly Dictionary<int, T> Live = [];
    private static readonly object Sync = new();
    private static readonly HandleIds Own = new();

    public static int Add(T value) => Add(Own, value);

    public static int Add(HandleIds ids, T value)
    {
        var id = ids.Take();
        lock (Sync) Live[id] = value;
        return id;
    }

    public static bool TryGet(int id, out T value)
    {
        lock (Sync) return Live.TryGetValue(id, out value!);
    }

    public static T Get(int id) => TryGet(id, out var value)
        ? value
        : throw Fail(Messages.T("runtime.handle.closed", id));

    public static bool Remove(int id, out T value)
    {
        lock (Sync) return Live.Remove(id, out value!);
    }
}
