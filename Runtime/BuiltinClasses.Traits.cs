namespace Ravel.Runtime;

internal static partial class BuiltinClasses
{
    // 这个文件只管**读**:给定一个值或一个类型,问"它实现了谁""这个成员该转发到哪儿"。
    // 写那一侧(造接口、登记 `impl` / `use`、`Dispose` 作废、发 `impl$id`)在
    // `BuiltinClasses.Interfaces.cs`。
    //
    // 查询有缓存(`Interpreter.HasTraitMemo`),而登记随时会变 —— 所以缓存挂一个版本号:
    // 写侧每改一次登记就 `BumpRegistry()`,读侧发现版本对不上就整批丢掉。
    // 版本号放这一侧,是因为只有读侧认它;写侧只管撞一下。

    private static int Generation(ObjectVal impl)
        => impl.Scope.LookupField(GenerationMember)?.Value is IntVal g ? g.Value : 0;

    private static bool IsLiveEntry(RuntimeValue entry, out ObjectVal impl)
    {
        impl = null!;
        if (entry is not ListVal e || e.Elements.Count < 2) return false;
        if (e.Elements[0] is not ObjectVal o) return false;
        impl = o;
        return e.Elements[1] is IntVal g && g.Value == Generation(o);
    }

    private static IEnumerable<ObjectVal> LiveImplementations(Interpreter interp)
    {
        for (var s = interp.CurrentScope; s != null; s = s.Parent)
        {
            if (s.LookupField(UseRegMember)?.Value is not ListVal reg) continue;

            for (var i = reg.Elements.Count - 1; i >= 0; i--)
                if (IsLiveEntry(reg.Elements[i], out var impl))
                    yield return impl;
        }
    }

    internal static TraitHit? TraitSlot(Interpreter interp, RuntimeValue receiver, string name,
                                        bool allowPlain = false)
    {
        // `instance` 是机制自己那条槽,不进"`u.x` 能读到什么"(见 InstanceMember 的说明)。
        // 槽体里读的是**裸名字**,词法链直接命中实现 scope,不走这儿。
        if (name == InstanceMember) return null;
        // 常规查找先说话:就是"这个值能读到哪些成员"(`MemberScope`)——对象是"自己那层 +
        // 类型的成员工厂",**标量借的正是同一个视图**(它们不是 ObjectVal、没有自己那层,
        // `MemberScope` 对它们就是 `Type.Members`)。
        if (receiver.MemberScope.LookupField(name) != null) return null;

        foreach (var impl in LiveImplementations(interp))
        {
            if (impl.Scope.LookupField(TargetMember)?.Value is not ObjectVal target) continue;
            if (!receiver.Type.IsAssignableTo(target)) continue;

            var slot = impl.Scope.LookupField(name);
            if (slot == null) continue;                             // 这个实现没这个名字 → 试下一个

            // **`by` 槽**:得绑接收者(实现身上不存"当前实例",见 `Activate`)
            if (slot.HasAttr(Attr.By)) return new TraitHit(impl, receiver, slot);

            // **普通成员**(接口体里写的函数 / 字段)—— 2026-10-06 起也转发。
            // 但只在 `allowPlain` 那条路上:**成员访问**要它,而**运算符**那条不要 ——
            // 运算符的协议是"槽的值是个 property,getter/setter 两头",普通成员给不出
            // (它是一份现成的值,见 `lib/iterator.rav` 里 `by + := property …` 那个写法)。
            //
            // 两道闸拦**引擎自己装的**:`target` / `generation` / `impl$id` / `*$active`
            // 是"这次服务谁、是哪个实现"那一套,漏出去就是让用户拿内部状态当成员使。
            // 后三个早就标着 `Unreadable`("别读"的记号),`target` 这一笔补上;
            // `IsMethodName` 再排掉 `this` / `block` / `parent` 那几个。
            if (allowPlain && ObjectVal.IsMethodName(name) && !slot.HasAttr(Attr.Unreadable))
                return new TraitHit(impl, receiver, slot);
            continue;
        }

        return null;
    }

