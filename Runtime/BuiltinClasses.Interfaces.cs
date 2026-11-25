namespace Ravel.Runtime;

internal static partial class BuiltinClasses
{
    // `Interface`(接口的权威名,小写别名 `interface` 在 predefined.rav;parent 是 `type`,
    // 所以它也是类,而它造的类(接口)同样进类型树)和别的内置类一起声明在 BuiltinClasses.cs。
    //
    // 这个文件只管**写**:造接口、登记实现(`impl` / `use`)、作废(`Dispose`)、发 `impl$id`。
    // **读**那一侧(问"这个值实现了什么""成员该转发到哪儿"、以及查询缓存的版本号)
    // 在 `BuiltinClasses.Traits.cs`。两边都往 `_registryVersion` 上动,所以版本号只留一份,
    // 跟着读侧走 —— 写侧每改一次登记,读侧的缓存就整批作废。

    internal const string InstanceMember = "instance";
    internal const string InstanceActiveMember = "instance$active";
    internal const string ImplActiveMember = "impl$active";
    internal const string ImplIdMember = "impl$id";
    internal const string TargetMember = "target";
    internal const string GenerationMember = "generation";
    internal const string UseRegMember = "use$impls";
    internal const string DisposeMember = "Dispose";

    private static void InstallInterfaceInit()
    {
        // ── ① 工厂的那份:挂在 `Interface` 的类体上,`interface …` 那下就是在实例化它 ──
        // 造一个新接口,三种写法:
        //     interface { … }          —— 不要求
        //     interface 某接口 { … }    —— **一个要求**
        //     interface [A B] { … }    —— 一串要求
        //
        // **接口之间没有"父"这一说了** —— 那一段语法连根去掉,一律要求(见 BuildInterface)。
        //
        // 这里**不需要**判"谁在造":走得进这个类体的只有 `interface …` 一种写法。
        // 顺序是载荷:**要求表在最前**,不然那张 List 会掉进"一个要求"那支。
        // 从前靠 `Alternate` 逐支试,现在看一眼参数直接选。
        // 顺序是载荷:**要求表在最前**,类(`Function` 的子类)排在代码块前面。
        BuiltinCtor(Interface, new NativeClosure("_", Object, (scope, param) => param switch
        {
            ListVal rs => FunctionVal.From(body => BuildInterface(scope, Requirements(rs), body)),

            ObjectVal { IsClass: true } of when of.Type.IsAssignableTo(Interface)
                => FunctionVal.From(body => BuildInterface(scope, [of], body)),

            // 是类但不是接口:说清该写成"某个接口 那个类 { … }",别掉进下面那条通用兜底
            ObjectVal { IsClass: true } of => throw new RuntimeException(
                $"`interface` 后面只能跟接口（一个要求：`interface 某接口 {{ … }}`）"
                + $"或一张要求表（`interface [A B] {{ … }}`）—— {of} 是个类；"
                + "要给某个类实现接口就写成 `某个接口 那个类 { … }`", ErrorKind.Type),

            FunctionVal => BuildInterface(scope, [], param),

            _ => throw new RuntimeException(
                "`interface` 后面要跟一个代码块（`interface { … }`）、一个接口（一个要求，"
                + "`interface 某接口 { … }`）或一张要求表（`interface [A B] { … }`），"
                + $"得到 {param.Type}", ErrorKind.Argument),
        }));

        // ── ② 接口那一支的那份:挂在 `BaseInterface` 的类体上,所有接口(它的子类)继承 ──
        // 干的事完全不同:**造实现**。`某接口 某个类 { … }` 是实例化那个接口,而"谁在被实例化"
        // 就是造出来的实现 —— 推 `ImplMake` 帧,把**实现块**跑在它身上。
        //
        // 接口那几层类体**不在这儿跑**:实例化那趟(`StepClassInit`)已经沿链跑进这个对象的
        // scope 了(普通类一个规矩)。这里只把**实现块**追加进去(先摆槽、再换槽),所以传下去的是
        // **那个对象**本身(不是它的类型):帧里要往它身上装 `target`/`generation`/`instance`。
        //
        // 同样不判"谁在造":走得进这个类体的,永远是某个**接口对象**被应用。
        // **第三个参数(实现体)声明成 `Block`** —— 控制帧从前按个数收、不查类型,这一格是
        // 头一处给它带上声明类型的(见 `ControlFunction.Declared`)。于是:
        //   * `impl (某个接口 某个类 { … })` —— 块本来就是 `Block`(`BlockVal.Type`);
        //   * `impl (某个接口 某个类 default)` —— `default` 的型是 `Every`(底类型),收得下,
        //     意思是"空体"(在 `StepImplMake` 里认);
        //   * 别的(`5`、一个 lambda…)当场拒收,报「参数 '实现体' 需要 Block，得到 Integer」。
        BuiltinCtor(BaseInterface, new NativeClosure("_", Object, (scope, param) => param switch
        {
            ObjectVal { IsClass: true } of => new ControlFunction(ControlKind.ImplMake, 3,
                    RList<RuntimeValue>.Empty.Add(scope.Lookup(ObjectVal.ThisMember).Value).Add(of))
                { Declared = [null, null, ("实现体", Block)] },

            _ => throw new RuntimeException(
                "造实现要写成 `某个接口 那个类 { … }`（接口后面跟一个**类对象**），"
                + $"得到 {param.Type}", ErrorKind.Argument),
        }));

        // `IValue` 是内置接口、**没走 `Install`**,所以类体不会从 `BaseInterface` 那儿
        // 继承过来(继承发生在 `Install` 那一趟)—— 直接借它那份。
        // 没有它,`impl (IValue int { … })` 会报「类型 IValue 不能作为构造器调用」。
        IValue.ClassBody = BaseInterface.ClassBody;

        // `Dispose` 不再在这儿标一条:`IValue` 是**内置接口**、不在 `BuildInterface` 那条路上走,
        // 而如今所有接口共用**一份**成员(`BaseInterface` 的成员工厂,
        // 见 `Runtime/Members/InterfaceMembers.cs`),`Install` 会把那份按引用传下来。
        // (`IValue` 那份要单独指过去 —— `Link` 只接类树,不接 `Members`。)
    }

