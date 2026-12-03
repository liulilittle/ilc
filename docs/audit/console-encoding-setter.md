# Console OutputEncoding/InputEncoding setter (轮 110)

## 范围

`System.Console` 的 2 条 publicapi 行：`set_OutputEncoding(Encoding)` /
`set_InputEncoding(Encoding)`。

基线：unmapped 232→230（closed=2 new=0）/ resolved 1739→1741（gained=2 regressed=0）。

## net48 语义（本机实测）

| 事实 | 实测值 |
|---|---|
| `OutputEncoding` 默认 | `UTF8Encoding/65001/utf-8` |
| `InputEncoding` 默认 | `DBCSCodePageEncoding/936/gb2312` |
| getter 恒等 | 两次读取 `ReferenceEquals` True（值被缓存） |
| `set` 自身 | 成功，getter 不变 |
| `set Encoding.UTF8` | 成功（out 65001 / in 65001） |
| `set Encoding.ASCII` | 成功，getter 变 `20127/us-ascii` |
| `set Encoding.Unicode` | 成功，getter 变 `1200/utf-16` |
| `set null` | `ArgumentNullException`（out/in 均如此） |
| `set` 后 `GetBytes("中")` | 随设定编码变化 |

## 实现

- `src/runtime/src/console.cpp`：`g_consoleOutputEncoding` / `g_consoleInputEncoding`
  缓存 + 4 个 icall（`icall_console_get/set_output_encoding`、
  `icall_console_get/set_input_encoding`）。getter 首次调用按活动代码页
  （`console_output_code_page` / `console_input_code_page`）构建；setter
  存下参数，null 抛 `ArgumentNullException`。
- `src/runtime/include/internal/il2cpp_console.h`：4 条声明。
- `src/il2cppc/Emit/MethodMap.Console.cs`：`get_OutputEncoding` /
  `get_InputEncoding` 改指新 icall（原先直连 `icall_encoding_get_encoding_cp`
  + 活动代码页字面量，无法被 setter 覆盖）；新增 `set_OutputEncoding` /
  `set_InputEncoding` 两臂。

## 关键设计点

**getter 必须与 setter 共用同一缓存**。原实现把 getter 直接折叠为
「活动代码页 → `icall_encoding_get_encoding_cp`」，setter 无副作用可存，
`set` 之后 getter 会回退到活动代码页 —— 这正是变异 E（`g_consoleOutputEncoding
= nullptr`）一度「改坏仍绿」的原因：探针只设成与默认同页的 UTF8，无法区分
「存下了」与「回退了」。探针改为设 **ASCII**（20127，与默认 65001 不同页）后
变异立即转红。

## 范围限制（文档化，非分歧）

936 页的类型名与 GBK 字节映射未建模：net48 `DBCSCodePageEncoding`、
`GetBytes("中") = D6 D0`；运行时 `System.Text.Encoding`、`81 40`（lead/trail
对）。只有 936 的 page/web-name 面逐字节可比，字节面沿用 `probe-consoleenc`
已钉住的「长度契约」口径。

## 验证

| 项 | 结果 |
|---|---|
| `probe-consoleenc2` difftest | `ok=True`，双 553B，sha `d86f34e46a649929aa38571985620534b7649877aef55910fc6cb0e471c98ce6` |
| 变异 E（setter 丢存储） | 初版探针 GREEN（假测试）→ 探针改用 ASCII 后 RED `firstDiff=357` |
| 变异 F（null 校验移除） | RED `firstDiff=408` |
| 变异恢复 | GREEN，`MUTANT` 全局扫描 0 |
| 回归 11 用例（console 系） | 全 `ok=True` |
| green-gate `probe-consoleenc2` | PASS（1106B） |
| `publicapi_unmapped_gate` | 230/1741 closed=0 new=0 regressed=0 gained=0，EXIT=0 |
| C0 | g++ console.cpp 0 错；转译器 Debug 0 警 0 错 |

## 教训

1. **「改坏仍绿」是探针覆盖不足**：setter 类成员必须用**与默认值不同**的输入
   验证（ASCII vs 默认 UTF8），否则回退路径与正确路径不可区分。
2. **wiring 探测必须重建**：`IcallWiringProbe` 复制 `il2cppc.dll`；转译器改动后
   未重建探测，基线会停在旧值（本轮首次重生报 232/1739 未变，重建后才
   230/1741）。判据：重生基线前先 `dotnet build` 探测工程并核对
  探测内 `il2cppc.dll` 时间戳 ≥ 源构建时间戳。
3. **getter 与 setter 必须共用状态**：把 getter 折叠成无状态表达式会让 setter
   成为空操作。
