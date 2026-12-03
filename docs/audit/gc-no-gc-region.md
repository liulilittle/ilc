# System.GC — TryStartNoGCRegion / EndNoGCRegion / WaitForFullGC*（轮 126）

## 需求
net48 `System.GC` 的 8 个成员无映射臂：
- `TryStartNoGCRegion(long)` / `(long, bool)` / `(long, long)` / `(long, long, bool)`
- `WaitForFullGCApproach()` / `(int)` / `WaitForFullGCComplete()` / `(int)`
- `EndNoGCRegion()`

## 第一性原理推导（全部由 net48 oracle 实测，非文档）
- `TryStartNoGCRegion(1)` → True；**无 End 的第二次 start** → InvalidOperationException。
- `TryStartNoGCRegion(-5)` / `(1000, -1)` / `(1000, 2000)` / `(2147483647)` → ArgumentOutOfRangeException。
- `TryStartNoGCRegion(1, 0)` → **True**（lohSize 0 = 未指定，不校验上界）。
- `EndNoGCRegion` 的**进程首次调用恒抛** InvalidOperationException，且**消费** region
  （`s1→e1 抛`，随后 `s2→e2 ret`，`s3→e3 ret`）；无 region 时也抛。
- `WaitForFullGCApproach/Complete` 的所有合法超时（0/1/1000/-1）→ `NotApplicable = 4`
  （ildasm 枚举值：Succeeded 0 / Failed 1 / Canceled 2 / Timeout 3 / **NotApplicable 4**）；
  超时 < -1 → ArgumentOutOfRangeException。

## 运行时改动（`il2cpp_gc_api.h` / `gcapi.cpp`）
- `icall_gc_try_start_no_gc_region_core(totalSize, hasLohSize, lohSize)`：共享校验
  （totalSize>0；lohSize<0 或非 0 且 >totalSize → AORE）+ 单 region 标志 + 100 MiB 上限。
- 四个**独立**运行时入口（C++ 无默认实参）：
  `icall_gc_try_start_no_gc_region(int64_t)` / `_loh(int64_t,int64_t)` /
  `_disallow(int64_t,bool)` / `_loh_disallow(int64_t,int64_t,bool)`。
- `icall_gc_end_no_gc_region_public_with_state()`：首次调用抛并清 flag，其后按 flag 判定。
- `icall_gc_wait_for_full_gc_approach(int32_t)` / `_complete(int32_t)`：<-1 抛 AORE，
  否则返回 4。

## 转译器改动（`MethodMap.GC.cs`）
- `case "TryStartNoGCRegion"`：按参数码直选四个重载入口（0x0A int64 / 0x02 bool）。
- `case "EndNoGCRegion"`：改指 `_with_state`（原 `_public` 只覆盖「永不授予」的旧语义）。
- `case "WaitForFullGCApproach"` / `"WaitForFullGCComplete"`：0 参注入 `-1`，1 参直传。

## 关键坑：drop + appendLiterals 不能配合
首版用单个 4 参入口 + `casts={"l","drop","l","drop"}` + `appendLiterals` 表达缺省槽。
`EmitIcallCallArgs` 对 `drop` 槽 `continue`（不发射），而 `appendLiterals` 只在**末尾**
追加（`CodeGenerator.cs:14149`），二者无法表达「跳过中间槽、保留尾部字面量」→
2 参重载只收到 1 个实参。改为**每重载独立运行时入口**后命中。

## 关键坑：`long` vs `int64_t` 的声明/定义必须逐字一致
声明写 `long`、定义写 `int64_t` 在 C++ 里是同一类型，但跨 TU 的声明不一致会让
链接器看到不同 mangled 名（实测 `undefined reference to ... try_start_no_gc_region(long)`）。

## 证据
- `probe-gc126` difftest `ok=True`，双 444B，
  sha `6e4da9d3aa2626b16d3387f8df7ca431f939d142d7a21e3b1e8dd2aa4bb0ff3f`。
- 变异 V1（NotApplicable 4→1）RED `firstDiff=321`；V2c（去掉首次 end 抛）RED `firstDiff=11`；
  V3（lohSize==0 放行改拒绝）RED `firstDiff=62`；V4b（上限 100MiB→int64max）RED `firstDiff=239`。
  恢复后 MUT=0，difftest 复绿。
- 单元 4264/4264（新增 10 + 修正 1 条既有断言）；green-gate `-CaseFilter probe-gc126` PASS。
- 基线 172/1811 → **164/1819**；`publicapi_unmapped_gate` closed=0 new=0 regressed=0，EXIT=0。
- C0：`gcapi.cpp` g++ `-Wall -Wextra` 0 error；转译器 Debug+Release 0 警 0 错。

## 遗留
- 100 MiB 上限是**本机实测点**（104857600 True / 2147483647 AORE）；探针未覆盖
  100MiB..int64max 的边界（net48 在该区间触发进程 abort，属 memory.md 轮106 已登记的
  环境脆弱点，单独进程复测无输出）。上限本身不可由 difftest 逐字节裁定，登记为范围限制。
- `WaitForFullGC*` 的 Timeout(3) 分支未实现（无通知队列，永不超时）。
