# 标准库（lib/）二轮深审报告 — Ravel 7.99

> 审查范围：lib/ 全部 61 个 .rav（约 230KB），逐行读完；视角=①结合紧密度（lib↔C# 内建重叠、模块间重复、依赖图）②优化提速 ③重构 ④文件组织。
> 本报告与《审查报告-Ravel 7.99.md》（引擎与运行时一轮审查）互补，聚焦脚本标准库。
> 事实来源：7 个分区子代理报告 + 本人完整复读 predefined/encoding/args 3 份 + 13 项关键声明的逐一抽验（抽验 13/13 命中）。行号基于根 lib/（bin/**/lib 为构建副本未计）。

---

## 一、全库总账（实测）

| 项目 | 实测值 | 备注 |
|---|---|---|
| `out +=` 拼接 | **56 处 / 10 文件** | encoding 19、format 6、log 6、glob 5、text 5、html 4、table 4、repl 3、iterator 2、xml 2；markdown `cur+=c`、csv Grid 拼接等变体写法尚不在内 |
| 急切 assert 消息 | **40 处** | `assert (cond) ("…"+x+"…")`，非失败路径也拼串（见 🔴-1） |
| 手写计数循环 | 约 71 处 | 不用内建 Map/Foreach/Range；分区统计：core2 22、net 6、text~8、obj 5、web 10、big 7、fp 若干 |
| 错误通道 | 四通道并存 + 第五种 | assert / throw 泛型 Exception / 专用异常类（0 处！）/ try+红字；adaptor 另有 `"?"` 哨兵第五风格 |
| 中文标识符 | 27 个（全部在 adaptor） | 公开 API 层判定为设计，私有层 18 个混排 |
| UTF-8 BOM | 3 文件 | uuid.rav:1、glob.rav:1、structures.rav:1（其余 58 文件无） |

**预载机制**（predefined.rav 全读）：40 个类型别名（int:=System.Integer 等）+ 库实现的 while/callcc/try/throw + **硬性预载 12 模块**（:73-85 numbers/monad/iterator/cached/generator/sorting/time/keys/exceptions/expected/amb/bench）。预载件允许裸全局名；未预载件应 `ravel` 包裹——两种纪律并存但执行不一（违例：expected/time 裸灌 Ok/Err/Expect/Time/Now 最占坑全局名，generic/singleton 未包裹；正面样板：keys.rav:84-86 名空间+定点别名导出、args.rav 全库组织标杆）。

---

## 二、🔴 正确性与高危

