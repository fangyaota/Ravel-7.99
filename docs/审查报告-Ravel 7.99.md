# Ravel 7.99 代码审查报告

- **日期**：2026-12-06
- **范围**：`D:\Workspace\Ravel 7.99` 全仓（约 178 个 .cs ≈700KB + lib 61 个 .rav ≈230KB）；按约定**不看 docs/ 与 README**（文档陈旧），**未改动任何文件**。
- **方法**：12 个分区子代理全量读码 + 本人完整读核心文件（Interpreter.cs / Interpreter.Stack / Interpreter.Call / Interpreter.Nodes / Interpreter.Binary、Frame、Scope、RList、BoxedValue、Variable、ContainerFreeze/StructureFreeze、BuiltinClasses.Traits 节选、Cli/Program.cs、Parser.Holes、CasExpr/CasNative）并对关键 🔴 断言逐一二次复核。lib/*.rav 为采样（61 个中全读 12 个 + 6 次横向 grep）。

## 一、总体印象

工艺水准高于预期：trampoline 显式状态机、NodeFrame 池化、HasTrait 版本化记忆化、golden runner 的限流账本、Loopback 的 InterlockedMax，都是认真设计过的。但**几乎每个分区都存在「同一关注点两三套写法」**：相等语义三套、错误通道三轨、i18n 半绕过、冻结双胞胎、括号匹配器六个、guard 克隆八个。这不是烂代码，而是一个纪律良好的项目随时间演化留下的系统性漂移。最值得动手的四个杠杆：**i18n 收口、相等语义单点化、前门热路径去 O(n²)、生成器模板修复后全量重生成**。

## 二、🔴 正确性与健壮性（建议优先处理）

1. **洞表达式静默泄漏**（本人复核属实）：`Syntax/Parser.Holes.cs:7-20` `Children()` 缺 `ConditionalExpr / ChainCompare / IndexExpr / RangeExpr / ContainerConvert / FStringExpr` 等 case（`_ => []` 兜底），`ReplaceHoles`（同文件 :74）同样 `_ => e` 直通 → `xs[_]`、`a if p else _`、`a < _ < b`、f-string 插值中的 `_` 不脱糖，HoleExpr 直达运行期。
2. **回溯不回滚循环上下文**：`Syntax/Parser.Atoms.cs:542-546` `TryParseRange` 只还原 `_pos`，失败尝试中 `Parser.Postfix.cs:119/162-165` 压入的 LoopCtx 残留 → 无标签 `break/continue`（`Parser.Statements.cs:72-74` 取 `_loops[^1]`）可能绑定到已消失的循环。
3. **插件属性写入静默失效**：`Runtime/Builtins/PluginApi.cs:188` + `Runtime/Builtins/ClassRegistry.cs:90` 同一个 FunctionVal 兼任 getter 与 setter——非 ReadOnly 插件属性被赋值时只是拿新值调了一遍 getter；语言侧 `Runtime/Builtins/SysCore.cs:14-16` 却强制显式 setter（缺则报 `property_requires_setter`）。
4. **`Reflect.Call` 对 Void 必 NRE**（本人复核属实）：`Ravel.Reflect/ReflectModule.cs:45-46` `target!.GetType()`，而 `ToNet` 对 VoidVal 返回 null（`Runtime/Builtins/NetBridge.cs:19`）——裸 C# 异常穿透到用户，违反 `Cli/Testing/GoldenTestRunner.cs:196-199` 自己声明的「C# 异常不该漏到顶层」教义。
5. **`SortedDict(5)` 静默得空字典**：`Ravel.Structures/SortedDictClass.cs:8-17` 非字典参数不报错而是 `{}`；同族其余容器都经 `Structure.Seed` 统一校验，唯独这里两个分支都不命中即吞掉。
6. **图冻结检查时序洞**：`Ravel.Structures/GraphClass.cs:65-71` `AddEdge` 在**返回闭包时**做 NeedMutable，真正变更发生在用户应用 weight 闭包时——两步之间冻结的图照样可改。
7. **词法插值盲区**：`Syntax/Lexer.cs:534-582` `ReadBracedInterpolation` 只认字符串/原始字符串，不认 `'` 字符字面量 → `f"{c == '}'}"` 在 depth==0 提前截断，产生错误 token 流、下游报错指向诡异位置。
8. **数值/locale 边界一组**：`Runtime/Builtins/SysFiles.cs:155` `PathSize` 对 `FileInfo.Length` 直接 `(int)` 强转（>2GB 得负数；`PluginApi.cs:90` 的 `Narrow` 正是为此而设却未用）；`NetBridge.cs:37` uint→int 无范围检查（相邻 :38 的 long 分支却做了检查）；`Runtime/BuiltinClasses.Numeric.cs:14` Fraction 分子 `int.MinValue` 取负静默回绕；`Runtime/BuiltinClasses.Initializers.cs:75,96,128` TryParse 不传 InvariantCulture → de-DE 下 `Real("1.5")` 解析成 15；`lib/random.rav:13-16` `Below` 用 `Next % n` 取模偏差（Crypto 源下同样中招）。
9. **HasTrait 记忆化失效审计漏网**：`Runtime/BuiltinClasses.Interfaces.cs:145/154` 作用域销毁与 `ResetUserTypes` 不 bump `_registryVersion`（跨轮复用同一 Interpreter 会残留过期 true）；`SawScopedUse` 一旦置位永不复位（`BuiltinClasses.Traits.cs:165` 消费）→ HasTrait 从此永久走慢路径。已核对安全的路径：RegisterUse/DisposeImplementation、PluginApi.cs:222（只作用新建类）、BuiltinClasses.cs:212（boot 期）。
10. **HTTP 层健壮性/安全**：`Ravel.Extensions/ServerNative.cs:149` catch-all 把 :158-166 精心写的 Fail 与 `HttpWire.cs:68` 的头超限故障全部吞成空响应；`ServerNative.cs:168-169` Content-Length 仅 `int.TryParse`，负值 → `HttpWire.cs:80` `new byte[want]` 异常再被吞、非数字 → 正文被当下一请求头（keep-alive 协议失步）；`HttpWire.cs:81-90` 不校验 `got==want`（静默截断）且 :81-82 丢弃 extra 字节（pipelining 丢失）；`HttpWire.cs:130`/`NetNative.cs:174` 头字段 name/value 不滤 CRLF（请求/响应拆分）；`SqliteNative.cs:18` 连接串 `$"Data Source={p}"` 裸拼（含 `;`/`=`/`"` 的路径可注入连接选项，应改 SqliteConnectionStringBuilder）；`XmlNative.cs:24-37/51-67` 双向递归无深度上限（深嵌套 StackOverflow 直接崩进程）。
11. **测试/构建基建**：`Cli/Testing/LoopbackServer.cs:49-56` Accept 循环只捕 SocketException，Dispose 竞态窗口内抛 ObjectDisposedException 在裸后台线程上未处理 → 崩整个测试进程；`Cli/Testing/GoldenTestRunner.cs:85-131` 主循环无 try/finally，异常即泄漏监听线程 + RAVEL_TEST_HTTP 环境变量；`GoldenTestRunner.cs:161` expect-error 只判 `StartsWith("Error:")`，报错内容变了照样 pass；`:69-83` 限流账本 Load→check→Save 非原子（两个并发 `ravel test` 可双双过闸）；`Ravel.Compile/CompileModule.cs:27-36` `File.Create` 在 try 之外 + emit 失败留半截损坏 DLL。
12. **`Snapshot()` 名不副实**：`Ravel.Structures/Values.cs:42/61/80/165` Queue/Stack/Deque/SortedSet 四个实现返回**活集合**，仅 HeapVal 真做快照拷贝——任何新消费者边迭代边改即 InvalidOperationException（当前靠唯一消费者 `StructureOps.cs:19` 立即拷贝侥幸）。

## 三、🟡 不一致（最大主题：i18n 四层断裂）

全局 259 处异常构造 vs 321 处 Messages.T，覆盖率高但分层断裂：

| 层 | 状况 |
|---|---|
| Runtime 热区 | `Interpreter.Call.cs:27/57`、`Frame.cs:58-63`（ControlFrame.Arg）、`Interpreter.cs:97-99`（LoadPredefined 找不到文件的整段硬编码）——与同文件其余 Messages.T 调用交错 |
| Parser | ~30 处硬编码中文 `Consume` 消息 vs ~25 处键化交错（`Parser.Atoms.cs:100,119,137,227,230,262,351,400,433,441,455,498,595`、`Parser.Statements.cs:77-81,159,254,339-342`、`Parser.Patterns.cs:195,221,230,253,264,271` 等） |
| CLI | 整层绕开：`Cli/Program.cs:70-76/108/142`、`AstDump.cs:14/66/73/99-104`、`PathSet.cs:15`、`Strip.cs:12/34/43`、`GoldenTestRunner.cs:41-81`；同层还夹唯一英文消息 `GoldenTestRunner.cs:35` |
| Extensions | **0/177 文件用 Messages.T**（`CasNative.cs:18/35`、`CryptoNative.cs:33/46/73`、`ZipNative.cs:103` 硬编码中文）——而 `SysKit.cs:43` 证明 `PluginKit.Fail(Messages.T(...))` 通道完全可用（`StructureFreeze.cs:32` 是正面样板） |
| Generated | 五文件 ~120 处 `what` 中文碎片做插值参数（NDate.cs:13、NMath.cs:9、NSb.cs:15、NSpan.cs:13、NStr.cs:9 起） |
| **半绕过模式（最系统）** | 模板走 Messages.T、**参数硬编码中文**：Members 层 ~19 处（ListMembers.cs:19,38、StringMembers.cs:24,29、PairMembers.cs:26,28,35、SequenceMembers.cs:96,117,124,131、RangeMembers.cs:65,73、FunctionMembers.cs:20,50,57、DictMembers.cs:106 等）；Fs 标签全量（读文件/跑命令/取当前时间…）；`Frame.cs:66-81` ArgNames.Of 类型名中英混排且缺 RealVal/CharVal 回退；`VirtualScope.cs:70,75` 动词「定义/改写」；`GraphClass.cs:67-68`；`BuiltinClasses.cs:377` 默认参数「类型」；`SysCore.cs:25` 全目录唯一英文 `"assertion failed: "` → 设了 RAVEL_LANG 也只翻译一半 |
| lib/*.rav | 错误处理四通道并存：assert（encoding/random）/ throw 泛型 Exception（html/http）/ 专用异常类 + IndexError（iterator）/ try+红字打印（repl.rav:399-408） |
| 机制本身 | `Runtime/Messages.cs:17-19` 缺 key 静默回退为裸 key 本身，拼写错误直接漏给用户而不在开发期暴露 |

其他高价值不一致：

- **相等语义三套并行且互相分歧**：`BuiltinClasses.Operators.cs:128-158` StrictSame/SameValue vs `Values/FrozenCompare.cs:7-14` Same vs record Equals；未冻结 value-like：Same 退化为引用相等、StrictSame 走 record 值相等；冻结 value-like：SameValue 走 FrozenEquals（有深度/环保护）、StrictSame 裸 record Equals（无保护）——同输入三条路径可给出不同答案。Members 侧 `Contains/IndexOf/Distinct` 走 record 默认（`ListMembers.cs:11,97`、`SequenceMembers.cs:70`）、`-` 走 SameComparer（`ListMembers.cs:132`）、dict 键又一套 → `[a].Contains(b)` 为假、`list - [b]` 却把 a 删掉、`==` 为真的分裂**可复现**。
- **`Slice` 越界语义相反**：字符串抛 index 错（`StringMembers.cs:78`）vs 列表静默截断/返回空（`ListMembers.cs:52`）。
- **换行三套口径**：主扫描吞 `\r`（`Lexer.cs:35`）、普通字符串保留 `\r`（:436-441）、原始字符串归一化 CRLF（:495）——孤立 `\r`（经典 Mac）整文件语句粘连静默误解析；转义宽容同理（字符串 `\q` 保留 :433 vs 字符字面量未知转义直接抛 :600）。
- **转义消费列号漂移**：`Lexer.cs:415-443` 消费 2 字符 `_col` 只加 1 → 含转义字符串之后同行 token 列号系统性左漂（自洽故不误报 Same，但污染定位与 CommentStripper 基准）。
- **ErrorKind 无规约**：同类「缺失」场景 Key/Io/Value 混用（`SysEnv.cs:17`、`SysTask.cs:35`、`SysKit.cs:49`）；`SysTime.cs:12,15,33` 纯计算裹 Fs 把参数越界错吞成 Io 分类。
- **`what` 参数六种风格**直接进用户文案：类型前缀式 / 大写+尾随空格 / 小写+尾随空格（`FunctionMembers.cs:50,57`）/ 裸词 / 中文所有格（`ListMembers.cs:127,132`、`DictMembers.cs:106`）/ `dict.Add `。
- **错误构造双轨**：`ParseError`（当前 token 定位）与手工 `new SyntaxException(msg, new SourceSpot(...))` 六处并存（`Parser.Statements.cs:77,270,331,338,377`、`Parser.Patterns.cs:315`），同一键定位不一致。
- **空表行为四分**：Sum 静默返回 0 且初值固定 int（`SequenceMembers.cs:101-106`，对字符串序列报误导性错误）/ Min/Max 用 extreme_on_empty（:143）/ First/Last 用 sequence_empty（:117,124）/ `RangeMembers.cs:65,73` 手工复刻。
- **左值校验时机不对称**：`??=` 立即查（`Parser.Expressions.cs:40-48`）而 `=` 族只在语句顶层兜底（`Parser.Rejections.cs:54-61`）→ `f(1 = 2)` 漏检、`f(1 ??= 2)` 却报错。
- **转换矩阵不对称**：CastToInt 全收而 CastToFloat 不收 Fraction/Char/Bool（`Initializers.cs:88-101` vs :68-86）；Graph 的 Weight 端点 `from` 校验而 `to` 不校验（`GraphClass.cs:94-95`，报「无边」而非「无顶点」）。
- **命名/归属漂移**：`Xoshiro256.cs:1` 文件在 Ravel.Extensions\ 却声明 `namespace Ravel.Runtime`；NSpan 模块绑的却是 TimeSpan；`PluginKit.Void` vs `VoidVal.Instance` 双写法等价并存；lib 里 `Pad` 三模块同名异义（format.rav:58 / html.rav:118 / repl.rav:103）；`Net.cs:6-8` 单字母 V/T 且 T 撞 Messages.T；`Parser.Rejections.cs:30/39/50` 同一模板的参数三种语义。
- **杂项暗坑**：`MemberSet.cs:157-159` 只读属性无 setter 时 put 回退为 getter 本身（正确性完全依赖赋值方先查 Attr.Readonly）；`Parser.cs:81-82` 未知 `#` 指令名静默翻转控制流开关；`SysEnv.cs:35-42` 空串环境变量被当「删除」（无法设空值）；`DictVal.cs:19/SetVal.cs:19` 每次构造防御全拷贝 vs `ListVal.cs:19` 直接别名（同类容器策略相反）；`ObjectVal.cs:74-87` 父链防环只防自环（A→B→A 死循环隐患）；`FunctionMembers.cs:13,31-37` Name/Body 对非函数不设防而同文件其余严格拒绝。

## 四、可统一（重复实现清单，按收益排序）

1. **冻结双胞胎**：`Runtime/ContainerFreeze.cs` 与 `Ravel.Structures/StructureFreeze.cs` 四件套（IsConst/Bang/Copy/NeedMutable）签名逐一相同、调用面零交集（grep 54 处全不混）、同键 `runtime.container.frozen` 异抛（RuntimeException vs PluginKit.Fail）——两侧独立复核均确认合并安全。
2. **Cas 双胞胎**（本人复核）：`Ravel.Extensions/CasExpr.cs:45-82` 与 `CasNative.cs:38-69` Simplify/Expand/Factor/Diff/DiffN/Integrate/Limit/Solve/Subst/Eval/Latex 共 11 个方法体逐字相同（self vs s 仅形参名差）——类方法改一行委托即消。
3. **Guard 克隆 8 个**：PluginKit.Guarded（i18n+双层捕获）之外，CasNative.Guard、CryptoNative.Crypt、NetNative.Http/HttpAsync、SqliteNative.Sql/Io、ZipNative.Io、TerminalNative.Bad、XmlNative.Bad 各抄一个 catch 集各异的本地版；`RegexNative.cs:52-67` 还**同名遮蔽** PluginKit.Guarded。统一为带分类器的 Guarded。
4. **句柄注册表三胞胎**：`ServerNative.cs:32-34`、`SqliteNative.cs:11-12`、`ZipNative.cs:10-11` 同构 `static Dictionary<int,T>` + `++_next`（非原子、无并发保护），连「已关」文案都近逐字克隆——可抽 HandleKit\<T\> 顺带加锁。
5. **括号匹配器 6 个不共享**：`Parser.Postfix.cs:269-270`（RangeInsideParens）、`Parser.Atoms.cs:509`（HasDotDotAhead）、`Parser.Comprehensions.cs:16-17`（ForAhead）、`Parser.Lookahead.cs:99-127`（ScanBraceBody）、`Parser.Patterns.cs:32-53`（SkipBalanced）、`Parser.cs:215-241`（ScanDepthZero）——同一深度行走六份实现，每括号体解析前预扫 1-3 趟。
6. **`At` 不吃区间的守卫 4 处逐字重复**：`ListMembers.cs:36-39`、`StringMembers.cs:22-25`、`PairMembers.cs:24-26`、`JsonMembers.cs:65-68`；且 `SliceBounds` 这个通用工具寄居在 `StringMembers.cs:127` 被跨文件引用。
7. **参数校验器 5 分身**：AsText/TextArg/TextOf/V/T 分居 `BuiltinClasses.Operators.cs:9-14`、`Methods.cs:14-19`、`Json.cs:10`、`Net.cs:6-8`，错误键还不一致（unsupported_operand vs needs_argument_type）；Members 层另有 ~10 处手写 `is not XxxVal` 绕过现成的 `Interpreter.As<T>`（`Interpreter.cs:165-166`），`FunctionMembers.cs:9-10` AsFunction 是近似复刻。
8. **StructureOps 游离者**：SortedDict/Graph 不实现 IStructureItems → `[ClassProperty("IsConst")]`+`[ClassMethod("!")]` 样板在 `StructureOps.cs:6-10`/`SortedDictClass.cs:19-23`/`GraphClass.cs:21-25` 抄三份。
9. **lib 小 helper 就地重写**：TextEscape/HtmlEscape 重复（html.rav:12-14 vs encoding.rav:214，同文件两套并用）；Tree/TreeWrap 20 行重复（text.rav:113-134 vs 136-171）；标识符字符两套（generic.rav:17-18 vs repl.rav:14-23 硬编码 ASCII 码表）；parseInt 两套（args.rav:115 vs repl.rav:172）。
10. **Parser 收尾样板**：`_holeCount=0` + SkipNewlines + HasHoles→DesugarHoles 三连在 Atoms/Statements/Definitions 复制 10+ 处；glued 前缀规则三处复制（`Parser.cs:158-162`、`Parser.Expressions.cs:245-253`、`Parser.Lookahead.cs:129-147`）；`Declares`/`DeclaresNoLower` 同构双胞胎（`Parser.cs:88-102` vs :104-113）；双深度机制两套（`_depth`/MaxDepth=200 vs `_exprDepth`/MaxExprDepth=400）。
11. **FunctionVal 双工厂**：`FunctionVal.cs:19,25-29` `From`/`Direct` 语义等价并存，From 路径每次调用多两层委托间接（解释器最热路径）。
12. **预设体两套风格**：`BuiltinClasses.cs:235-240` StringCtorBody 用运行时 Parser.ParseBlock 解析字符串（源串还带 "ToString ()" 空格）vs `Initializers.cs:188-196` ExceptionBody 用编程式 AST。
13. **Fs/FsAsync 逐行重复**：`SysKit.cs:35-69` 两个 catch 块克隆；同步版靠 `GetAwaiter().GetResult()` 桥接异步实现（`SysCmd.cs:13`、`NetNative.cs:241-248`，Task 变体已存在却未复用）。
14. **成对近义**：`RangeVal.cs:77-88` CoversValue（double 判界）vs ContainsValue（仅整数）两套「包含」；`MethodVal` 内联 key()（O(N log N) 次调用）vs decorate-sort 模式；adaptor.rav:132-144 vs 255-264、:164-190 vs 300-327 两对同构。

## 五、提速点

### 每次运行必付（前门热路径）

1. **RList O(n²)**（本人核实）：`Runtime/RList.cs` 前插持久链表，`At(i)` 从 Head 走 Count-1-i 步（At(0)=走全链）；`Frame.Results` 用它存子节点结果（`Interpreter.Stack.cs:254-259`），而 `Interpreter.Nodes.cs:160-172` 列表字面量/多参调用按索引取 → N 元素求值 O(N²) 步，且 :169 `new List(nf.Count)` 再逐个 Add 双拷贝。修复方向：Results 换数组背板或 At 换 O(1) 结构。
2. **源码被扫 2-3 遍**：`Cli/Program.cs:121` `DeclaresMoreControlFlow` 先扫一遍，`Parser.cs:44-46` `ParseSource` 内部 `DeclaresNoLower` 再扫一遍，`Parser.cs:77-84` `TakeDirective` 对流内 `#` 指令又是第三套机制；每趟都是 `Parser.cs:53` `source.Split('\n')` 全源行分配。同一句还抄在 `AstDump.cs:37-38`、`GoldenTestRunner.cs:182-184`。Lexer 本就逐字符遍历，顺带产出 flags 即可一次完成。
3. **词法分发顺序**：`Lexer.cs:43-67 + 309-317` 把 MatchMultiChar 排在 EmitWordOrLiteral 之前——最高频的标识符/数字每个起点都要空扫 40 个元组再 miss 一次 SingleCharOps；`:62` 每个单字符算符 token `c.ToString()` 一次 1-char 字符串分配（可静态 ASCII 串表零分配）。
4. **每次二元运算字符串查表**：`Interpreter.Binary.cs:45-55` BindOperator 每次求值 `left.MemberScope.LookupField(op)` 字符串键查找 + `as FunctionVal`，无任何 memo（对比 HasTrait 有版本化 memo）；`StepMemberAssign` 在 :237-238 与 :263-264 重复同一 LookupField+ClassBySlot+TraitSlot 查找链（可存进 frame）。
5. **每条 int 加法约 6 次分配**：`BuiltinClasses.Operators.cs:301-305 + Numeric.cs:11` 先拼 `$"{x} + {y}"` 错误串再传 Narrow（溢出几乎不发生，纯白付）；`Operators.cs:299-322` IntegerOperator 每次调用重建 5 个 lambda 委托。应改惰性（传 op 符号、失败时才拼）+ 静态缓存运算委托。
6. **TraitSlot 分发无 memo**：`BuiltinClasses.Traits.cs:38` 是 trait 方法分发的真热路径，却每次全量走 LiveImplementations（作用域链×注册表×代数校验）；`Activate:91-97` 每次调用再分配新 Scope + record 副本——与 HasTrait 的版本化 memo 设计正好不对称。
7. **调用路径分配**：NativeClosure 每调用 `Scope.Push()`+Define("self")+Define(param) → 每次 1 Dictionary + 2 Variable（`Interpreter.Call.cs:52-65`，LambdaVal 路径同病）；`FunctionVal.cs:31-35` Direct 多参重载靠嵌套 Partial 柯里化，每次调用 1-2 个中间 FunctionVal+闭包（影响全部 2/3 参内建）；`ClassRegistry.cs:60-62` 带 Interpreter 参数的内建每次 `m.Invoke` 反射 + 新参数数组，不带参数的分支（:68-70）却用 CreateDelegate 缓存委托——同一注册器两种绑定成本。

### 每成员/每元素调用

8. **冻结集合/字典相等 O(n²)**：`Values/FrozenCompare.cs:43-58` SameSet 双重循环（两个万元素 `!set` 比较 = 10⁸ 次 Same 调用）、`:68-85` SameDict 同病——Same/Hash 语义已具备建临时字典条件，可 O(n) 化。
9. **dict 走序列适配的代价**：`SequenceMembers.cs:37,43-47` dict 被包成逐项 `new PairVal` 惰性枚举 → `:50` dict.Count O(n) 且逐项分配（本应 O(1) `Entries.Count`）、IsEmpty/LastOf 同病——缺 DictVal 快路径。
10. **有向图无反向索引**：`Ravel.Structures/Values.cs:289-297` + `GraphClass.cs:232-233` `In(v)` 全量扫描 O(V+E)，Components 整体 O(V·E)；InDegree 为数个数物化整个 List。
11. **生成区三连**：全量绑定走 `Guarded(..., () => ...)` 每调用分配闭包+委托（`PluginApi.cs:145`）；fluent 链每环 new DotNetVal 重包同一 StringBuilder（`NSb.cs:41-95`，缺「返回接收者→返回 self」恒等规则）；PI/Tau/Empty 每访问重新分配（`NMath.cs:256-266`、`NStr.cs:89-91`——[RavelConst] 静态字段通道存在但生成器从不产出）；`PluginApi.cs:100-107` ArrOf 每元素急切插值 `$"{what} 的第 {i+1} 个元素"` 中文错误串（永不抛出也白付）。
12. **per-call 构造无缓存**：`RegexNative.cs:80,90,103,116,126` 每调用静态 `Regex.*`（无 (pattern,flags)→实例缓存、未用 Compiled）；`HashNative.cs:30-40` 每次 HashAlgorithm/HMAC.Create（可用静态 HashData 零分配）；`TerminalNative.cs:103-115` 每次交互/渲染新建 AnsiConsole（含 Detect）；`SysCmd.cs:87` 每次解码 new UTF8Encoding(false, true)；Cas 数值实参每次 Show→字符串→AngouriMath 再解析（`CasNative.cs:25`）。
13. **lib 层两大模式**：56 处 `out +=` 字符串累加 O(n²) 分布 10 文件（`encoding.rav:44-234` 最重 19 处，format/log/glob/xml 等未读文件同样中招）——统一改「list 收集 + 内建 Join」；71 处/26 文件手写 `while { i < n }` 计数循环（adaptor.rav:120-353 五处同构、encoding 8 处、markdown 7 处）几乎不复用内建 Map/Fold/Foreach（内建是 C# 实现）。
14. **微分配**：`ListMembers.cs:53-55` GetRange 后 `[.. part]` 再拷贝一遍；`StringMembers.cs:80` `string.Concat(part.Reverse())` 走泛型逐 char ToString（:114 的 spread 到 char[] 才是对的）；`SysEnv.cs:56-57` EnvAll 对每键二次调 GetEnvironmentVariable；`SysKit.cs:77`/`SysTime.cs:37` Opt/Part 每次 `new StringVal(key)`（DictVal 缺 string 键快路径）；`GraphClass.cs:67-68` 报错串在热路径预拼；`SeqMethod.cs:6-7` 每次 ControlFunction+两个 RList 单元+装箱 Mode IntVal。

### IO/批处理

15. `Strip.cs:22-24` 每文件双读盘（BOM 检测可与正文共用一次读）；`GoldenTestRunner.cs:91+156` 每文件 GetRelativePath 算两遍；`PathSet.cs:31` 每文件 GetFullPath；`HttpWire.cs:50-57` 每请求新 8KB 缓冲+MemoryStream，`:71-76` EndOfHead 每到新块全量重扫最坏 O(n²)；`NetNative.cs:44-46` 下载先 Create 目标文件再传输（失败留截断文件，无 temp+rename）；`SysFiles.cs:209` SplitLines 对大文本一次性整段数组分配。

## 六、建议处理顺序

1. **正确性批次**（第二节 1-12，多数是小改动，先堵用户可见的错误结果）
2. **i18n 收口**：定一条 lint 规则——消息与 Messages.T 参数里禁止 CJK 字面量（Values 目录整句违例仅 6 处 CJK，说明规则可行）；为 what 碎片补类型名键（现成 `Frame.cs:68` ArgNames 骨架可扩展）；Extensions/Generated 走 `Fail(Messages.T(...))` 通道；顺带修 `Messages.cs:17-19` 缺 key 静默回退
3. **相等语义单点收口**到 SameComparer/FrozenCompare 单入口，把「冻结 / value-like / 引用」三分支集中表达——否则 `==`/`-`/`Contains`/`Distinct`/dict 键各说各话
4. **前门热路径**：RList 换数组背板；扫描合一进 Lexer（三套 Declares* 归一）；int 运算去预拼+缓存运算委托；BindOperator/TraitSlot 加版本化 memo（照抄 HasTraitMemo 模式）
5. **基建统一**：Freeze 四件套合并；Guarded 统一带分类器；HandleKit\<T\>；括号匹配器共享一份深度行走；`At` 守卫/SliceBounds/校验器家族各收敛为一份
6. **生成器**：修模板（locale 中性实参名、try/catch 内联替代 Func、返回接收者即返回 self、常量改 [RavelConst]）+ 产物头写入生成器版本号并纳入 CI 一致性校验 + **全量重生成**——当前五文件已是两个世代混杂（NSb 构造器报错模板比 NDate/NSpan/NStr 新一代、NSpan 命名错位是直接证据）；构造器瘸腿（只装一个 ctor，StringBuilder("abc") 造不出）需先给运行时加多构造器支持再重生成
7. **lib 层**：`out +=` 改收集+Join；手写循环换内建；家族函数漏标 private 全库扫一遍（html H2-H5、http *Task 一半 private 是同一疏忽两例）

> 每一条的落地手法、代码示意与验收方式见第八节「推荐的修改方式」。

## 七、已核实非问题 / 设计怪癖（仅记录）

- `Runtime/BoxedValue.cs:3` 是 `readonly struct` → `Interpreter.Nodes.cs:128` new BoxedValue 是栈分配，非堆开销。
- `BuiltinClasses.Operators.cs:100` `return 1` 是 `==`/`!=` 遇非数值时的「不相等」哨兵，`Members/NumericOpsMembers.cs:16/20` 以 `==0`/`!=0` 消费，语义自洽（建议加注释）。
- `IsValueLike` 全部 4 个写入点的 `_registryVersion` bump 时机均已核对，无新增失配路径（失配只在作用域销毁/ResetUserTypes 两条，已列入第二节 9）。
- Lexer 的 11 处异常构造 **11/11 全走 Messages.T** 且 zh.toml 键齐全——词法层纪律最好，唯一破口是 `CommentStripper.cs:22-26`。
- 全源码无 `new Regex(`/GeneratedRegex（RegexNative 走 BCL 静态方法，问题只在无实例缓存，已列入第五节 12）。
- Loopback 的 gbk 依赖 CodePagesEncodingProvider，已在 `Interpreter.cs:26` 注册，不构成问题。
- `AstDump` 的 HasEngineMadeLiteral 判定看似过宽，实为正确——Parser 仅以 `LiteralExpr(VoidVal)` 构造（`Parser.Atoms.cs:574`、`Parser.Definitions.cs:38`）。
- `ravel test` 的「一次最多 20 文件/每时段最多 20 条/时段随用量变长」限流设计（`GoldenTestRunner.cs`）为有意为之，仅记录其账本非原子（并发绕过点已列入第二节 11）。
- `ObjectVal.cs:3,138-140` record 声明却手工改引用相等：若语言要求对象按引用比较则合理，但至少应注释声明，且 record 值语义名存实亡易误导维护者。
- `SysModule.cs:13` Def 的 type 形参未用、`FunctionVal.cs:9` `??=` 恒不触发（构造器已赋值）——死代码，无害。
- `Initializers.cs:75` 一簇 TryParse 的 locale 缺陷在 Generated 无复制（生成区没有 Parse/TryParse 绑定），但文化敏感 ToString 形态被原样绑定且无 Invariant 通路。
- 审查期间 `Parser.cs`/`Parser.Expressions.cs` 的 mtime 有少量更新，行号以当前 checkout 为准。

## 八、推荐的修改方式（逐条修复配方）

> 只列与报告条目对应的落地手法：最小改动、验证方式、注意点。代码为示意，未含全上下文。

### 8.1 正确性批次（对应第二节）

**洞表达式泄漏（二-1）**：`Parser.Holes.cs` 的 `Children()`/`ReplaceHoles()` 两处兜底由 `_ => []` / `_ => e` 改为显式抛内部异常（如 `InvalidOperationException($"Hole 未覆盖: {e.GetType()}")`）——漏 case 从「静默错误结果」升级为「开发期立即爆炸」。然后按编译器提示把缺的 case（ConditionalExpr/ChainCompare/IndexExpr/RangeExpr/ContainerConvert/FStringExpr 等）补齐。验证：golden 加 `_` 在 f-string/链式比较/下标位置的脱糖用例。

**TryParseRange 回滚（二-2）**：进入尝试前快照 `int loopDepth = _loops.Count;`，失败路径恢复 `_loops.RemoveRange(loopDepth, _loops.Count - loopDepth)`。比逐个 Pop 稳（Postfix 可能压多层）。验证：`[1, _] if f(1, break)` 之类的无标签 break 混合场景 golden。

**插件属性 setter（二-3）**：赋值入口（`ClassRegistry.cs:90` 一带）在调用前判 `Attr.Readonly`（缺 setter 即只读），报错复用现成键 `property_requires_setter`——语言侧 `SysCore.cs:14-16` 已有同款检查与文案，等于把运行时对齐到语言侧规则，行为统一。

**Reflect.Call Void NRE（二-4）**：调用前 `if (target is null) return PluginKit.Fail(Messages.T("reflect.void_target", memberName));`（新键补进 zh.toml）。不要 catch NullReferenceException 兜底——那会把真 bug 也吞掉。

**SortedDict(5) 静默空字典（二-5）**：两个构造分支改为走 `Structure.Seed` 校验，参数不是 SortedDict/Pair 序列时报 `needs_argument_type`（族内其余容器同款行为）。注意保留「合法构造」路径行为不变。

**AddEdge 冻结时序（二-6）**：把 `NeedMutable` 从「返回闭包时」前移到方法入口第一行（变更意图确立即校验）。若语言语义要求「闭包应用时才检查」，则改为闭包内每次应用前检查——二选一，但必须与 `!` 的检查时机一致。

**Lexer 插值字符字面量（二-7）**：`ReadBracedInterpolation` 增加对 `'` 的分支，与字符串同法处理（读取到配对 `'` 为止）；若不想支持，则在该位置显式抛 `Messages.T` 错误（明确报「插值内不支持字符字面量」），而非错误截断。验证：`f"{c == '\''}"` golden。

**数值边界一组（二-8）**：
- `SysFiles.cs:155` → `PluginApi.Narrow(fi.Length, what)`（现成通道）。
- `NetBridge.cs:37` → 加 `if (u > int.MaxValue)` 报 `numeric.out_of_range`（:38 的 long 分支同款写法照抄）。
- `Numeric.cs:14` Fraction 分子 → 先判 `numerator == int.MinValue` 走报错（`numeric.overflow`），再取负。
- `Initializers.cs:75,96,128` → 全部 TryParse 加 `CultureInfo.InvariantCulture` 参数（第三行改动，零风险）。
- `random.rav:13-16` → 改拒绝采样：`lo + (int)(rng() * count)` 形态（浮点全域无偏）；若想保留整数接口，`Below` 在 lib 层包一层。

**memo 失效（二-9）**：作用域销毁路径与 `ResetUserTypes` 末尾补 `_registryVersion++`（一行 ×2 处）；`SawScopedUse` 在每次 `RunProgram`/REPL 求值开始处复位为 false。验收方式：写一个单测跑两轮，第二轮改注册表后断言 HasTrait 结果翻转。

**HTTP 层（二-10）**：
- `ServerNative.cs:149` catch 收窄为 `catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException)`，且**先写日志再返回空**；不匹配的异常照常抛出穿透（catch-all 吞 Fail 是最要改的一处）。
- Content-Length：`int.TryParse` 后补 `if (want < 0)` 报 400；非数字报 400。顺手在 `HttpWire.cs:81-90` 校验 `got == want`，不等即报（截断不再静默）。
- `HttpWire.cs:130` 头 name/value 写入前 `if (name.Contains('\r') || name.Contains('\n')) throw ...`（value 同理）。
- `SqliteNative.cs:18` → `new SqliteConnectionStringBuilder { DataSource = p }.ToString()`。
- `XmlNative` 两个方向递归加 `int depth` 参数，超上限（如 512）抛 `Fail("xml.too_deep")`。

**测试/构建基建（二-11）**：
- `LoopbackServer.cs` → 循环内改 `catch (Exception) when (_stopping) { break; }` + 原有 SocketException 分支保留；Dispose 先置 `_stopping` 再 Close。
- `GoldenTestRunner.cs:85-131` → try/finally 包主循环，finally 里停监听 + 清环境变量。
- expect-error（:161）→ 匹配整行首键（如 `Error:io`）或改成键级断言 `expected_error_key`。
- 限流账本 → 文件锁（`FileStream(FileMode.Open, FileShare.None)` 或锁文件存在性检查）包住 Load→check→Save。
- `CompileModule.cs:27-36` → 写临时文件 + `File.Move(tmp, dst, overwrite: true)` 放 finally/成功路径末尾，`File.Create` 移入 try。

**Snapshot（二-12）**：四个假快照改真拷贝（`new Queue<T>(q)` / `new Stack<T>(s)` / Deque 按其构造器 / SortedSet `new SortedSet<T>(set, set.Comparer)`——注意保留 Comparer）。一行一个，行为立即名实相符。

### 8.2 i18n 收口（对应第三节）

机械化方案，不建议手工逐条改：

1. **先修地基**：`Messages.cs:17-19` 缺 key 时改为开发期抛（`RAVEL_LANG` 缺失/`#if DEBUG` 抛，Release 回退现状），让漏网键在跑测试时自己暴露。
2. **写一条扫描器**（一个 100 行的独立小工具或 CI grep 即可，勿引入 Roslyn analyzer 大件）：对 `.cs` 全量正则找「字符串字面量内含 CJK」且不在 `zh.toml`/注释/messages 键名中的行 → 输出 文件:行号 清单。当前违例（Runtime ~10、Parser ~30、CLI ~60、Extensions ~30、Members 参数 ~19、Generated ~120）会一次性浮出。
3. **分层批量替换**：按层走（Extensions 走 `PluginKit.Fail(Messages.T(...))` 通道——`SysKit.cs:43` 是样板；Parser 把手工消息改 `ParseError(key,...)` 统一定位；Generated 先改生成器模板再重生成，勿手改产物）。
4. **what 碎片参数化**：扩展 `Frame.cs:66-81` ArgNames.Of 为完整类型名表（补 Real/Char），Members 层 `what` 改传类型 → 让 Messages.T 模板内做名称映射（运行时按 RAVEL_LANG 输出中文名）。这样 Generated/Members 的 ~140 处碎片一次性归位。
5. **验收**：切 `RAVEL_LANG=en` 跑 golden，若 golden 含中文错误消息则说明还有硬编码（golden 期望值需同步键化——建议 golden 断言键而非文案）。

### 8.3 相等语义单点化（对应第三节）

目标形态：**一个入口** `SameComparer`（语义 = 语言文档口径的 `==`）：

```
Equals(a, b):
  两者皆冻结 value-like → FrozenCompare.Same（含深度/环保护）
  两者皆未冻结 value-like → record 值相等（现有 StrictSame 行为）
  至少一侧对象/函数/引用语义 → 引用相等
```

- 把 `Operators.cs:128-158` 三套分发收敛进这个单入口；
- `Contains/IndexOf/Distinct`（`ListMembers.cs:11,97`、`SequenceMembers.cs:70`）与 `-`（`ListMembers.cs:132`）、dict 键查找全部改调它；
- IEqualityComparer 的场景用包装器（`ComparerAdapter : IEqualityComparer<RuntimeValue>` 包 SameComparer）。
- **先写语义矩阵 golden**再动手：`[a] == [a]`、`[a].Contains(b)`、`[a] - [b]`、dict 键跨冻结态、自环对象——改前跑一遍记录现状，改后逐格对比，允许行为变化的地方在 golden 里显式标注「修复后预期」。

### 8.4 前门热路径（对应第五节 1-7）

**RList O(n²)（五-1）**：最小侵入 = 改 `NodeFrame` 的 `Results` 背板。子节点数在构帧时已知 → 预分配 `object?[] _results = new object?[childCount]; int _n;`，`Result(i)` 直接 `((RuntimeValue?)_results[i])!`，`WithResult` 写槽位。删除 Frame.cs 里 RList 的 Results 路径；RList 本体保留给真需要持久共享的地方（如 Args）。改动集中在 Frame/Stack 两个文件，风险低。验证：压一个 10⁵ 元素列表字面量的基准，改前 ~秒级、改后线性。

**扫描合一（五-2）**：Lexer 加两个输出标志（如 `_sawMoreControlFlow`、`_sawDirective`），逐字符扫描时顺手置位（遇到 `#` 起始词判一次即可，Lexer 本来就在逐字符走）。`DeclaresMoreControlFlow`/`DeclaresNoLower` 改薄壳：跑 Lexer → 读标志，签名不变、调用方零改动；`Parser.cs:53` 的 `Split('\n')` 删除。三套 `#` 机制合并为一个 `TakeDirective` 数据源。验证：`ravel run` 与 `AstDump` 对同一源比对输出一致（现有 golden 全量回归）。

**int 运算 6 分配（五-5）**：`Operators.cs:299-322` 的 5 个 lambda 提为 `static readonly Func<...>` 字段；错误串改惰性——`Narrow` 改收 `string op`（或 `ReadOnlySpan<char>`）而非拼好的串，失败时才 `$"{x} {op} {y}"`。这样每条 int 加法零分配（BoxedValue 栈分配不计）。

**BindOperator/TraitSlot memo（五-4/6）**：照抄 HasTraitMemo 现成模式（`Interpreter.cs` [ThreadStatic] + version 失效）。BindOperator 键 = `(MemberScope 的 owner ClassVal, op)` → 缓存 `FunctionVal?`；TraitSlot 键 = `(class, trait)`。所有注册表变更路径 bump 同一个 `_registryVersion`（二-9 修完后恰好是同一批位置）。注意：作用域动态定义 op 的场景（罕见）需参与版本号，或 memo 里带 scope id。

**NativeClosure 建 Scope（五-7）**：native 实现已经拿得到参数名 → 改 ControlFrame 直接传值（`Arg<T>` 已是强类型通道），删掉 `Scope.Push()+Define("self")+Define(param)`。保留 `self` 一条（若有 native 真用它——grep 确认使用面后再删）。

**分发顺序（五-3）**：`Lexer.cs:43-67` 重排：先判 `char.IsLetterOrDigit(c) || c == '_'` 走 EmitWordOrLiteral，落空再查算符表；单字符算符改 `static string[] Ascii = ...` 索引取（`c < 128 ? Ascii[c] : c.ToString()`），消掉每 token 的 1-char 分配。

### 8.5 基建统一（对应第四节）

- **Freeze 双胞胎（四-1）**：把 `ContainerFreeze` 的实现搬到 Structures 侧共享类 `FreezeKit`（或让 Runtime 引用 Structures 的——按现有引用方向定），两文件改薄壳转调；`NeedMutable` 统一签名为 `(structure, what)` 抛 RuntimeException，Extensions 侧若必须走 `PluginKit.Fail` 则在 PluginKit 内 catch 转换（一处适配）。两侧已独立复核无调用面交叠，纯机械合并。
- **Cas 双胞胎（四-2）**：`CasNative.cs` 的 11 个 RavelFn 体改一行 `return self.Simplify();`（余类推）。半小时工作量。
- **Guard 统一（四-3）**：`PluginKit.Guarded` 加分类器重载 `Guarded(kind, what, Func<T>)`，8 个本地版删除转调；`RegexNative.cs:52-67` 同名遮蔽必须改名（当前调用哪个全凭 using 顺序，是定时炸弹）。
- **HandleKit（四-4）**：`static class HandleKit<T> { static readonly object _sync = new(); static int _next; static readonly Dictionary<int,T> _live = new(); ... }` 提供寄存/注销/按 id 取（内部 lock）。三处替换后顺带消除 `++_next` 竞态。
- **括号匹配器（四-5）**：抽 `Parser/Scan.cs`（或并入 Lookahead）一个 `int ScanBalanced(int openPos, char open, char close)` 共享实现，6 处调用各自保留外层语义（有的要判内容、有的只要落点）。
- **`At` 守卫/SliceBounds/校验器（四-6/7）**：守卫抽 `Indexing.CheckAt(seq, i, what)`；`SliceBounds` 从 `StringMembers.cs:127` 迁到 Members 共享静态类；5 个参数校验器合并为 `Interpreter.Expect<T>(val, key)`（内部走现成 `As<T>`）。Members 层 ~10 处手写 `is not XxxVal` 逐个替换。

### 8.6 生成器重生成（对应第六节 6）

顺序固定，勿颠倒：

1. 先给运行时补多构造器支持（NSb 构造器瘸腿的前置条件，见 generated 分区报告）；
2. 修模板：实参名 locale 中性（`what` 改传类型键）；`Guarded(..., () => ...)` 改 try/catch 内联（消每调用闭包）；fluent 返回接收者即返回 self（消 DotNetVal 重包）；常量走 `[RavelConst]`；
3. 生成器加 `--version-stamp`：产物头部注释写生成器版本+时间；
4. CI 加一致性校验：重生成到临时目录与入库产物 diff，不一致即 fail（防再漂移）；
5. 全量重生成一次入库。

### 8.7 lib 层（对应第五节 13 与四-9）

- `out +=` → `parts += x` 收集 + 内建 `Join("", parts)`；量最大的是 `encoding.rav`（19 处）与未读的 format/log/glob/xml（同模式照搬）。可写一次性 lib 重构脚本（正则改写 + golden 回归），不建议 56 处手改。
- 手写计数循环 → `Foreach/Map/Fold`（71 处/26 文件）；adaptor.rav 的五处同构循环先合并为一个内部 helper 再看能否直接消。
- `TextEscape/HtmlEscape`、`Tree/TreeWrap`、parseInt、标识符表 → 各留一份（放 generic.rav），其余转调。
- private 漏标（html H2-H5、http `*Task` 一半）：全库 grep 函数名仅被同文件引用却无 private 标记的清单（子代理已有底稿），批量补。

### 8.8 通用验收纪律

- 每个行为修复配一个 golden 用例（错误消息键化断言，勿断言中文文案）；
- 相等语义、冻结语义、trait memo 三个「语义级」改动各配语义矩阵文件（改前快照 → 改后对比）；
- 热路径改动配一个 `ravel run` 大输入基准（10⁵ 列表字面量、深字符串拼接、万点图 In），改前后各跑一次记录数值；
- 建议每类一个 commit（正确性批、i18n 批、热路径批、统一批、生成批），出问题可独立回滚。

## 附录 A：分区覆盖与来源

| 分区 | 覆盖 | 报告要点归属 |
|---|---|---|
| Runtime 核心（Interpreter*/Frame/Scope/RList/BoxedValue/Variable） | 本人全读 | 二-1/4、三 i18n、五-1/2/4/7 |
| Runtime\Values（10 文件） | 子代理全读 | 二-12、三（ListVal 别名/三套相等/RangeVal/FrozenCompare）、五-8 |
| Runtime\Members（9 文件） | 子代理全读 | 三（Slice/空表/what 六风格/As\<T\> 绕过）、四-6/7、五-9/14 |
| Runtime\Builtins（15 文件） | 子代理全读 | 二-3/8/10（SetEnv/Fs 分类）、四-13、五-12 |
| Runtime\BuiltinClasses*（11 partial） | 子代理全读 | 二-8/9、三（相等三套）、四-12、五-5/6/7 |
| Syntax 词法（6 文件） | 子代理全读 | 二-7、三（换行三口径/列号漂移/分层倒挂 Lexer.cs:187→Parser）、五-3 |
| Syntax Parser（11 partial） | 子代理全读 | 二-1/2、三（消息双轨/左值不对称）、四-5/10、五-2 |
| Ravel.Extensions（16 文件） | 子代理全读 | 二-10、三 Extensions 行、四-2/3/4、五-12/15 |
| Ravel.Structures（11 文件） | 子代理全读 | 二-5/6/12、三（Weight 不对称）、四-1/8、五-10 |
| Ravel.Generated（5 文件） | 子代理全读 | 三 Generated 行、四-（生成器）、五-11 |
| Cli 剩余 + Reflect + Compile（7 文件） | 子代理全读 | 二-4/11、三 CLI 行、五-15/16 |
| lib/*.rav（61 文件） | 采样：全读 12 + 6 grep | 二-8（random）、三 lib 行、四-9、五-13 |

> 本报告只读不改；所有行号基于审查时的 checkout。如需对任一条目展开完整证据链（原始分区报告），可随时索取。
