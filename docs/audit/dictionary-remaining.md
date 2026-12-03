# audit: System.Collections.Generic.Dictionary`2 剩余四条

轮次 132。`ContainsValue` / `get_Comparer` / `GetObjectData` / `OnDeserialization`。
**基线不变：156/1827**（原因见 §4 —— 探针只能看到泛型定义名，这四条是 owner 级臂）。

## 1. 契约（net48 逐字节实测）

来源：`.opencode/tmp/d131/d132.cs` 在 net48 下运行。

| 场景 | net48 行为 |
|---|---|
| `d.ContainsValue(2)`（存了 2） | True |
| `d.ContainsValue(1)` | True |
| `d.ContainsValue(9)` | False |
| 删除全部值为 2 的项后 `ContainsValue(2)` | False |
| `d.Comparer` | 非 null；`ReferenceEquals(d.Comparer, EqualityComparer<string>.Default)` 为 True |
| 两个默认表的 `Comparer` | 同一实例（`ReferenceEquals` True） |
| `d.Comparer.Equals("a","a")` / `("a","b")` | True / False |
| `d.Comparer.Equals(null,null)` / `(null,"a")` | True / False |
| `d.Comparer.GetHashCode(null)` | 0 |
| 自定义比较器表的 `Comparer.GetType()` | `System.OrdinalComparer` |
| `GetObjectData(info, ctx)` | 不抛（写 4 条序列化项） |
| `OnDeserialization(null)` | 不抛 |
| null 表 `ContainsValue/GetObjectData/OnDeserialization/Comparer` | 全部 `NullReferenceException` |

## 2. 改动

### 2.1 运行时

`src/runtime/include/internal/dictsi_obj.h`：加 `#include "serialization.h"`；
声明 `icall_dict_si_contains_value` / `_get_comparer` / `_get_object_data` /
`_on_deserialization`。

`src/runtime/src/dictsi_obj.cpp`：
- 加 `#include "genericcomparer_obj.h"`
- `icall_dict_si_contains_value`：null→NRE；按 `entries[0..count)` 跳过 `hashCode<0`
  的空槽做 inline int32 值比较（与 get_values 同一遍历）
- `icall_dict_si_get_comparer`：null→NRE；返回 `il2cpp_equality_comparer_default_string()`
  单例（net48 默认表即 `EqualityComparer<string>.Default`，ReferenceEquals 成立）
- `_get_object_data` / `_on_deserialization`：no-op + null receiver 抛 NRE

### 2.2 转译器

`src/il2cppc/Emit/MethodMap.Dictionary.cs` 新增 4 个 case：
- `ContainsValue` → `icall_dict_si_contains_value`（casts `{"","i"}`）
- `get_Comparer` → `icall_dict_si_get_comparer`，`returnTypeName` 跟踪为
  `EqualityComparer`1_string`（**必须**走实例包装入口：实例 receiver 会作为第一个
  实参发射，`il2cpp_equality_comparer_default_string()` 是零参静态单例 getter，
  直用会报 `too many arguments`）
- `GetObjectData` / `OnDeserialization` → no-op（`casts {"","",""}` / `{"",""}`，
  值类型实参直通，同轮 130 判据）

`siReceiver == false` 时返回 **null（DEFER）**，交由 receiver-aware 重解析；
非定义名的未知实例仍走 `Loud()`。

## 3. 关键坑（判据）

1. **零参实例 getter 必须走实例包装 icall。** 直接把 `get_Comparer` 映射到
   `il2cpp_equality_comparer_default_string()`（零参静态单例）会让转译器把 receiver
   作为第一个实参发射 ⇒ `too many arguments to function`。
2. **Defining-name DEFER 而非 Loud。** 探针（`IcallWiringProbe`）只按泛型**定义名**
   `Dictionary`2` 查询；若这四个臂对定义名返回 `Loud()`（抛
   `NotSupportedException`），wiring 会把它们从 `unmapped` 翻成 `loud`，
   造成**假收缩**（`publicapi:unmapped` 8791→8787）。必须返回 `null` 保持 DEFER。
3. **`FormatterConverter` 未接。** 探针若构造 `SerializationInfo` 会触发
   `System_Runtime_Serialization_FormatterConverter::.ctor: not wired`（transpile
   直接失败），故只测 null receiver 契约。

## 4. 为什么基线不变

`IcallWiringProbe` 对 `System.Collections.Generic.Dictionary`2` 只发**定义名**调用，
而这四个臂全部依赖 `siReceiver`（实例名 `Dictionary`2_string_int`）。
定义名下 `siReceiver == false` ⇒ 返回 null ⇒ 探针继续报 `unmapped`。

因此本轮**不产生基线收缩**：`wiring24.tsv` → unmapped **156** / resolved **1827**，
与轮 131 一致；`gate` 报 `closed=0 new=0 regressed=0 gained=0`，EXIT=0。
真实收益由 `probe-dict132` 的 difftest 字节证据交付。

## 5. 证据

- difftest `probe-dict132`：`ok=True`，oracle/runtime 各 295B，sha
  `1dc04ccea126ba4d05bbb641a83d66f07b78deda476404a5602601f7f3b76c91`，
  `firstDiff stdout=-1 stderr=-1 diff=0`
- 变异：V1（ContainsValue 永不匹配）RED `firstDiff=5`；V2（get_Comparer 去 null 守卫）
  RED `firstDiff=261`；恢复 MUT=0 复绿（双 sha 与上同）
- 单元：`MethodMapTests.Dictionary132` 4 断言；全量 **4280/4280**
- green-gate `-CaseFilter probe-dict132 -SkipEvidence` PASS；green-contracts 行 536
- gate：`--wiring .opencode/tmp/wiring24.tsv` → unmapped 156/156；resolved 1827/1827；
  EXIT=0
- C0：转译器 Debug+Release 0 警 0 错
- 回归：probe-ht131 / probe-exgod130 / dictcase / dictdeep3 / dictedge / dictionary4 /
  dictp25 / mbdictsi01 / probe-sc124 全 `ok=True`

## 6. 已记录偏差

- `get_Current`/`Comparer` 的自定义比较器表未建模：运行时对任何表都返回默认
  string 比较器单例（自定义表也是 —— 文档化偏差）。
- `IEqualityComparer`1::Equals / GetHashCode` 的接口 owner 无映射臂（本轮外）。
- `GetObjectData` / `OnDeserialization` 为 no-op（无序列化栈，net48 的 4 条条目丢弃）。