    internal static PropertyVal Activate(Interpreter interp, in TraitHit hit)
    {
        // 不是 property(`by v := 5` 那种用错)就在这一句上报出来,措辞和普通 by 成员一条路
        var prop = interp.SlotProperty(hit.Slot.Value, hit.Slot.Name);

        // getter 和 setter 通常写在同一个 `property g s` 里、捕的是同一个作用域 —— 那就共用一层激活格;
        // 不是同一个就各开一层,各自保住自己的名字解析链(只多出激活格那两层)
        var getterChain = CaptureOf(prop.Getter);
        var shared = getterChain != null && ReferenceEquals(getterChain, CaptureOf(prop.Setter))
            ? Activation(getterChain, hit)
            : null;

        return prop with
        {
            Getter = ActivateFn(prop.Getter, shared, hit),
            Setter = ActivateFn(prop.Setter, shared, hit),
            Var = null,                                  // 副本不再挂在哪个变量上(`Attrs ()` 用不到了)
        };
    }

    internal static RuntimeValue BindPlain(in TraitHit hit)
        => hit.Slot.Value is FunctionVal f ? ActivateFn(f, null, hit) : hit.Slot.Value;

    private static FunctionVal ActivateFn(FunctionVal f, Scope? shared, in TraitHit hit)
    {
        var chain = CaptureOf(f);
        if (chain == null) return f;

        var act = shared ?? Activation(chain, hit);
        return f switch
        {
            LambdaVal lam => lam with { CaptureScope = act },
            BlockVal blk => blk with { CaptureScope = act },
            _ => f,
        };
    }

    private static Scope Activation(Scope chain, in TraitHit hit)
    {
        var act = new Scope(chain);
        act.Define(InstanceActiveMember, hit.Receiver);
        act.Define(ImplActiveMember, ImplId(hit.Impl)).SetAttr(Attr.Unreadable);
        return act;
    }

    private static Scope? CaptureOf(FunctionVal f) => f switch
    {
        LambdaVal lam => lam.CaptureScope,
        BlockVal blk => blk.CaptureScope,
        _ => null,
    };

    internal static RuntimeValue Implements(Interpreter interp, ObjectVal cls)
    {
        var found = new List<RuntimeValue>();

        // `IValue` 不走**登记表** —— 它在 `ClassVal.IsValueLike` 那格**索引**里
        // (见 `BuiltinClasses.SealBuiltins`:它封了,内置那 10 条 `impl` 撤了)。
        // 不问它一句的话,`int.GetImplements ()` 会把 IValue 漏掉,和 `HasTrait` 说的对不上。
        if (cls is ClassVal self && self.IsValueLike)
            found.AddRange(InterfaceClosure(IValue));

        foreach (var impl in LiveImplementations(interp))
        {
            if (impl.Scope.LookupField(TargetMember)?.Value is not ObjectVal target) continue;
            if (!cls.IsAssignableTo(target)) continue;

            // 实现了子接口就等于实现了它的父接口(照 C#):把闭包里的接口都列上
            foreach (var face in InterfaceClosure(impl.Type))
                if (!found.Any(x => ReferenceEquals(x, face)))
                    found.Add(face);
        }

        return new ListVal(found);
    }

    private static List<ObjectVal> InterfaceClosure(ObjectVal type)
    {
        var found = new List<ObjectVal>();
        for (var t = type; t != null; t = t.Parent)
        {
            if (t.Type.IsAssignableTo(Interface) && !found.Any(x => ReferenceEquals(x, t)))
                found.Add(t);
            if (t.Parent == t) break;
        }

        return found;
    }

    internal static RuntimeValue Implementors(Interpreter interp, ObjectVal trait)
    {
        var found = new List<RuntimeValue>();

        // `IValue` 这一支同样走**索引**(和上面 `Implements` 那条对称)。判据用
        // `IValue.IsAssignableTo (trait)` 而不是 `trait == IValue`:`IValue` 那个实现的 trait
        // 是 IValue,而它的**闭包**里有 `BaseInterface` —— 照登记表那条路,问
        // `BaseInterface.GetImplementors ()`(和 `object`)本来也问得出它们,别让索引这一支漏。
        if (IValue.IsAssignableTo(trait))
            foreach (var t in AllTypes)
                if (t.IsValueLike && !found.Any(x => ReferenceEquals(x, t)))
                    found.Add(t);

        foreach (var impl in LiveImplementations(interp))
        {
            // 实现子接口的也算这个接口的实现者(照 C#:`IEnumerable` 的实现者里有谁实现了子接口)
            if (!impl.Type.IsAssignableTo(trait)) continue;
            if (impl.Scope.LookupField(TargetMember)?.Value is not ObjectVal target) continue;
            if (found.Any(x => ReferenceEquals(x, target))) continue;
            found.Add(target);
        }

        return new ListVal(found);
    }