1. **assert msg 急切求值（全库性）** — `SysCore.cs:20` `Assert(RuntimeValue cond, RuntimeValue msg)` 收已求值值，Ravel 急切求值 → 40 处 `assert (…) ("…"+x+"…")` 每次调用都拼错误串。热循环内是真金白银：random.rav:42-47（Weighted 逐项两条消息+两次 Count()）、encoding.rav:169/171（Unhex 逐字节）、bits.rav:4（每次位操作）、format.rav:20（每占位符）、variant.rav:63-64（逐成员）。与引擎侧 Operators.cs:301 先拼错误串同源。**修法**：Assert 接受函数态 msg、失败才调用（一处运行时改动），lib 侧 40 处改 `() => "…"`。
2. **http.rav:62-71 Spec 浅拷贝污染调用方** — `opts.Copy()` 后 `:69 h` 仍引用调用方同一 headers dict，`:70 h.Set "content-type"` 直接改写调用方对象。
3. **random.rav:13-16 取模偏差** — Below `%n` 偏差蔓延 Int/Choices/Shuffle/Sample；Bool/Bytes 靠碰巧整除无偏（换 Next 域即翻车）。修一处拒绝采样即可；IRandom 契约无 Next 域断言。
4. **test.rav:22-27 Equal 假阳性** — 先 `"${actual}"/"${expected}"` 字符串化再比较，`Equal "x" 1 "1"` 通过。应先值比较，失败消息才字符串化。标准测试库自身的坑。
5. **隐藏循环依赖（单独使用即断）** — jsonfs.rav:77-78 调 `Io.PathOf/Io.File` 但只声明 using "path.rav"（io↔jsonfs 循环）；iomem.rav:10 调 `Io.Lines` 未声明 io（io↔iomem 循环）。Io 不在预载集，单独 using jsonfs/iomem 后调用即运行时找不到。
6. **靠加载行序存活的隐形依赖** — monad.rav:3,8 缺 using "generator.rav"、iomonad.rav:16,63 缺 using "monad.rav"；iterator.rav 全文 0 using 却依赖 monad/generator/sorting/predefined 四方（顺序只活在 predefined.rav:75-79）；optics.rav 实际用 monad 的 Some/None 未声明；test.rav:17,30 裸用 `Expect`（定义在 expected.rav:44，全局裸名）零声明；structures.rav:3-50 依赖 monad/iterator/keys 的接口零声明。**单独加载任一件即 NameError。**
7. **amb.rav:28-39 All 死延续泄漏** — One 已修同问题，All 未套用。
8. **exceptions.rav:45 加载即 SetErrorHook** — import 副作用改进程行为，不可撤。
9. **bench.rav:21 n=0 除零**。
10. **lisp.rav:10,12 cons/cdr 是 O(n) 全拷贝** — 连续 cons 造表 O(n²)，与其核心用途相悖且未声明代价。
11. **IMonad.SelfOr 声明必需但三 impl 缺失**（monad.rav:15 `=_`；Generator/GeneratorCursor/Action 未提供，调用即断风险）。
12. **IO/JSON 语义陷阱**：io.rav:198-201 Url.Exists 把 5xx 当「存在」；http.rav:203-206 Size 无 content-length 时退化为全量 GET（一次 Size 最多 2 个请求）；SysEnv.cs:35-42 空串当删除变量（引擎侧，一轮已录）。
13. **httpd.rav:265 异常直发客户端且泄漏 e.Message**；mdollar 模块加载期 glob IO（docsite.rav:50）。
14. **glob.rav:68 每次调用重编译正则** — Match/Filter/FindIn/EachDir 每条目重译重编同一模式，无模式缓存。

---

## 三、🟡 结合紧密度

### 3.1 应下沉 C#（运行时是 .NET，能力就在旁边）

| lib 手写 | 位置 | C# 侧现成 |
|---|---|---|
| UTF-8 编解码 90 行 + Base64 | encoding.rav:5-88,92-133 | Encoding.UTF8 / Convert.FromBase64String |
| CRC-32 逐位 8 轮 | hash.rav:38-57 | 表驱动（顺带删 hash→bits 依赖） |
| digit-of 16 轮线性扫 | encoding.rav:138-148 | 算术 `(c<='9') ? c-'0' : …` |
| 手写 11 行 IndexOf / Sub≡Slice | markdown.rav:13-23,5-7 | 内建 IndexOf/Slice（httpd.rav:15、http.rav:39 同库在用） |

### 3.2 lib 内重复家族（逐字/同构双胞胎）

- crypto.rav:7 BytesOf ≡ hash.rav:34（crypto 已 using hash，删副本）；crypto.rav:11-16 Together 手写双 Foreach ≡ 内建 Concat
- csv.rav:16-21 与 table.rav:86-92 集-列 helper 两套（table O(n)、csv O(n²)，收敛共享 ColumnsOf）
- http.rav:36-44 与 httpd.rav:145-151 Charset 解析双胞胎 → 下沉 encoding.rav
- markdown.rav:124-139 Table 手搓 ≡ html.rav:213-231 Html.Table（弃用现成的）
- html.rav:12-14 TextEscape 手造 &<> 子集 vs 同文件 :62 在用 Encoding.HtmlEscape —— 同文件两套转义
- Pad 三胞胎：repl.rav:103 ↔ format.rav:58 ↔ html.rav:118（repl 未引 format 自造轮子）
- variant.rav:55-58/42-49 与 enum.rav:31-55 元编程样板逐字重复（「holder 读块成员」「扫父过滤 builtin」）
- 「找首个命中」家族 4 处手写全量扫描（variant.rav:85、enum.rav:74-78/138-140、log.rav:10-12）vs iterator.rav:269/275 Find/TryFind
- http.rav:79-90 与 :124-135 TrySpec/TrySpecTask 孪生（仅 Sleep↔After 一处差）；repl.rav:463-481/515-521/606-614 三份 try+eval+打印
- **iterator 遮蔽矩阵**（能力矩阵实测）：C# 侧 SequenceMembers.cs:9-112 为 list/set/dict/pair 装了 22 个同名方法且内建优先（Traits.cs:36 先查 receiver.MemberScope）→ iterator.rav 同名默认对这 4 类容器是死路径；string 另遮蔽 5 个。iterator 的 Take/Skip/Where/Map 惰性 Generator 对内建容器「名存实亡」。真正独有增值：Chunk/Zip/Group/Frequency/Flatten/ToDict/TryFirst/TryFind/SeekIn callcc 早退。**维护陷阱**：文件头应写遮蔽矩阵。
- adaptor.rav:462/511/581/599 调 Sorting.Sort 无 using（靠 predefined 全局兜底）——依赖图上看不见这条边
- dataclass.rav:51-67 Eq 手写逐元素比较（iterator.rav:116 Zip+All 现成）；log.rav:8-14 Foreach+标志位手造 Contains

