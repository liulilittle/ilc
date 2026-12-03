# audit: System.Convert.ChangeType（4 个重载）

轮次 133。core unmapped 基线 156/1827 → **152/1831**（Convert 清零）。

## 1. 契约（net48 逐字节实测）

来源：`.opencode/tmp/n131/cv2.cs` / `cv3.cs` 在 net48 下运行。

| 场景 | net48 行为 |
|---|---|
| `ChangeType(42, typeof(int))` | `42`（System.Int32） |
| `ChangeType("42", typeof(int))` / `("-7", ...)` | `42` / `-7` |
| `ChangeType(42.9, typeof(int))` | **43**（四舍五入，非截断） |
| `ChangeType(42, typeof(double/long/string/bool/char/ulong/byte/short/uint))` | 42 / 42 / `"42"` / True / `A` / 42 / 42 / 42 / 42 |
| `ChangeType(0/1, typeof(bool))` | False / True |
| `ChangeType(true, typeof(int))` | 1 |
| `ChangeType("1.5", typeof(double))` / `("false", typeof(bool))` | 1.5 / False |
| `ChangeType("abc", typeof(int))` | **FormatException** |
| `ChangeType(null, typeof(int))` | **InvalidCastException** |
| `ChangeType(42, (Type)null)` | **ArgumentNullException** |
| `ChangeType(42, typeof(DateTime))` | **InvalidCastException** |
| `ChangeType(null, typeof(string))` | **null**（非空串） |
| `ChangeType(null, typeof(object))` | null |
| `ChangeType(300, typeof(byte))` / `(-1, typeof(uint))` | **OverflowException** |
| `ChangeType(42, TypeCode.Int32/Double/String/Boolean)` | 42 / 42 / `"42"` / True |
| `ChangeType(42, TypeCode.Empty)` | **InvalidCastException** |
| `ChangeType(42, TypeCode.DateTime)` | **InvalidCastException** |
| `ChangeType(v, TypeCode.Object)` | **恒等**（引用值同引用；`7` 仍是 boxed Int32） |
| 带 `IFormatProvider` 三个重载 | 与不带 provider 的形式结果一致 |

## 2. 改动

### 2.1 运行时

`src/runtime/include/internal/il2cpp_convert.h`：新增
`icall_convert_change_type(Il2CppObject* value, Il2CppObject* typeName)` 与
`icall_convert_change_type_code(Il2CppObject* value, int32_t typeCode)`。

`src/runtime/src/convert.cpp`：
- 新增 `#include "il2cpp_boxing_ext.h"` / `"il2cpp_boxing_ext2.h"` / `"il2cpp_runtime.h"`
- 匿名命名空间：`ChangeTarget` 枚举；`TargetFromTypeCode`（TypeCode→目标，
  Empty(0)/DBNull(2) → None）；`TargetFromTypeName`（full-name 字符串精确匹配
  `System.Object`…`System.String`）；`ThrowChangeTypeInvalidCast`；
  `ChangeTypeCore`（复用既有 `icall_convert_to_<target>_obj` 家族 +
  `icall_box_*`；String 目标 null→nullptr；Object 目标恒等）
- `icall_convert_change_type`：null / 非 String 的 `typeName` → ArgumentNullException("type")；
  null value 仅 String/Object 目标放行，其余 InvalidCastException
- `icall_convert_change_type_code`：同上，目标由枚举值决定

**关键设计**：Type 在运行时是 full-name 字符串（`typeof` 折叠产物），故
`(object, Type)` 重载直接读该字符串。既有的
`icall_convert_to_<target>_obj` 家族已封装 net48 的全部数值规则
（float 源四舍五入、窄化 checked、坏文本 FormatException、不支持源 InvalidCastException），
本轮直接复用而非重写。

### 2.2 转译器

`src/il2cppc/Emit/MethodMap.Convert.cs`：`case "ChangeType"` 四臂，按参数码选入口：
- `(0x1C, 0x12)` → `icall_convert_change_type`，casts `{"",""}`
- `(0x1C, 0x12, 0x12)` → 同入口，casts `{"","","drop"}`（provider 丢弃）
- `(0x1C, 0x11)` → `icall_convert_change_type_code`，casts `{"","i"}`
- `(0x1C, 0x11, 0x12)` → 同入口，casts `{"","i","drop"}`

## 3. 关键坑（判据）

1. **V2 首轮假绿**：把 `TypeCode.Object` 映射改成 `None` 后 difftest 仍 GREEN ——
   探针未覆盖 `TypeCode.Object` 恒等路径。补两条断言（引用恒等 + int 保持 Int32）
   后 V2 变 RED `firstDiff=577`。判据：每个分支至少一条断言。
2. **`Convert.ChangeType(null, typeof(string))` 返回 null（不是空串）**：
   与 `Convert.ToString(null)`（返回 ""）不同。V3 变异（改返回空串）RED 464。
3. **`ChangeType(42.9, typeof(int))` == 43（四舍五入）**：
   既有 `icall_convert_to_int32_obj` 的 double 分支已实现该语义（复用即正确）。
4. **单元合成 PE 的 object 参数需要 `0x1C` 后跟 `0x05`**：
   `0x1C` 是 ELEMENT_TYPE_OBJECT（无附加字节）；若误写 `0x1C 0x1C` 会报
   `signature type handle kind ModuleDefinition not supported in M2`。
   Type 参数写成 `0x12 0x05`（CLASS + TypeRef coded index）。

## 4. 证据

- difftest `probe-conv133`：`ok=True`，oracle/runtime 各 785B，sha
  `7164f384390a11c1285b4e84c878b1c2589284c178b81aeaf98465fccc7ed370`，
  `firstDiff stdout=-1 stderr=-1 diff=0`
- 变异：V1（null value 不抛）RED 313；V2（TypeCode.Object 非恒等）RED 577；
  V3（String 目标 null→空串）RED 464；恢复 MUT=0 复绿（双 sha 与上同）
- 单元：`MethodMapTests.ConvertChangeType133` 4 断言（Theory）；
  全量 **4284/4284**
- green-gate `-CaseFilter probe-conv133 -SkipEvidence` PASS；green-contracts 行 540
- gate：`--wiring .opencode/tmp/wiring25.tsv` → unmapped **152/152** closed=0 new=0；
  resolved **1831/1831** regressed=0 gained=0；EXIT=0
- C0：cmake 真实构建 `il2cpp_runtime` BUILD=0，`convert.cpp` error 0；
  转译器 Debug+Release 0 警 0 错
- 回归：probe-dict132 / probe-ht131 / convcase / conv-obj / conv-arity /
  conv-narrow / convdeep / probe-numparse / probe-convdt / p0conv2 全 `ok=True`

## 5. 已记录偏差

- `IFormatProvider` 被忽略（运行时固定 invariant 数值格式）—— 探针断言
  provider 形式与无 provider 形式结果一致。
- `(object, Type)` 的 Type 只接受 full-name 字符串（运行时的唯一 Type 表示）；
  非字符串 Type 值按 null 处理 → ArgumentNullException。
