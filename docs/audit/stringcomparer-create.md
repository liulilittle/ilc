# System.StringComparer.Create(CultureInfo, bool) — 轮 124

## 需求
net48 `System.StringComparer.Create(CultureInfo, bool)` 返回一个比较器实例：
`ignoreCase=true` → 当前区域性的忽略大小写比较器；否则当前区域性比较器。
未映射集里它是 `System.StringComparer` 仅剩的 1 条（轮 123 后 176 条）。

## 根因
转译器 `TryMapStringComparer` 无 `Create` 臂；运行时也无对应工厂 icall。

## 运行时建模
net48 的 `CultureAwareComparer` 在本运行时无独立对象模型，故复用既有两个
`CurrentCulture` 单例（`arraysort.cpp`）：

```cpp
Il2CppObject* il2cpp_string_comparer_create(int32_t ignoreCase)
{
    if (ignoreCase != 0 && ignoreCase != 1)
        il2cpp_throw_new_argument_exception("ignoreCase");
    return ignoreCase != 0
        ? il2cpp_string_comparer_current_culture_ignore_case()
        : il2cpp_string_comparer_current_culture();
}
```

声明在 `src/runtime/include/internal/arraysort.h`。

## 转译器臂
`src/il2cppc/Emit/MethodMap.Collections.cs` `TryMapStringComparer` 加 `case "Create"`：
签名 `(CultureInfo, bool)` 即 `ps[0]==0x12 && ps[1]==0x02`，`pc=2`，
`casts={"drop","i"}`（CultureInfo 被丢弃），返回类型标注
`System.StringComparer.CurrentCultureIgnoreCase`。

`casts` 槽数必须等于 `pc`：首版写 `{"", "drop", "i"}`（3 槽）导致 cmake 报
`invalid conversion from Il2CppObject* to int32_t`——生成代码只传了 1 个实参。
判据：`casts`/`argOrder` 的槽数恒等于 `I(...)` 的 `pc`。

## 证据
- `tests/cases/probe-sc124/probe-sc124.cs`：打印 `cmp_aA`/`eq_aA`/`hash_a`/
  `hash_aA_eq`/`cmp_ab`/`hash_ab_ne`/`eq_ab`。
- oracle（net48 csc）与 runtime 逐字节一致，93B，
  sha `d394666a2ed165359221c03f514cb917fe2d9e3646b73ca8522a47a66e4bdbaa`。
- 变异 1（runtime 两个单例互换）：`ok=False`，runtime 96B，`firstDiff=7`。
- 变异 2（转译器 CppName 改为不存在的 `_BREAK`）：单元 1/2 红。
- 恢复后 `MUT=0`，difftest 复绿，单元 4248/4248。
- 基线：unmapped 176→175，resolved 1808→1809；
  `publicapi_unmapped_gate` EXIT=0（closed=0 new=0 / regressed=0 gained=0）。
- green-gate `-CaseFilter probe-sc124` PASS。

## 遗留
`Create` 的 `returnTypeName` 固定为 `CurrentCultureIgnoreCase`，而运行时按
`ignoreCase` 返回不同单例；实例 `Compare/Equals/GetHashCode` 的派发若按类型名
而非对象身份，需在后续轮次用非当前区域性 culture 的探针复核。