    private static List<ObjectVal> Requirements(ListVal list)
    {
        var reqs = new List<ObjectVal>();
        for (var i = 0; i < list.Elements.Count; i++)
        {
            if (list.Elements[i] is not ObjectVal { Type: var meta } o || !meta.IsAssignableTo(Interface))
                throw new RuntimeException(Messages.T("runtime.class.requirement_not_interface",i + 1), ErrorKind.Type);
            reqs.Add(o);
        }

        return reqs;
    }

    private static RuntimeValue BuildInterface(Scope scope, List<ObjectVal> requires, RuntimeValue body)
    {
        if (body is not BlockVal blk)
            throw new RuntimeException(Messages.T("runtime.class.interface_body_not_block", body.Type), ErrorKind.Argument);

        var trait = Install(scope, BaseInterface, blk);

        if (requires.Count > 0)
        {
            trait.Requires = requires;
            trait.Scope.DefineOrReplace(ObjectVal.RequiresMember, new ListVal([.. requires]))
                .SetAttr(Attr.Unreadable);
        }

        // `impl.Dispose ()` 挂在**接口**上:所有实现共用一份,不必每个实现塞一个闭包。
        // 那一份现在在 `BaseInterface` 的成员工厂里(`Runtime/Members/InterfaceMembers.cs`),
        // 接口由 `Install` 造成、`Members` 按引用从父接下 —— 所以这儿不必再挂。
        //
        // 它仍是 ISelfBinding 的内置方法:读成员时才绑接收者,于是 self 就是
        // **拿到的那个实现** —— `Copy ()` / `with` 出来的副本绑的是它自己,不会误伤原件。
        return trait;
    }

    internal static void FinishImplementation(Interpreter interp, ObjectVal impl, ObjectVal target)
    {
        // `Unreadable`:引擎内部那几格之一 —— **别转发**(见 `TraitSlot` 里那两道闸)
        impl.Scope.Define(TargetMember, target).SetAttr(Attr.Unreadable);
        impl.Scope.Define(GenerationMember, IntVal.Of(0)).SetAttr(Attr.Unreadable);
        // `this` 用 OrReplace:这个对象是**实例化那趟**造的(`StepClassInit` 已经绑过 `this`),
        // 实现帧只是在它身上继续装填。
        impl.Scope.DefineOrReplace(ObjectVal.ThisMember, impl);
        InstallInstance(interp, impl);
    }