### 3.3 依赖图修正

- **enum.rav:1 using "io.rav" 死依赖**（全文 0 命中 Io/File/Dir/print），连带拖 tasks/path/iomem/jsonfs 全家桶 → 删
- **io 拆 hub 三步走**（io.rav 现为「名字总店」）：① IEntry/IFile/IDir（io.rav:3-19）提升独立零依赖 iovfs.rav，xml/iomem/jsonfs/zip 只引它+各自所需；② PathOf 下沉 path.rav（sqlite.rav:70 删逐字副本）；③ *Task 三糖（io.rav:69-71）外移 ioasync.rav —— 同步用户不再背 7.6K tasks 调度器；io.rav:27-44 十五行政名再导出同裁
- repl.rav:3 引 io 只用 Io.File 三处（530/554/573）；:4 引 docsite 仅为 :435 Tutorial 菜单一处；:1 引 native 冗余——三处连带全是 io hub 的放大器
- path.rav 全文 370B 纯改名转发；同一能力三套称呼（System.PathJoin/Path.Join/Io.Join）——PathOf 下沉后升格为「System 路径唯一绑定层」，值得保留；否则并入 io
- 模块机制侧（引擎但影响 lib）：Interpreter.Modules.cs ResolveReferences:23-24 多命中**静默退回 GlobalModule** vs ResolveModulePath:59-60 抛 ambiguous_import——同歧义两处理；FindModuleFiles:41-48 每次解析最多 3×N 次 File.Exists；`use`（特质应用，SysReflection.cs:11-13）与 `using`（模块导入）一词之差语义无关——命名陷阱

---

## 四、优化提速

1. **out += 56 处全库清单**（见总账表）——NSb（StringBuilder 绑定，Ravel.Generated/NSb.cs）**全库 0 处使用**；统一切 NSb 或「列表收集+Join」可一次性消除 O(n²) 主体。热点前三：encoding.rav 19、format.rav:25-48 Fmt 主扫、csv.rav:56-96 Grid。
2. 急切 assert 40 处（🔴-1）。
3. 分文件热点：
   - text.rav:31 IsBlank 调 Words 全量分词只为判空 → Trim+IsEmpty O(n) 零分配
   - docsite.rav:58,107 每页 Nav 重新 Read+TitleOf，Build 逐页调 → O(N²) 文件读，缓存标题即可
   - zip 成员表反复全量重取：List/Pick/EntryName/FileOf/Info 各触发 Native.ZipList，一次浏览扫 4-5 遍 → Handle 不变可缓存
   - table.rav:102-110/147-151 每格两次字符串化+AllNum 第三遍 → 先物化字符串矩阵；:20-28 IsWide 命中后仍扫完 12 段
   - log.rav:63-70 Emit 每行 AppendText 逐次开关文件 → 批量/缓冲入口
   - sqlite.rav:16-24 One/Value 先 All 全量物化所有行再取首行
   - tasks.rav:243-246 Poll 四遍扫描（Where+First+IndexOf+Remove）
   - set/dict/Scope 的 Count 走 IList 线性默认（iterator.rav:290-294）→ 照 :312-314 string 直通模式在 C# 侧补 O(1)
   - iterator.rav:152-171 Distinct/Reverse/SortBy「ToList→内建」双份账本
   - 循环条件每轮重调 Count()/Length()：types.rav:27,37,50、text.rav:119,121、table.rav:128,139、format.rav:81 → 缓存 n
   - adaptor.rav:226-238 发射器重复反射（EmitStaticMethod 先 RankKey 内含 ParamsOf/RetOf，EmitOne 又重算）→ ps 一次取出贯穿
   - cached.rav:9-19,30-35 手写 same 线性扫 memo → dict 键
   - generic.rav:29 (cs.Skip 1).Foreach 每名字复制字符列表；func.rav:5 got+[x] 递归 O(n²)；radix.rav:15 `out=(string..)+out` 前置拼接 O(len²)
