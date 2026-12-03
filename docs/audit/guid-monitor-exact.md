# Guid ParseExact / TryParseExact / 4-arg ctor + Monitor TimeSpan/IsEntered (轮 111)

## 范围

6 条 publicapi 行：
- `System.Guid`：`.ctor(int, short, short, byte[])`、`ParseExact(string, string)`、`TryParseExact(string, string, out Guid)`
- `System.Threading.Monitor`：`IsEntered(object)`、`TryEnter(object, TimeSpan, ref bool)`、`Wait(object, TimeSpan, bool)`

基线：unmapped 230→224（closed=6 new=0）/ resolved 1741→1747（gained=6 regressed=0）。

## net48 语义（本机 v4.0.30319 实测）

### Guid ParseExact / TryParseExact

| 格式 | 输入形状 | 空白 |
|---|---|---|
| D/d | 36 字符，dash 在 8/13/18/23 | 仅边缘 trim |
| N/n | 32 hex | 仅边缘 trim |
| B/b | `{D}` | 仅边缘 trim |
| P/p | `(D)` | 仅边缘 trim |
| X/x | `{0xH..,0xH..,0xH..,{0xH..,...}}` | **整串移除全部 char.IsWhiteSpace** |

X 形式字段（实测决定性问题）：
- Data1 必须 fit 32 位（`0xFFFFFFFF` ok，`0x100000000` FormatException；前导零 `0x00000001F` 值 0x1F ok ⇒ 值域校验，非位数校验）
- Data2/Data3 取低 16 位（`0x12345`→`0x2345`、`0xFFFFFFFF`→`0xFFFF`）
- Data4 每字节 fit 8 位（`0xFF` ok、`0x100` FormatException；`0x00FF` ok ⇒ 值域校验）
- `0x` 前缀必需、大小写不敏感（`0X` ok）；缺前缀失败

异常：null 输入 → `ArgumentNullException`（ParamName "input"）；null 格式 → ANE（"format"）；其他失败 → `FormatException`。格式串长度 ≠ 1 → FormatException。

`TryParseExact` 失败时 out 槽 = `Guid.Empty`（与其他 TryParse 的 verify-then-mutate 不同）。

### Guid(int, short, short, byte[])

byte[] 必须恰好 8 字节：null → ANE（ParamName "d"），其他长度 → ArgumentException（无 ParamName）。

### Monitor 三条

- `IsEntered(obj)`：调用线程持有（任意重入深度）→ true；空闲或他人持有 → false；null → ANE。
- `TryEnter(obj, TimeSpan, ref bool)`：flag 写入获取结果；flag 已 true → ArgumentException（先于 null/timeout 检查，实测 `TryEnter(null, TimeSpan.Zero, ref true)` → ArgumentException）；ticks 按 `ticks/10000` 截断，越界 → AORE（"timeout"）。net48 为 void。
- `Wait(obj, TimeSpan, bool)`：同一 ticks 转换；exitContext 为精确 no-op（无 sync context）；超时 false / pulse true；非持有 → SynchronizationLockException。

## 实现

- `src/runtime/include/internal/guid.h` + `guid.cpp`：`il2cpp_guid_ctor_components8`、`il2cpp_guid_try_parse_exact`、`il2cpp_guid_parse_exact_strict`；匿名命名空间 `TrimWhitespaceEdges` / `RemoveAllWhitespace` / `ReadHexRun` / `IsHexPrefix` / `ParseXForm` / `ParseFixedForm`。
- `src/runtime/include/internal/monitor.h` + `monitor.cpp`：`il2cpp_monitor_is_entered`、`il2cpp_monitor_try_enter_timespan`、`il2cpp_monitor_wait_timespan_exit`。
- `src/il2cppc/Emit/MethodMap.Guid.cs`：3 臂（含 4 参 ctor 与 11 参 ctor 的 ps.Length 区分）。
- `src/il2cppc/Emit/MethodMap.Monitor.cs`：3 臂。**关键顺序修复**：`TryEnter(obj, TimeSpan, ref bool)` 臂必须排在 int 版之前 —— TimeSpan 也编码 0x11，int 版臂的 `ps[1] is 0x08 or 0x11` 会吞掉它。
- `src/il2cppc/Emit/CodeGenerator.cs`：`isMonitorTimeSpanFlag` 的 bool* flag-cast 扩到新的 TimeSpan icall，并接受 `FieldAddrExpr`/`StaticFieldAddrExpr`（lambda 捕获的 ref 局部被提升为 display class 字段，probe-mon111 的 `ref t5`）。

## 范围限制（文档化，非分歧）

- `Guid.TryParse`/`Parse` 的 X 形式输入仍未实现（现有 `il2cpp_guid_parse` 记录为 deviation）；本轮只闭合 ParseExact/TryParseExact。net48 的 `TryParse` 接受 X（实测），是独立缺口，不在本轮 6 条内。
- `Monitor.TryEnter(obj, TimeSpan)` 2 参版（已 resolved）把 ticks 交给 int32 参数会截断 —— 既有实现，未在本轮改动面内（不在 unmapped 列表）。

## 验证

| 项 | 结果 |
|---|---|
| `probe-guidex` difftest | `ok=True`，双 1316B，sha `6a1645698c2c1bb6d146668e528d80108168ac369c8614ea1389d6f13f3b6ea0` |
| `probe-mon111` difftest | `ok=True`，双 715B，sha `3aa032dc94b06d70924e1d475fc632f4190f4537c15f2dbc3df522c7eeef417e` |
| 变异 G1（TryParseExact 失败不清零 out 槽） | RED `firstDiff=1029` |
| 变异 G2（4 参 ctor 长度校验放宽） | RED（越界读崩溃，out=0B err=156B） |
| 变异 M1（IsEntered 忽略 owner 线程） | 初版探针 GREEN（**假测试**）→ 补「另一线程持有时 false」用例后 RED `firstDiff=87` |
| 变异 M2（TryEnter TimeSpan 丢 lockTaken 写） | RED `firstDiff=121` |
| 变异恢复 | 两探针 GREEN、`MUTANT` 全局扫描 0 |
| 回归（guid 7 + thread/monitor 11 用例） | 全 `ok=True` |
| green-gate 两契约 | PASS |
| `publicapi_unmapped_gate` | 224/1747 closed=0 new=0 regressed=0 gained=0，EXIT=0 |
| C0 | g++ guid.cpp / monitor.cpp 各 0 错 0 警；转译器 Debug 0 警 0 错 |

## 教训

1. **「改坏仍绿」又出现（M1）**：IsEntered 的初版探针只测了「自己持有」与「空闲」，没测「他人持有」—— 忽略 owner 线程的实现无法被区分。判据：所有权类 API 的探针必须覆盖「他人持有」这一可区分路径。
2. ** TimeSpan 与 int 同编码 0x11**：映射臂顺序决定正确性，宽臂（`is 0x08 or 0x11`）必须排在窄臂之后。
3. **lambda 捕获的 ref 局部是 FieldAddrExpr**：既有的 `args[srcIdx] is LocAddrExpr` 判定漏掉它，编译期才暴露（build 失败而非 difftest 失败）。
4. **net48 空白语义按格式分叉**：X 形式整串去空白，其余仅边缘 trim —— 必须逐格式实测，不能按「都是 Guid 解析」类推。
5. **TryParseExact 与 TryParse 的失败副作用不同**：前者清零 out 槽，后者 verify-then-mutate。命名相似不代表语义相似。
