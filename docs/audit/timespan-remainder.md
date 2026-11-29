# TimeSpan remainder surface（轮 98/99）

对齐口径：net48 oracle 逐字节。输入 `mscorlib.dll` =
`C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\mscorlib.dll`。

## 闭合范围

基线 `publicapi-unmapped-baseline.txt` 352 → 341，
`publicapi-resolved-baseline.txt` 1619 → 1630（gate `closed=11 new=0`、
`regressed=0 gained=11`，EXIT=0）。

闭合的 11 条：

| 成员 | 签名 |
|---|---|
| `System.TimeSpan::Parse` | `TimeSpan (string, IFormatProvider)` |
| `System.TimeSpan::TryParse` | `bool (string, IFormatProvider, TimeSpan&)` |
| `System.TimeSpan::ParseExact` | `TimeSpan (string, string, IFormatProvider)` |
| `System.TimeSpan::ParseExact` | `TimeSpan (string, string[], IFormatProvider)` |
| `System.TimeSpan::ParseExact` | `TimeSpan (string, string, IFormatProvider, TimeSpanStyles)` |
| `System.TimeSpan::ParseExact` | `TimeSpan (string, string[], IFormatProvider, TimeSpanStyles)` |
| `System.TimeSpan::TryParseExact` | `bool (string, string, IFormatProvider, TimeSpan&)` |
| `System.TimeSpan::TryParseExact` | `bool (string, string[], IFormatProvider, TimeSpan&)` |
| `System.TimeSpan::TryParseExact` | `bool (string, string, IFormatProvider, TimeSpanStyles, TimeSpan&)` |
| `System.TimeSpan::TryParseExact` | `bool (string, string[], IFormatProvider, TimeSpanStyles, TimeSpan&)` |
| `System.TimeSpan::op_UnaryPlus` | `TimeSpan (TimeSpan)` |

## 实现

### 运行时（`src/runtime/src/timeext2.cpp` / `internal/timeext2.h`）

- `il2cpp_timespan_parse_exact` / `_parse_exact_multi` / `_try_parse_exact` /
  `_try_parse_exact_multi`，均 2/3 槽（`styles` 省略）。
- `icall_timespan_unary_plus`（恒等）。
- 内部分发：`TryParseTimespanGCore`（`g` 文法）与
  `TryParseTimespanExactCore`（`c`/`g` 分派）。

### 映射（`src/il2cppc/Emit/MethodMap.TimeSpan.cs`）

8 个臂（Parse/TryParse 各 1，ParseExact/TryParseExact 各 2，加 `op_UnaryPlus`）。

## net48 实测契约（oracle 来源，非推断）

用 net48 程序直接探测 `TimeSpan.ParseExact` 的接受面：

| 输入 | net48 结果 |
|---|---|
| `"1.02:03:04"` , `"g"` | FormatException |
| `"02:03"` , `"g"` | 02:03:00 |
| `"3"` , `"g"` | **3.00:00:00（单数字 = 天）** |
| `"3"` , `"c"` | 3.00:00:00 |
| `"F"` / `"G"` / `"d"` / `"h"` / `"hh\:mm"` / `"d\.hh\:mm\:ss"` | 全部 FormatException |

即 net48 只接受格式 `"c"` 与 `"g"`；`g` 不接受 days 前缀，
**单数字按天解释**。`TimeSpanStyles` 只有 `None=0` / `AssumeNegative=1`，
对本不变子集是 no-op（未实现其语义差异，用例不覆盖负号前缀风格）。

## 关键缺陷与修复（本轮）

**`TryParseTimespanGCore` 的单数字分支是死代码**：

```cpp
switch (gn)
{
    case 1: hours = groups[0]; break;   // ← break 使下面的 days 块不可达
        hours = 0;
        { ... days ... return 1; }
```

`break` 后的 days 计算块永不执行 ⇒ `"3"` 被当 3 小时，oracle 是 3 天。
`probe-tsrem` 第 17 行 `pe_g_days` 暴露：oracle `3.00:00:00` vs runtime `03:00:00`。

修复：删除 `hours = groups[0]; break;`，让 `case 1` 走 days 分支。

## 验证

- [BASH] `scripts/difftest.ps1 -Case probe-tsrem` → `ok=True`，
  双 1110B，sha `e95104060867d031822c07031c76cc673b1cc1183045ea6feb272a6b6fe60fa5`，
  `firstDiff=-1`，`diff=0`。
- [BASH] 变异 1：`case 1` days 系数 `864000000000LL` → `36000000000LL`（hours）
  ⇒ `ok=False`、oracle 1110B / runtime 1108B、`firstDiff=371`（RED）。
- [BASH] 变异 2：`TryParseTimespanExactCore` 的 `g` 分支改调 `c` 文法
  ⇒ `ok=False`、oracle 1110B / runtime 1105B、`firstDiff=447`（RED）。
- [BASH] 恢复（`Copy-Item` + 刷新 mtime）⇒ `ok=True`，MUT 计数 0（GREEN）。
- [BASH] 回归 `timeext` / `probe-decnarrow` / `probe-decrem` / `decimalcase` 全 `ok=True`。
- [BASH] `scripts/green-gate.ps1 -CaseFilter probe-tsrem` → `PASS`，
  ABI `checked=5819 match=5819 mismatch=0`，REAL GAP none。
- [BASH] C0：`g++ -std=c++17 -Wall -Wextra -c timeext2.cpp` → 0 错 0 警；
  `dotnet build src/il2cppc -c Debug --no-incremental` → 0 警 0 错。

## 未验证 / 范围外

- `TimeSpanStyles.AssumeNegative` 的实际语义差异未实现（用例不覆盖）。
- 非 `c`/`g` 的 `IFormatProvider` 自定义格式不提供（net48 本身也只接受 `c`/`g`）。
- `TimeSpan.Parse` 的 `IFormatProvider` 实参被运行时忽略（与 net48 一致：net48 不因 provider 改变格式）。

## 判据沉淀

- **`I()` 的 `pc` 必须等于 IL 实参个数（IL arity），不是运行时槽数**。
  `StackFold.cs:4088` 用 `resolved?.ParamCount` 决定 pop 数量，
  `CodeGenerator.cs:13234` 的 `slotCount = argOrder?.Length ?? args.Count`。
  本轮 8 个臂的 `pc` 全部按 IL arity 对齐后才通过。
- 单数字语义必须实测：`g` 与 `c` 的单数字都是天，而 `hh:mm` 的文法里
  单数字是小时 —— 同一字符串在不同文法下含义不同，不能跨文法类推。