4. glob.rav:13-46 ToRegex 逐字符 while+out += O(n²)；regex 模式缓存见 🔴-14。

---

## 五、重构清单

### 5.1 死代码（零引用，实测 grep）

- tasks.rav:317 cmdTask 裸全局死代码（ravel "" 之外、模块体之外，全库零调用）
- html.rav 双序列化器：Render(:100-116) 与 Pretty 并存，Render 全库零调用（仅 Pretty 被 docsite 用）——二选一；连带死面 H2-H6(:191-196 H2-H5 private 零引用/H6 公开零引用)、Table/BaseCss(:241-257)/Page/El≡Build(:41)/Raw/Frag/P/Blockquote/Ol/Img/Hr/Br 全零消费者
- terminal.rav:47-61 色快捷家族 14 导出零调用（Red≡Bad/Green≡Good/Yellow≡Warn 三对重复；实际消费者 repl 用原生 "[red]…" 字符串——两套竞争 API）
- adaptor.rav Known:65/InOk:66/OutOk:67 三连死、SkipNote:192-196 零调用；repl.rav Colored:78-82 零调用；httpd.rav:103 JsonText 零引用
- markdown.rav Sub/Find/Code/Bold/Head/Table 公开但全库零外部调用（docsite 只用 LineAt/Tail/Inline/TitleOf/Md）
- text.rav Tree(:113-134) 全库零调用 ≡ TreeWrap 大宽度版 → 删或一行转发；optics.rav Preview:187≡GetAll:212、IApplicative:35-43 全库无 impl 无引用、Index:167≡KeyAt:173
- app.rav 带打印副作用的演示脚本混进 lib（应移 samples/）；cas.rav(19B)→native.rav(25B) 两级零内容中转（留一个）；numbers.rav 9 行纯标记接口可并入 predefined
- iterator.rav:284 IEnumerator 重复声明父接口已抽象的 GetEnumerator；:38-44 IEnumerable.Bind 与 IMonad.Bind 默认逐字同（死码）；:324-333 Enumerator 内 Count/At 与 IList 默认逐字重复；11 个空 `impl (IMonad X {;})` 疑似冗余（Traits.cs:118-137 显示 impl 已把父接口计入注册，删一处验证后全删）

### 5.2 private 漏标

repl.rav 8 件（Segments:25/Row:84/Pad:103/Balanced:127/Window:160/PageOf:167/Banner:179/Editor:210，唯一外部入口 Repl.Run:591）；enum.rav:27 Collect、table.rav:80 Build、markdown.rav 7 件、zip.rav:38 Members（收裸 int Handle）、glob.rav:6 Meta、log.rav HandlerStack、amb.rav AmbNext；对照正面样板：args.rav、terminal 结构标记纪律。

### 5.3 命名与语义

