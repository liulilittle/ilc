# audit: System.Exception 的 Source / HelpLink 属性

轮次 129。core unmapped 基线 162/1821 → 160/1823。

## 1. 契约（net48 逐字节实测）

来源：`.opencode/tmp/gc126/exsrc2.cs` / `exsrc3.cs` / `exnull.cs` 在 net48 下运行。

| 场景 | net48 行为 |
|---|---|
| `new Exception("boom").Source` | **null**（打印 `[]`，`Source == null` 为 true） |
| `new Exception("boom").HelpLink` | **null** |
| `new ArgumentException("bad","p").Source` / `.HelpLink` | null |
| `new InvalidOperationException("x").Source` | null |
| `e.Source = "mysrc"` 后 `e.Source` | `"mysrc"` |
| `e.HelpLink = "http://x"` 后 `e.HelpLink` | `"http://x"` |
| `e.Source = null` 后 `e.Source` | null |
| `((Exception)null).Source = "z"` | `NullReferenceException` |
| `((Exception)null).HelpLink = "z"` | `NullReferenceException` |

判据：**构造后默认 null**（不是 String.Empty——首轮误判，被 difftest `firstDiff=13`
纠正）；setter 存实例值，null receiver 抛 NRE。

## 2. 改动

### 2.1 运行时

`src/runtime/include/internal/stubs.h` 新增 4 个声明（`get_source` / `get_help_link` /
`set_source` / `set_help_link`），并把 `get_Source`/`get_HelpLink` 从
`icall_exception_get_null_ref` 的注释里移出。

`src/runtime/src/stubs.cpp`：

- `ExceptionMessageEntry` 加两个字段 `Il2CppString* source; Il2CppString* helpLink;`
  并在 `NewExceptionEntry` 里补两条 `il2cpp_gc_add_static_root`
- `icall_exception_get_source` / `icall_exception_get_help_link`：有 entry 且字段非空
  返回该字符串，否则返回 nullptr（构造后默认 null）
- `icall_exception_set_source` / `icall_exception_set_help_link`：null receiver 抛
  `il2cpp_throw_null_reference_exception`；entry 不存在则创建；存值

### 2.2 转译器

`src/il2cppc/Emit/MethodMap.Exception.cs`：

- `get_Source` → `icall_exception_get_source`（ReturnTypeName System.String）
- `get_HelpLink` → `icall_exception_get_help_link`
- `get_StackTrace` / `get_TargetSite` 保持 `icall_exception_get_null_ref`
- 新增 `set_Source` / `set_HelpLink` → 对应 setter icall（`(self, "s")`）

## 3. 关键坑（判据）

1. **构造后默认 null，不是 String.Empty**：首轮按「打印 `[]`」误判为空串，被 difftest
   `firstDiff=13`（`null=False` vs oracle `null=True`）纠正。判据：判空必须用
   `== null` 显式断言，不能靠打印文本推断。
2. **setter 的 entry 创建**：经 ctor no-op 构造的实例可能无 side-table entry，setter
   必须能创建；`e->obj = obj` 由 `NewExceptionEntry` 已注册的根覆盖（勿重复注册）。
3. **字段必须补 GC 根**：`source`/`helpLink` 是托管字符串引用，加入
   `NewExceptionEntry` 的 `il2cpp_gc_add_static_root` 列表。

## 4. 证据

- difftest `probe-exsrc129`：`ok=True`，oracle/runtime 各 235B，sha
  `396be079341339b5736f4f9e7c27ddf93efb7d9194b222dc811469c1af062f86`
- 变异：V1（setter 丢弃存储）RED `firstDiff=42`；V2（setter 去 null 守卫）RED 207；
  恢复 MUT=0
- 单元：`MethodMapTests.ExceptionSource129` 4 断言；全量 4272/4272
- green-gate `-CaseFilter probe-exsrc129` PASS；green-contracts 登记于行 524
- gate：`publicapi_unmapped_gate --wiring .opencode/tmp/wiring19.tsv
  --baseline scripts/publicapi-unmapped-baseline.txt
  --resolved-baseline scripts/publicapi-resolved-baseline.txt` →
  unmapped 160/160 closed=0 new=0；resolved 1823/1823 regressed=0 gained=0；EXIT=0
- C0：`stubs.cpp` g++ `-std=c++17 -Wall -Wextra` 0 error；转译器 Debug+Release 0 警 0 错
- 回归：exdeep/excapi1/nullable1/nullable2/p-adb/probe-str128/probe-dec127/decimalcase
  全 `ok=True`
