namespace Ravel.Runtime;

public sealed class RList<T>
{
    public static readonly RList<T> Empty = new();

    public readonly T Head = default!;
    public readonly RList<T> Tail = null!;
    public readonly int Count;

    private T[]? _items;

    private RList()
    {
        Count = 0;
    }

    private RList(T head, RList<T> tail)
    {
        Head = head;
        Tail = tail;
        Count = tail.Count + 1;
    }

    public RList<T> Add(T v) => new(v, this);

    public T At(int i)
    {
        if ((uint)i >= (uint)Count) return Head;
        return Items()[i];
    }

    public T Last => Head;

    private T[] Items()
    {
        var items = _items;
        if (items is not null) return items;
        var made = new T[Count];
        var c = this;
        for (var k = Count - 1; k >= 0; k--)
        {
            made[k] = c.Head;
            c = c.Tail;
        }

        _items = made;
        return made;
    }
}