- Quote 撞名异义：text.rav:92（反斜杠转义）vs csv.rav:7（CSV 引号）——改名其一
- Response 同名异构：http.rav:6 客户端 vs httpd.rav:66 服务端，零共享零互引 → ClientResponse/ServerResponse
- IEntry.Delete 语义漂移：io.rav:72 删文件 / iomem.rav:26,38 清空（实为 reset 顶删除名）/ jsonfs.rav:28、xml.rav:112 从父摘除 / zip.rav:61 直接 throw——接口未约定契约
- 同构操作三种命名：按 wantDir 过滤 io.rav:124/zip.rav:73 叫 Pick、iomem.rav:51/xml.rav:76 叫 Filter
- sqlite.rav:10 Db.Where 返回数据源路径（与 SQL WHERE 正面相撞）→ Source；regex.rav:68 单字母 C → Compile；zip.rav:38/99/93 Members/Node/Entry 同物三名
- variant/enum 父检查两风格：enum.rav:14 名义 `<: enum` vs variant.rav:43 鸭子式 `Contains "Values"`；flags 与 enum 的 Of 语义分叉无注释（enum.rav:72-83 未知值抛错 vs 经 Patch:135-148 合成无名值）
- log.rav:17-24 未知名静默按 info 处理（与 SetLevel 的 assert 不对称）；:50
- Pad 家族不对称（format.rav:58 Pad≡PadR 自定义填充版、PadL:63 无法自定义）→ (左/右/中)×(fill 可选) 三函数
- format.rav:34 vs :44 '{' 未闭合报错而孤立 '}' 直通
- table.rav:164-165 源码内裸换行字面量（他处均 "\n" 转义）——防 CRLF 保存事故
- 判型风格混用：`typeof ==`（format/table）vs `(x : 类型)`（types）；predefined `::=` 与 `:=` 混用；singleton 小写 vs 其他大写类型名；class/type 都别名 System.Type 且 class 撞语法关键字；print(predefined:44 手写 ToString) vs iomonad PutStr 裸传——对内建自动转字符串假设相反
- 中文标识符（adaptor 独有 27 个）：公开 API 签名上的 类型/模块/成员/类名/源码/路径 等与 examples 生态一致（判定为面向中文用户的 API 设计 ✓）；私有层 18 个（基/实参/真名/袋/局/有/理由…）与同文件英文命名混排，单字 袋/局/有 难检索 → 建议私有层统一英文

### 5.4 错误通道规范

四通道并存且**专用异常类全库 0 处**（而 IndexError 已在 iterator.rav:236,298 示范）；分型捕获无从做起；exceptions.rav:5-32 的 Ex.Try/Throw 钩子体系无人接入。建议：定一份「通道选择准则」（用户输入校验→assert；编程错误→专用异常；跨模块契约→typed）。

---

## 六、文件组织

### 6.1 体量与卫生

- 体量失衡：adaptor 25.6K（可拆，见 6.3）、repl 17.9K（不必拆）、iterator 10.9K（四合一职责可接受）；微文件 cas.rav 19B/native.rav 25B/app.rav 196B/numbers.rav 175B/func.rav 316B/path.rav 370B
- BOM 清理：uuid.rav/glob.rav/structures.rav 三件
- lisp.rav 判定为装饰件（自认无符号类型无宏，:3-4；cons/cdr O(n) 拷贝）→ 移 examples/compat，apply/begin/end 并入 func/iterator 后退役
- docsite.rav 是应用不是库（:8-9 硬编码 "docs/tutorial"/"Ravel 语言教程"、:50 加载期 glob IO、唯一消费者 repl.rav:435）→ 移 apps/ 或参数化 SRC/SITE；markdown.rav:191 「注意：」docsite 专属约定随之上移（给 Md 加 note 前缀选项）
- structures.rav:50 IDict impl 游离文件尾 → 归回 SortedDict 组；io.rav:1/21-23 using 被接口定义拦腰截断 → 归拢文件头

### 6.2 分组建议（按域）

```
types/     dataclass、variant、enum、copyable（互为家族，variant 构建于 dataclass 之上）
testing/   test.rav（改名 suite.rav 一类）+ 显式 using "expected.rav"
runtime/   log、singleton、time、exceptions、expected、bench、amb（预载词汇组）
interop/   structures、copyable 性质的纯 impl 桥接件（import 即全局生效，应写文件头）
iofs/      io、iovfs（新）、ioasync（新）、iomem、jsonfs、path、glob、zip、sqlite
text/      text、format、table、csv、encoding、radix、html、markdown（Word/表格/转义家族）
net/       http、httpd、regex？（regex 与 glob 同属模式域）
fp/        iterator、generator、monad、iomonad、optics、func、generic、cached、keys、sorting、random、hash、crypto、uuid、bits
dev/       repl、adaptor（+ 拆分件）
```
**迁移成本**：子目录破坏全库 `using "dataclass.rav"` 式字面路径（variant.rav:25 等），需一次性批量替换或保留旧路径 shim；**Ravel 的 using 无子路径解析先例**（唯一带路径的 using 是 plugins DLL）——落地前先验证解析，否则退而求其次：平铺+统一前缀命名+排序约定。lib-big 同判：不建议贸然新建 dev/。

### 6.3 adaptor.rav 拆分表（核心交付）

单文件混装 5 个互不相干的域（封送映射/反射查询/C# 发射器/门面 API/构建管线；:210 前向引用 200+ 行外的 :455/:427/:481 是域交错的结构性证据）：

