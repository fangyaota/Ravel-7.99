namespace Ravel.Runtime;

internal static class FrozenCompare
{
    private const int MaxDepth = 32;

    internal static bool Same(RuntimeValue a, RuntimeValue b, int depth = 0)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is not ObjectVal x || b is not ObjectVal y) return a.Equals(b);
        if (x.GetType() != y.GetType()) return false;
        if (!x.IsFrozen || !y.IsFrozen || depth >= MaxDepth) return ReferenceEquals(a, b);
        return x.FrozenEquals(y, depth + 1);
    }

    internal static int Hash(RuntimeValue v, int depth = 0)
    {
        if (depth >= MaxDepth) return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(v);
        return v is ObjectVal o && o.IsFrozen
            ? o.FrozenHash(depth + 1)
            : v is ObjectVal
                ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(v)
                : v.GetHashCode();
    }

    internal static int Combine(int seed, int value) => (seed * 397) ^ value;

    internal static bool SameSequence(IReadOnlyList<RuntimeValue> a, IReadOnlyList<RuntimeValue> b, int depth)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
            if (!Same(a[i], b[i], depth)) return false;
        return true;
    }

    internal static int HashSequence(IEnumerable<RuntimeValue> items, int depth)
    {
        var h = 17;
        foreach (var item in items) h = Combine(h, Hash(item, depth));
        return h;
    }

    internal static bool SameSet(HashSet<RuntimeValue> a, HashSet<RuntimeValue> b, int depth)
    {
        if (a.Count != b.Count) return false;
        var buckets = new Dictionary<int, List<RuntimeValue>>(b.Count);
        foreach (var other in b)
        {
            var h = Hash(other, depth);
            if (!buckets.TryGetValue(h, out var list)) buckets[h] = list = [];
            list.Add(other);
        }
        foreach (var item in a)
        {
            if (!buckets.TryGetValue(Hash(item, depth), out var list)) return false;
            var hit = false;
            foreach (var other in list)
            {
                if (!Same(item, other, depth)) continue;
                hit = true;
                break;
            }
            if (!hit) return false;
        }
        return true;
    }

    internal static int HashSet(HashSet<RuntimeValue> items, int depth)
    {

        var h = items.Count;
        foreach (var item in items) h += Hash(item, depth);
        return h;
    }

    internal static bool SameDict(Dictionary<RuntimeValue, RuntimeValue> a,
                                  Dictionary<RuntimeValue, RuntimeValue> b, int depth)
    {
        if (a.Count != b.Count) return false;
        var buckets = new Dictionary<int, List<KeyValuePair<RuntimeValue, RuntimeValue>>>(b.Count);
        foreach (var other in b)
        {
            var h = Hash(other.Key, depth);
            if (!buckets.TryGetValue(h, out var list)) buckets[h] = list = [];
            list.Add(other);
        }
        foreach (var kv in a)
        {
            if (!buckets.TryGetValue(Hash(kv.Key, depth), out var list)) return false;
            var found = false;
            foreach (var other in list)
            {
                if (!Same(kv.Key, other.Key, depth)) continue;
                found = true;
                if (!Same(kv.Value, other.Value, depth)) return false;
                break;
            }
            if (!found) return false;
        }
        return true;
    }

    internal static int HashDict(Dictionary<RuntimeValue, RuntimeValue> entries, int depth)
    {
        var h = entries.Count;
        foreach (var kv in entries) h += Combine(Hash(kv.Key, depth), Hash(kv.Value, depth));
        return h;
    }
}
