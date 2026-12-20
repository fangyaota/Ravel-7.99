namespace Ravel.Runtime;

// 冻结四件套的公共骨架:Bang 的「常量就原样、否则拷贝」与 NeedMutable 的报错
// (键 `runtime.container.frozen`、ErrorKind.Access)只此一份。**必须 public**——
// Ravel.Structures 是插件 dll,那边的 StructureFreeze 也要调到这里;两边的 IsConst/Copy
// 各留各的,因为 ListVal/SetVal/DictVal 在 Ravel.Core、StructureVal 一族在插件里。
public static class FreezeKit
{
    public static RuntimeValue Bang(RuntimeValue self, Func<RuntimeValue, bool> isConst, Func<RuntimeValue, RuntimeValue> copy)
        => isConst(self) ? self : copy(self);

    public static void NeedMutable(RuntimeValue self, Func<RuntimeValue, bool> isConst, string what)
    {
        if (isConst(self))
            throw new RuntimeException(Messages.T("runtime.container.frozen", what), ErrorKind.Access);
    }
}