    private static void InstallInstance(Interpreter interp, ObjectVal impl)
    {
        if (impl.Scope.LookupField(InstanceMember) != null)
            throw new RuntimeException(Messages.T("runtime.class.interface_reserved_slot_name", impl.Type.DisplayName, InstanceMember), ErrorKind.Argument);

        var id = ImplId(impl);
        var getter = new NativeClosure(InstanceMember, Object, (scope, _) =>
            interp.ActiveInstance(scope, id.Value) ?? throw new RuntimeException(
                "`instance` 只在实现体的槽里有效：此刻没有正在被服务的实例"
                + "（它指的是「这一次调用在服务谁」，离开那次调用就没有了）", ErrorKind.Name));
        var setter = new NativeClosure(InstanceMember, Object, (_, _) => throw new RuntimeException(
            "`instance` 是只读的：它由引擎指到这一次服务的实例，不能赋值", ErrorKind.Access));

        var vr = impl.Scope.Define(InstanceMember, new PropertyVal(getter, setter));
        vr.SetAttr(Attr.By);
        vr.SetAttr(Attr.Readonly);
        // protected:它是**实现这一族**的东西 —— `im.instance` / `by im.instance` 从外面碰就报
        // 「变量 'instance' 是受保护的」,而实现自己的代码(槽体、辅助函数)照旧读得到
        // (`CheckFieldAccess` 那条"当前作用域链上有个 this 就是本族"的判据)。
        // **不是**拿它取代 `TraitSlot` 那道名字闸:`u.instance` 的意义是"u 身上没这个成员",
        // 那句话由闸给;访问控制管的是"实现身上有、但外面别碰"(两道各管一半)。
        vr.SetAttr(Attr.Protected);
    }

    private static int _implCount;

    private static IntVal ImplId(ObjectVal impl)
    {
        if (impl.Scope.LookupField(ImplIdMember)?.Value is IntVal had) return had;

        var id = IntVal.Of(++_implCount);
        impl.Scope.Define(ImplIdMember, id).SetAttr(Attr.Unreadable);
        return id;
    }

    internal static RuntimeValue Use(Interpreter interp, RuntimeValue v, Scope into, string caller)
    {
        if (v is not ObjectVal impl || impl.Scope.LookupField(TargetMember)?.Value is not ObjectVal)
            throw new RuntimeException(Messages.T("runtime.class.expected_implementation", v.Type), ErrorKind.Type);
        // `use` 是**作用域级**的(登记进 `into` = 调用点当前作用域),`impl` 登记进全局 ——
        // 只有前者会让"当前作用域链"影响答案,于是只有它要关掉缓存
        if (!ReferenceEquals(into, interp.GlobalScope)) interp.SawScopedUse = true;
        RegisterUse(into, impl);
        return impl;
    }

    internal static void RegisterUse(Scope scope, ObjectVal impl)
    {
        if (scope.LookupField(UseRegMember)?.Value is not ListVal reg)
        {
            reg = new ListVal([]);
            scope.DefineOrReplace(UseRegMember, reg).SetAttr(Attr.Unreadable);
        }

        reg.Elements.RemoveAll(x => x is ListVal e && e.Elements.Count > 0 && ReferenceEquals(e.Elements[0], impl));
        reg.Elements.Add(new ListVal([impl, IntVal.Of(Generation(impl))]));

        BumpRegistry();              // 登记变了 → 缓存的答案可能就变了

        // `impl (IValue X …)` —— 顺手把 X 那格**物化索引**标上(见 `ClassVal.IsValueLike`)。
        // **如今这条基本走不到了**:`IValue` 封了(见 `SealBuiltins`),Ravel 侧写不出这句话,
        // 内置那 10 个直接落格、插件走 `PluginApi`。留着是保险 —— 真有谁还登记得进来,
        // 索引也得跟着一起对,不然 `CanBeKey` 和 `HasTrait` 会说两样话。
        // 为什么要索引:那句"能不能当字典的键"要跑在 `dict.At` 那些**同步 C#** 操作里,
        // 那儿拿不到解释器、问不了 `HasTrait`。
        if (ReferenceEquals(impl.Type, IValue)
            && impl.Scope.LookupField(TargetMember)?.Value is ClassVal target)
            target.IsValueLike = true;
    }

    internal static RuntimeValue DisposeImplementation(ObjectVal impl)
    {
        BumpRegistry();              // 作废一条 → 缓存的答案可能就变了

        // `IValue` 那条索引跟着撤掉 —— 作废了就不该再算值类型(那边 `IsValueLike` 有说明)
        if (ReferenceEquals(impl.Type, IValue)
            && impl.Scope.LookupField(TargetMember)?.Value is ClassVal target)
            target.IsValueLike = false;

        if (impl.Scope.LookupField(GenerationMember) is { } gen)
            gen.Assign(IntVal.Of(((IntVal)gen.Value).Value + 1));
        return VoidVal.Instance;
    }
}
