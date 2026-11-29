# Thread.Join(TimeSpan)（轮 101）

对齐口径：net48 oracle 逐字节。输入 `mscorlib.dll` =
`C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\mscorlib.dll`。

## 闭合范围

基线 `publicapi-unmapped-baseline.txt` 288 → 287，
`publicapi-resolved-baseline.txt` 1683 → 1684（gate `closed=1 new=0`、
`regressed=0 gained=1`，EXIT=0）。

闭合的 1 条：`System.Threading.Thread::Join` → `Boolean (TimeSpan)`。

## 实现

**运行时无需改动**：`icall_threadobj_join_timespan(Il2CppObject*, Il2CppTimeSpan)`
早已定义（`src/runtime/src/threadobj.cpp`）并在 `threadobj.h:205` 声明 ——
该文件 `:200-204` 的注释自述「DEFINED ... but were never declared」，
即声明早已补上，只有映射臂缺失。

**映射**（`src/il2cppc/Emit/MethodMap.Thread.cs` 的 `case "Join"`）：
补 `count == 1 && ps[0] == 0x11`（VALUETYPE = TimeSpan）臂，
走 `icall_threadobj_join_timespan`，casts `new[] { "", "ts" }`。
既有 `ps[0] == 0x08`（int32 毫秒）臂保持不变。

`ts` cast 已存在于 CodeGenerator（`:7891` `"V:System.TimeSpan" => "ts"`，
`:3491-3493` 生成 `Il2CppTimeSpan` 局部），无需新增。

## net48 实测契约（oracle 来源，非推断）

`probe-threadjoin` 六形态逐字节一致（双 271B，sha
`54c34fbe344c5ae8c139cfdb0b2c132110f56f6411785d1abf45a57ea7a584ee`）：

| 形态 | net48 |
|---|---|
| `Join(TimeSpan.FromMilliseconds(5000))` 于运行中线程 | `ok=True`，worker 写可见 |
| `Join(TimeSpan.Zero)` 于已结束线程 | `ok=True` |
| `Join(new TimeSpan(-10000))`（= Timeout.Infinite） | `ok=True` |
| `Join(TimeSpan.FromMilliseconds(1))` 于睡眠 300ms 的线程 | `ok=False`，随后 Join 拿到 worker=7 |
| `Join(TimeSpan)` 于**未启动**线程 | 抛 `ThreadStateException` |
| `Join(TimeSpan.FromMilliseconds(3e9))`（超 int32 毫秒） | 抛 `ArgumentOutOfRangeException` |

注：用例用 `new TimeSpan(-10000)` 而非 `Timeout.InfiniteTimeSpan` ——
后者在本编译器无映射（`System_Threading_Timeout_sf_InfiniteTimeSpan`
未声明，实测 cmake 构建失败），属另一未闭合项。

## 验证

- [BASH] `scripts/difftest.ps1 -Case probe-threadjoin`：`ok=True`，双 271B，
  sha `54c34fbe...`，diff=0，EXIT=0
- [BASH] **变异**：`threadobj.cpp` 的 `timeout.ticks == -10000` 分支由
  `join_timeout(self, -1)` 改为 `(self, 0)` → RED，`firstDiff=125`；
  恢复（Copy-Item）→ GREEN，`// MUT` 清零
- [BASH] 回归 10 用例（threadcase/threadcase2/threadops/threadops2/
  diffthread001/diffthread002/diffthread004/bgthread/threadsync2/threadsync3）
  全 `ok=True`
- [BASH] `scripts/green-gate.ps1 -CaseFilter probe-threadjoin`：PASS，
  ABI `checked=5845 match=5845 mismatch=0`
- [BASH] C0：g++ `threadobj.cpp -Wall -Wextra` **4 条既有警告**
  （`:57` `Il2CppClass` 聚合初始化的 `-Wmissing-field-initializers`，
  经 HEAD 版同文件对照同为 4 条 ⇒ 非本轮引入）；
  `dotnet build src/il2cppc/il2cppc.csproj -c Debug --no-incremental` 0 警 0 错

## 过程缺陷与纠正

1. **用例三次编译失败**：`new ThreadStart delegate {...}` 语法错（CS1526）→
   改 `new Thread(delegate {...})` → 又 CS0121（ThreadStart/ParameterizedThreadStart
   二义）→ 最终 `new Thread(new ThreadStart(delegate {...}))`。
   判据：匿名方法必须显式标注委托类型。
2. **`Timeout.InfiniteTimeSpan` 触发未闭合项**：cmake 报
   `System_Threading_Timeout_sf_InfiniteTimeSpan was not declared in this scope`。
   改用 `new TimeSpan(-10000)`（同一载体）绕开；该项登记为后续切片。