| 新文件 | 带走行区间 | 内容 | 拆后依赖 |
|---|---|---|---|
| map.rav 封送表 | 6-67、86-118、130 | RankOf/GetterOf/FallbackOf/Known（顺手删 InOk/OutOk 死件）/CsName/TypeUsable/Pad2 | 无 |
| reflect.rav 反射查询 | 69-84、402-409、422-455、495-501 | NameOf/StaticOf/RetOf/ParamsOf/ParamTypesOf + Prop/Field 查询族 | map |
| emit.rav 发射器 | 120-128、132-264（删 SkipNote）、266-400、411-420、465-493 | Names/RankKey/MakeExpr + EmitOne/EmitStaticMethod/Usable/CtorKey/EmitCtor + EmitClassOne/EmitClassMember + 四件 Emit*Prop/Field | map+reflect |
| build.rav 构建管线 | 545-575 | RefsOf/Write/Build | reflect |
| adaptor.rav 门面（保留原名） | 1-5、457-463、503-543、577-644 | ravel 声明 + PropsOf/AllOf/Cs + AllOfClass/CsClass 编排 | reflect+emit |

依赖为无环 DAG；`using "adaptor.rav"` 与 9 件公共 API 签名不变（examples/adaptor_class.rav、adaptor_from_ravel.rav、tools/mkadaptor.rav:82 零改动）。五组同构对（EmitOne↔EmitClassOne、EmitStaticMethod↔EmitClassMember、RankKey↔CtorKey、Usable↔UsableClass、四件 Emit*Data 四合一）落进同一 emit.rav 后合并阻力最小，宜同步做。代价提示：拆后子模块内部件须放开 private（Ravel 无可验证的再导出机制），靠门面约束使用面。

**repl.rav 不必拆**：Editor 单类状态内聚（Pages/Z/Y/X 全在类内），拆文件反致跨件传态；先做 TryEval 三合一（:463/:515/:606）与 8 件 private 补标收益更大；仅当将来有第二着色消费者再抽 Segments+Tint 为 highlight.rav。

### 6.4 io 家族拆 hub（三步走，见 3.3）

iomem 二选一：EachLineAction(:9-11 唯一 Io 触点)移回 io 侧（io.rav:37 本就再导出它）→ iomem 成纯数据类循环消失；或整文件并入 io。jsonfs 同理：JsonFile/JsonOf(:77-78 唯一 Io 触点)挪入 io.rav（:42-44 本就再导出）→ jsonfs 退化为纯 JsonNode 模块。

---

## 七、建议处理顺序

1. **正确性批**（一次 commit）：🔴-1 assert 惰性化（运行时一处+lib 40 处）、🔴-2 http 深拷贝、🔴-3 random 拒绝采样、🔴-4 test.Equal 值比较、🔴-5/6 依赖声明补全（io 循环两件+行序存活五件）、amb.All、bench 除零
2. **io 拆 hub**（iovfs.rav 提升 → PathOf 下沉 → ioasync.rav）+ enum 死依赖删除 + adaptor 的 Sorting.Sort 显式声明
3. **性能批**：out += 56 处统一切 NSb/Join（可写一次性重构脚本+golden 回归）、急切 assert 随 1 落地、glob 模式缓存、docsite 标题缓存、text.IsBlank、set/dict Count O(1) 直通
4. **下沉 C# 批**：encoding UTF-8/Base64、hash CRC-32、（可选）glob ToRegex
5. **去重批**：crypto BytesOf、csv/table ColumnsOf、Charset 下沉、markdown.Table→Html.Table、TextEscape→Encoding.HtmlEscape、Pad 家族、variant/enum 元编程样板抽 helper
6. **死代码清扫**：html 双序列化器二选一+死面、terminal 色系家族、cmdTask、adaptor/repl 死件、markdown 公开面收编 private
7. **组织批**（最后、单独 commit）：adaptor 五文件拆分、docsite/app/lisp 迁出、BOM 清理、分组（先验证 using 子路径解析，不行则前缀命名）、错误通道准则文档化

> 验收纪律同第一份报告：每类一 commit 可回滚；golden 测试先行（tests/ 已有 .rav golden 框架，Cli 层 GoldenTestRunner 的 try/finally 缺陷见第一份报告 🔴，先修再跑）。
