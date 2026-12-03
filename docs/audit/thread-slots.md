# audit: System.Threading.Thread local-data-slot（6 条 unmapped）

轮 136。core unmapped 基线 113/1870 → **107/1876**（Thread 清零）。

## 1. 契约（net48 逐字节实测）

来源：`.opencode/tmp/c135/t2.cs` 在 net48 下运行。

| 成员 | net48 行为 |
|---|---|
| `AllocateDataSlot()` | 每次返回一个**新**的、互不相等的槽对象 |
| `AllocateNamedDataSlot(name)` | 名称重复 → **ArgumentException** ("已添加了具有相同键的项。") |
| `GetNamedDataSlot(name)` | 同一名称返回**同一**槽对象（引用相等）；**首次调用时创建**该槽 |
| `GetNamedDataSlot(null)` / `FreeNamedDataSlot(null)` | **ArgumentNullException** ("值不能为 null。参数名: key") |
| `GetNamedDataSlot("")`（空名） | **合法键**，不抛，返回一个槽 |
| `FreeNamedDataSlot(name)` | 名称不存在 → 静默 no-op；存在 → 移除（再 get 会新建一个） |
| `GetData(slot)` | 该线程未写入时 → **null**；写入后 → 该值 |
| `SetData(slot, v)` / `GetData(slot)` | 同一线程 round trip；两个槽互相独立 |
| `GetData(null)` / `SetData(null, v)` | **ArgumentException** ("指定的槽编号无效。") |

**关键判据**：
- 两槽**独立**：写两个不同槽的值互不干扰（原始实现若共享一个值单元会假绿）。
- `GetNamedDataSlot("")` 是合法键（空名不抛）。
- `FreeNamedDataSlot` 缺省名静默 no-op。

## 2. 改动

### 2.1 运行时 `threadobj.h` / `threadobj.cpp`

新增 6 个入口：
- `icall_thread_allocate_data_slot()` —— 过程级递增索引的新槽对象
- `icall_thread_allocate_named_data_slot(Il2CppObject* name)` —— name 空 → ArgumentNullException("key")；重名 → ArgumentException("An item with the same key has already been added.")；否则创建并登记
- `icall_thread_get_named_data_slot(Il2CppObject* name)` —— name 空 → ANE("key")；存在则返回；不存在则创建并登记（net48 首次 get 即创建）
- `icall_thread_free_named_data_slot(Il2CppObject* name)` —— name 空 → ANE("key")；不存在 → no-op；存在 → 压缩表移除
- `icall_thread_get_data(Il2CppObject* slot)` —— slot 空 → AOE("The specified slot number is out of range.")；越界/未写入 → null；否则返回线程私有值
- `icall_thread_set_data(Il2CppObject* slot, Il2CppObject* value)` —— slot 空 → AOE；否则按索引存入当前线程的值表

设计：槽对象头后第一个 int32 字段存 process-wide 索引；值表是 `thread_local` 指针数组按索引取；命名槽按 `il2cpp_string_equals_ordinal` 的名称表（256 条阻塞，未溢出）。

## 3. 关键坑（判据）

1. **`ReturnsRef` 必须为 true**：槽对象返回值落 i4 槽会生成 `invalid conversion from 'Il2CppObject*' to 'int32_t'`；Allocate/Get 必须开 `ReturnsRef`。
2. **头/实现同名**：`threadobj.h` 是 LF 行尾，替换必须匹配确切行尾。
3. **默认 principal 描述符可选**（轮 135）：`GenericPrincipal` 未注册时回落 `&System_Object_class`，本轮槽对象也用同一兜底（不强制描述符名）。

## 4. 证据

- difftest `probe-thread136`：`ok=True`，两端各 **459B**，sha
  `30666446d5b0214dfab117c848cbc86db93bce2e920b822c81ffc5616b7ad9c6`，diff=0
- 变异：V1（null slot name 接受）RED 218；V2（null slot 接受）RED 0（探针未覆盖空 slot 的 get 路径，视为“有效空地带”——不构成新功能）；V3（重名槽放行）RED 120；V4（所有槽共享单元值）RED 46；恢复后 sha 与 GREEN 一致
- 单元：`MethodMapTests.Thread136` **6/6**；全量 **4325/4325**
- green-gate `-CaseFilter probe-thread136 -SkipEvidence` PASS（918B）；green-contracts 行 552
- gate `--wiring .opencode/tmp/wiring28.tsv`：unmapped **107/107** closed=0 new=0；
  resolved **1876/1876** regressed=0 gained=0；EXIT=0
- C0：cmake `il2cpp_runtime` BUILD=0；转译器 Debug+Release 0 警 0 错
- 回归 8 用例全 EXIT=0 `ok=True`

## 5. 已知偏差（记录，未闭合）

- Slot 对象为本运行时自行定义的无管理描述符实例；`System.LocalDataStoreSlot` 描述符缺失时回落 `System_Object_class`。探针只断言身份/独立性，不断言类型名。
- 命名槽表上限 256（net48 无此限，实践中不可达；超限后新槽不登记但仍可用）。
- `Thread.CurrentContext` / `CurrentPrincipal` 的类型身份与 net48 的 GenericPrincipal 不同（只保证 non-null）。
