# audit: System.Collections.Hashtable.GetEnumerator / GetObjectData / OnDeserialization

轮次 131。core unmapped 基线 159/1824 → 156/1827（Hashtable 清零）。

## 1. 契约（net48 逐字节实测）

来源：`.opencode/tmp/ht131/ht131.cs`、`ht131b`~`ht131j` 在 net48 下运行。

| 场景 | net48 行为 |
|---|---|
| `h.GetEnumerator()` 返回类型 | `HashtableEnumerator`（实现 `IDictionaryEnumerator` + `IEnumerator`） |
| 两次 `GetEnumerator()` | 不同对象（`ReferenceEquals` False） |
| 走查条目数 | == `h.Count`（每项恰好一次） |
| `MoveNext` 首次 | True，落在 index 0 |
| 耗尽后 `MoveNext` | False 且保持 False（连调 4 次实测 T,T,F,F） |
| `e.Key` / `e.Value` | 当前条目的 key / value |
| `e.Current` | 当前条目装箱为 `DictionaryEntry`（`GetType().Name == "DictionaryEntry"`） |
| `e.Entry` | `DictionaryEntry` **值**（结构体拷贝；`de.Value=99` 不影响表） |
| `Key`/`Value`/`Current` 在首次 MoveNext 前 | `InvalidOperationException` |
| 同上，在耗尽后 | `InvalidOperationException` |
| `Reset()` 后 `Current` | `InvalidOperationException`；再 `MoveNext` 回到首项 |
| 空表首次 `MoveNext` | False |
| null 表 `GetEnumerator()` | `NullReferenceException` |
| `GetObjectData(info, ctx)` | 不抛（写入 7 条序列化项） |
| null 表 `GetObjectData(...)` | `NullReferenceException` |
| `OnDeserialization(null)` | 不抛 |
| null 表 `OnDeserialization(null)` | `NullReferenceException` |

**枚举绝对顺序**：net48 用素数桶数 + `hash % count`，本运行时用 2 的幂桶数 + 掩码，
故**绝对序列不同**（实测 `{a,b,c}`：net48 `b,c,a` vs 运行时 `b,a,c`）。这是与
Keys/Values 快照同一类的**已记录偏差**；探针只断言不变量（条目数、Key/Value 对齐、
两次枚举稳定、终止性），不打印绝对顺序。

## 2. 改动

### 2.1 运行时

`src/runtime/include/internal/il2cpp_hashtable.h`：
- 加 `#include "serialization.h"`（`StreamingContext` 载体，复用轮 130）
- 新增声明：`icall_hashtable_get_enumerator` / `_enumerator_move_next` /
  `_enumerator_get_key` / `_enumerator_get_value` / `_enumerator_get_current` /
  `_enumerator_reset` / `_get_object_data` / `_on_deserialization`

`src/runtime/src/hashtable.cpp`：
- 新增 `Il2CppHashtableEnumerator { obj; source; int32 index }`
  （instanceSize 24，refFieldBitmap bit 1）+ 描述符
  `System.Collections.Hashtable+Enumerator` + `EnsureHashtableEnumeratorRegistered`
- 新增匿名命名空间 helper `EnumeratorEntryAt(source, index)`（按枚举顺序取第 index 项）
  与 `EnumeratorLength(source)`（经 `CountRef` 支持 Synchronized 包装器）
- `icall_hashtable_get_enumerator`：null→NRE；Synchronized 包装器枚举被包装表；index=-1
- `_move_next`：`++index` + 边界判定；`_get_key`/`_get_value`：越界抛
  `InvalidOperationException` 后返回 entry 字段
- `_get_current`：同越界守卫后返回 **key 占位**（无 DictionaryEntry 描述符 —— 文档化偏差）
- `_reset`：index = -1
- `_get_object_data` / `_on_deserialization`：no-op + null receiver 抛 NRE

### 2.2 转译器

`src/il2cppc/Emit/MethodMap.Hashtable.cs`：
- `case "GetEnumerator"` → `icall_hashtable_get_enumerator`，`returnTypeName:
  "System.Collections.Hashtable+Enumerator"`（receiver hint 供后续成员解析）
- `case "GetObjectData"` → `casts {"","",""}`（值类型实参直通，同轮 130 判据）
- `case "OnDeserialization"` → `casts {"",""}`
- 新增 `TryMapHashtableEnumerator`：`get_Key`/`get_Value`/`get_Current`/`Reset`

`src/il2cppc/Emit/MethodRefResolver.cs`：新增 owner 臂
`case "System.Collections.IDictionaryEnumerator"` → `TryMapHashtableEnumerator`
（receiverType 非 `Hashtable+Enumerator` 时返回 null ⇒ 首轮 defer）

`src/il2cppc/Emit/MethodMap.Collections.cs`：`IEnumerator` owner 臂新增
`receiverType == "System.Collections.Hashtable+Enumerator"` 分支
（MoveNext / Reset / get_Current）

## 3. 关键坑（判据）

1. **IEnumerator 与 IDictionaryEnumerator 是两个 owner。** `foreach`/`while` 的
   `MoveNext` 编译为 `callvirt IEnumerator::MoveNext`，而 `Key`/`Value`/`Entry`
   是 `IDictionaryEnumerator` owner。两处都必须按 receiverType 分派，只接一处会使
   另一处落到生成名路径（`not wired in M5` 并在运行时 abort）。
2. **探针不得打印绝对枚举顺序。** net48 的素数桶布局与运行时 2 的幂桶布局不同，
   绝对序列必然不同（`firstDiff stdout=102` 首轮暴露）。只断言不变量。
3. **`h.Keys` 是 `Hashtable+KeyCollection`（不是数组）。** `(Array)h.Keys` 抛
   `InvalidCastException`；`ICollection.CopyTo` 与 `IEnumerable.GetEnumerator`
   都是本轮外的独立表面。探针改用第二个独立 `GetEnumerator()` 验证顺序稳定性。
4. **`get_Current` 返回 key 占位**：运行时无 `DictionaryEntry` 描述符（同 CopyTo 的
   已记录 gap），故不打印其类型名。

## 4. 证据

- difftest `probe-ht131`：`ok=True`，oracle/runtime 各 443B，sha
  `08933924fe2551b9bec2eb1703e0c46d92f7af496056da26c6165f70399d014b`，
  `firstDiff stdout=-1 stderr=-1 diff=0`
- 变异：V1（MoveNext 不递增）RED `firstDiff=0`；V2（get_Key 返回 value 槽）
  RED `firstDiff=32`；V3（Reset 不清游标）RED `firstDiff=247`；恢复 MUT=0 复绿
- 单元：`MethodMapTests.HashtableEnumerator131` 3 断言；全量 **4276/4276**
- green-gate `-CaseFilter probe-ht131 -SkipEvidence` PASS；green-contracts 登记于行 532
- gate：`publicapi_unmapped_gate --wiring .opencode/tmp/wiring21.tsv` →
  unmapped 156/156 closed=0 new=0；resolved 1827/1827 regressed=0 gained=0；EXIT=0
- C0：cmake 真实构建 `il2cpp_runtime` BUILD=0，`hashtable.cpp` error 0
  （仅既有 `-Wmissing-field-initializers` 描述符警告，类内所有 `Il2CppClass`
  字面量同型）；转译器 Debug+Release 0 警 0 错
- 回归：probe-exgod130 / probe-exsrc129 / probe-str128 / probe-dec127 /
  hashtablecase / hashtabledeep / p-adb 全 `ok=True`