    internal static bool HasTrait(Interpreter interp, ObjectVal cls, ObjectVal trait)
    {
        // `IValue` 是**内置接口**,它的"谁实现了"就是 `ClassVal.IsValueLike` 那格**索引** ——
        // 写那一格的有两处:引擎给内置那 10 个值类型(`BuiltinClasses.SealBuiltins`),
        // 和插件的 `[RavelClass(Implements = "IValue")]`(见 `PluginApi`)。
        // **Ravel 侧那条口子没了** —— IValue 封了,用户 `impl` 不进来(那正是"名单引擎说了算")。
        // 走索引有两个好处:O(1),而且 `dict.At` 那条**没有解释器**的路问得了同一个答案(见 `CanBeKey`)。
        if (ReferenceEquals(trait, IValue)) return cls is ClassVal c && c.IsValueLike;

        // **只在链上没有作用域级登记时才敢缓存** —— 那时答案只由全局那批 `impl` 决定,
        // 而 `impl` 是稳定的(改不了,除非再来一条,那会动版本号)。
        // 有过一次 `use` 就整个关掉(见 `Interpreter.SawScopedUse`):`use` 的可见性随作用域走,
        // 要缓存它得先能知道"作用域何时离开",那要动推/弹作用域那条路 —— 不值当。
        //
        // 缓存和那个标记都**挂在解释器上**,不是静态的:一个进程里跑多个解释器是常态
        // (每个用例一个),而 `use` 登记进的是**那个解释器**的作用域 —— 静态的话
        // A 的答案会漏给 B。
        if (interp.SawScopedUse) return HasTraitSlow(interp, cls, trait);

        var v = _registryVersion;
        if (interp.HasTraitMemoVersion != v)
        {
            interp.HasTraitMemo.Clear();
            interp.HasTraitMemoVersion = v;
        }

        if (interp.HasTraitMemo.TryGetValue((cls, trait), out var hit)) return hit;

        var r = HasTraitSlow(interp, cls, trait);
        interp.HasTraitMemo[(cls, trait)] = r;
        return r;
    }

    private static bool HasTraitSlow(Interpreter interp, ObjectVal cls, ObjectVal trait)
    {
        foreach (var impl in LiveImplementations(interp))
            // **精确匹配那个接口**,不走 `IsAssignableTo`。
            //
            // 从前走 `IsAssignableTo` 是对的:接口那时靠**父**继承,子接口不但 `<: 父`,
            // 连父的**槽**也一起沿链跑出来 —— 所以"实现了子接口"确实等于"实现了父接口",
            // 类型和成员一次给全。
            //
            // 现在接口之间只剩**要求**:`<:` 照着要求走(`IList <: IEnumerable` 成立),
            // 但**槽不并** —— 实现者得自己再登记一条 `impl (IEnumerable X { … })`,
            // 成员才在。这一格问的正是"**有没有那条实现**"(造实现的前置条件、
            // `x : IEnumerable` 收不收得下都看它),所以只能是精确匹配:
            // 松成 `<:` 的话,只写了 `impl (IList X {})` 也会被当成"实现了 IEnumerable",
            // 而 `x.GetEnumerator` **没有** —— 报错会挪到调用处,说不清是哪儿缺的。
            if (impl.Type == trait
                && impl.Scope.LookupField(TargetMember)?.Value is ObjectVal target
                && cls.IsAssignableTo(target))
                return true;

        return false;
    }

    private static int _registryVersion;

    private static void BumpRegistry() => _registryVersion++;
}

internal readonly record struct TraitHit(ObjectVal Impl, RuntimeValue Receiver, Variable Slot);
