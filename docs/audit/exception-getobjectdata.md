# audit: System.Exception.GetObjectData(SerializationInfo, StreamingContext)

轮次 130。core unmapped 基线 160/1823 → 159/1824。

## 1. 契约（net48 逐字节实测）

来源：`.opencode/tmp/gc126/god.cs` / `god2.cs` 在 net48 下运行。

| 场景 | net48 行为 |
|---|---|
| 合法 `e.GetObjectData(info, ctx)` | **不抛**；向 `info` 写入 12 条序列化项 |
| `((Exception)null).GetObjectData(...)` | **NullReferenceException** |

本运行时无序列化栈（无 `SerializationInfo` 条目模型、无 `StreamingContext` 语义），
故合法路径按 **no-op** 处理 —— 这是**文档化偏差**：net48 写入的 12 条序列化项被丢弃。
探针只断言对「无法构造 `SerializationInfo`」的运行时唯一可观测的 null receiver 契约。

## 2. 改动

### 2.1 运行时

`src/runtime/include/internal/serialization.h`（新建，最小载体）：
`System_Runtime_Serialization_StreamingContext { int32_t m_state; Il2CppObject* m_additionalContext; }`
与 `System_Runtime_Serialization_SerializationInfo { Il2CppObject obj; }`。

`src/runtime/include/internal/stubs.h`：`#include <cstdint>` 之后加 `#include "serialization.h"`；
声明 `icall_exception_get_object_data(Il2CppObject*, Il2CppObject*, System_Runtime_Serialization_StreamingContext)`。

`src/runtime/src/stubs.cpp`：加同一 include 与实现 —— `(void)info; (void)context;`
后仅保留 null receiver 抛 `il2cpp_throw_null_reference_exception`。

### 2.2 转译器

`src/il2cppc/Emit/MethodMap.Exception.cs`：新增 `case "GetObjectData"` →
`I("il2cpp::runtime::icall_exception_get_object_data", 2, false, false, true, {"","",""})`。

## 3. 关键坑（判据）

**值类型实参不能靠 cast 码修正。** 首轮把运行时第三形参写成 `Il2CppObject*` 并加
`"deref:r"`，cmake 报 `invalid cast from type 'il2cpp::System_Runtime_Serialization_StreamingContext'
to type 'il2cpp::Il2CppObject**'`（`CodeGenerator.cs:13717` 的 `deref:r` 固定生成
`*reinterpret_cast<Il2CppObject**>(code)`）。改回运行时形参为值类型 + casts 全空后通过。

判据：值类型实参在 `EmitIcallCallArgs` 中按**声明类型**传给 icall（casts `""` 直通），
**禁止**用 `deref:*` 系列去修正值类型实参的传递 —— 那会强行 reinterpret_cast 成指针。

## 4. 证据

- difftest `probe-exgod130`：`ok=True`，oracle/runtime 各 33B，sha
  `d20c18a95ee8b1b3488af3284123b953b0a54f487c969ca2aa5a5c84d3af2ca4`，
  `firstDiff stdout=-1 stderr=-1 diff=0`
- 变异 V1（去掉 null receiver 守卫）RED `firstDiff stdout=5`；恢复 MUT=0 复绿
  （双 sha 与上同）
- 单元：`MethodMapTests.ExceptionGetObjectData130` 1 断言；全量 **4273/4273**
- green-gate `-CaseFilter probe-exgod130 -SkipEvidence` PASS；green-contracts 登记于行 528
- gate：`publicapi_unmapped_gate --wiring .opencode/tmp/wiring20.tsv
  --baseline scripts/publicapi-unmapped-baseline.txt
  --resolved-baseline scripts/publicapi-resolved-baseline.txt` →
  unmapped 159/159 closed=0 new=0；resolved 1824/1824 regressed=0 gained=0；EXIT=0
- C0：转译器 Debug+Release 0 警 0 错；`stubs.cpp` g++ `-Wall -Wextra` 0 error
- 回归：exdeep/excapi1/probe-exsrc129/probe-str128/probe-dec127/nullable1/p-adb
  全 `ok=True`
