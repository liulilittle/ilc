# audit: System.String.GetEnumerator / System.CharEnumerator

轮次 128。core unmapped 基线 163/1820 → 162/1821。

## 1. 契约（net48 逐字节实测）

来源：`.opencode/tmp/gc126/ce2.cs` / `ce3.cs` / `ce4.cs` 在 net48 下运行。

| 场景 | net48 行为 |
|---|---|
| `s.GetEnumerator()` | 返回 `System.CharEnumerator` |
| `e.Current`（MoveNext 前） | `InvalidOperationException` |
| `e.MoveNext()` 首次 | `true`，`e.Current` = 首字符 |
| `e.MoveNext()` 末尾后 | `false` |
| `e.Current`（耗尽后） | `InvalidOperationException` |
| `e.Reset()` | 重置；随后 `e.Current` 抛 `InvalidOperationException`；再 `MoveNext()` 回首字符 |
| `"".GetEnumerator().MoveNext()` | `false`（空串） |
| `((string)null).GetEnumerator()` | `NullReferenceException` |
| 代理对（`"a\uD83D\uDE00b"`） | 逐 UTF-16 单元枚举（`0061 / D83D / DE00 / 0062`） |

判据：CharEnumerator 是**快照**语义（字符串不可变，快照与活视图等价）；`Current` 在游标越界（`<0` 或 `>=length`）时抛 `InvalidOperationException`。

## 2. 改动

### 2.1 运行时

`src/runtime/include/internal/il2cpp_string_ext.h` 新增 4 个声明：

```cpp
Il2CppObject* icall_string_get_enumerator(Il2CppObject* self);
int32_t il2cpp_char_enumerator_move_next(Il2CppObject* self);
int32_t il2cpp_char_enumerator_get_current(Il2CppObject* self);
void il2cpp_char_enumerator_reset(Il2CppObject* self);
```

`src/runtime/src/stringext.cpp` 新增：

- `struct Il2CppCharEnumerator { Il2CppObject obj; Il2CppArray* array; int32_t index; }`（与
  `Il2CppArrayEnumerator` 同物理布局：header + 数组引用(bit1) + int32 游标）
- `System_CharEnumerator_class` 描述符（`il2cpp_class_register` 懒注册）
- `icall_string_get_enumerator`：null → NRE；快照 char[]；`index = -1`
- `il2cpp_char_enumerator_move_next`：`++index`，返回 `index < length`
- `il2cpp_char_enumerator_get_current`：越界抛 `InvalidOperationException`；否则返回
  `char16_t` 值（int32 载体）
- `il2cpp_char_enumerator_reset`：`index = -1`

**关键修正**：`GetEnumerator` 自建 char[] 快照，不复用 `icall_string_to_char_array`——后者对
`length==0` 无条件取 `elem-0` 地址，会抛 `IndexOutOfRangeException`（空串的 GetEnumerator
合法）。快照构造加 `if (len > 0)` 守卫。

### 2.2 转译器

- `src/il2cppc/Emit/MethodMap.String.cs`：`case "GetEnumerator"` →
  `icall_string_get_enumerator`，`ReturnTypeName: "System.CharEnumerator"`
- `src/il2cppc/Emit/MethodRefResolver.cs`：`BclResolveCore` 加
  `case "System.CharEnumerator"`
- `src/il2cppc/Emit/MethodMap.Collections.cs`：`TryMapCharEnumerator`（MoveNext /
  get_Current（ResultKind "c"）/ Reset），并在 IEnumerator 接口臂加
  `receiverType == "System.CharEnumerator"` 分支

## 3. 关键坑（判据）

1. **`Current` 越界抛 `InvalidOperationException`**：与数组枚举器（越界返回 null）不同，
   CharEnumerator 必须显式抛。首版漏了守卫 → difftest `firstDiff=38`。
2. **空串快照**：`icall_string_to_char_array` 对 `length==0` 抛 `IndexOutOfRange`；
   GetEnumerator 必须自建快照并加 `len > 0` 守卫。
3. **单元 owner 全名**：`Synthesize(ns, type, ...)` 的 `ns` 与 `type` 拼成
   `ns.type`；传 `"System"` + `"String"` 才是 `System.String`（传 `"System.String"` 会
   变成 `System.System.String`，静默走 generated-name 路径）。

## 4. 证据

- difftest `probe-str128`：`ok=True`，oracle/runtime 各 392B，sha
  `ce05965643b22c1ed38079b8ced4cda2a4c5aecad370cb6105b164a65542f367`
- 变异：V1（去掉 Current 越界守卫）RED `firstDiff=38`；V2（去掉 GetEnumerator null 守卫）
  RED `firstDiff=0`；恢复 MUT=0
- 单元：`MethodMapTests.CharEnumerator128` 2 断言；全量 4268/4268
- green-gate `-CaseFilter probe-str128` PASS；green-contracts 登记于行 520
- gate：`publicapi_unmapped_gate --wiring .opencode/tmp/wiring18.tsv
  --baseline scripts/publicapi-unmapped-baseline.txt
  --resolved-baseline scripts/publicapi-resolved-baseline.txt` →
  unmapped 162/162 closed=0 new=0；resolved 1821/1821 regressed=0 gained=0；EXIT=0
- C0：`stringext.cpp` g++ `-std=c++17 -Wall -Wextra` 0 error；转译器 Debug+Release 0 警 0 错
- 回归：p-adb/nullable1/nullable2/tuple1/vtcreate1/probe-vt115/strcomp2/strgen1 全 `ok=True`
