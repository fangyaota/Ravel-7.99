namespace Ravel.Runtime;

/// <summary>
/// 固化容器(<c>!容器</c>)的内容比较。
///
/// 为什么要有这一条:固化之后内容不会再变,于是"同一个"与"同一份内容"是同一件事 ——
/// 这正是用户要的 `<c>![0] == ![0]</c>` 为 true。未固化的容器仍然只按身份比
/// (它随时会变,拿内容当身份会让哈希表当场失灵)。
///
/// 深度上限是防自引用的:列表可以装自己(`a := []; a.Add a`),无限递归会把栈打穿。
/// 超过上限就退回身份比较 —— 这种嵌套已经不在"值"的范畴里了。
/// </summary>
internal static class FrozenCompare
{
    private const int MaxDepth = 32;

    /// <summary>两个值是否"同一份内容"。非固化容器走身份。</summary>
    internal static bool Same(RuntimeValue a, RuntimeValue b, int depth = 0)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is not ObjectVal x || b is not ObjectVal y) return a.Equals(b);
        if (x.GetType() != y.GetType()) return false;
        if (!x.IsFrozen || !y.IsFrozen || depth >= MaxDepth) return ReferenceEquals(a, b);
        return x.FrozenEquals(y, depth + 1);
    }

    /// <summary>与 <see cref="Same"/> 同一口径的哈希:相等的一定同哈希。</summary>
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

    /// <summary>列表/序列:逐格比。</summary>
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

    /// <summary>集合:不看顺序(它本来就是无序的),两边互相包含即可。</summary>
    internal static bool SameSet(HashSet<RuntimeValue> a, HashSet<RuntimeValue> b, int depth)
    {
        if (a.Count != b.Count) return false;
        foreach (var item in a)
        {
            var hit = false;
            foreach (var other in b)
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
        // 无序:把每格的哈希加进来(加法与顺序无关),条数也掺进去。
        var h = items.Count;
        foreach (var item in items) h += Hash(item, depth);
        return h;
    }

    /// <summary>字典:键集合与对应的值都要一样。</summary>
    internal static bool SameDict(Dictionary<RuntimeValue, RuntimeValue> a,
                                  Dictionary<RuntimeValue, RuntimeValue> b, int depth)
    {
        if (a.Count != b.Count) return false;
        foreach (var kv in a)
        {
            var found = false;
            foreach (var other in b)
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
