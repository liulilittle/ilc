# System.Collections.Generic.List`1 — TrimExcess / AsReadOnly / ConvertAll（轮 125）

## 需求
net48 `List<T>` 的三个成员在本轮前无映射臂：
- `void TrimExcess()`：`count < capacity * 0.9` 时把容量缩到 `count`。
- `ReadOnlyCollection<T> AsReadOnly()`：返回包装**原 List** 的活视图。
- `List<TOutput> ConvertAll<TOutput>(Converter<T,TOutput>)`：返回新 List。

## 第一性原理推导
- TrimExcess 的阈值只能由 oracle 定：整数形式 `count * 10 < capacity * 9`
  （实测 cap=10 n=8/9、cap=1000 n=899/900、cap=100 n=89/90 全部吻合）。
- AsReadOnly 必须包装 **List 对象**：实测 `src.Add(4)` 后 `ro.Count` 变 4，
  包装数组快照会给出 3。故 `readonlycollection` 的载体从「数组」推广为
  「数组或 List 对象」，成员按载体类型分派。
- ConvertAll 的结果族由 `TOutput` 决定：int32 走 listi4 域，引用走 listobj 域。

## 运行时改动
- `listi4.h/.cpp`：`il2cpp_list_i4_trim_excess`、`il2cpp_list_i4_as_readonly`、
  `il2cpp_list_i4_convert_all(self, converter, outKind)`（outKind 0=int32 结果，
  1=引用结果；converter ABI `InvokeConvI4I4` / `InvokeConvI4Ref`）。
- `listobj.h/.cpp`：`il2cpp_list_obj_trim_excess`、`il2cpp_list_obj_as_readonly`、
  `il2cpp_list_obj_convert_all(self, converter, kind)`（仅 kind=1 引用族接线；
  其余族显式 NotSupportedException，不静默误存）。
- `readonlycollection.h/.cpp`：载体 `Il2CppArray* list` → `Il2CppObject* list`，
  新增 `il2cpp_readonlycollection_create_list`；`AsWrappedList` 按 klass 判定，
  各成员路由到 List 域（get_Count/get_Item/Contains/IndexOf/CopyTo/GetEnumerator）。

## 转译器改动
- `MethodMap.List.cs` 三臂：`TrimExcess`（count==0）、`AsReadOnly`（count==0）、
  `ConvertAll`（`ps[0] ∈ {0x13,0x15}` 且 `genArgs[0]` 决定返回域）。
- `MethodRefResolver.cs`：MethodSpec 路径的 `BclResolve` 补 `instName`
  （`GenericInstantiationName(mr.Parent)`）。此前 `List<T>.ConvertAll<TOut>` 走
  MethodSpec 路径无 instName，`TryMapList` 因 `instTag == null` 延迟后落到
  「no BCL mapping」异常——这是本轮关键修正，非本特性专属。

## 证据
- `probe-list125` 与 net48 oracle 逐字节一致，392B，
  sha `2db7abfb988b14995e35e4ec4ffc93d714fe09f43c615deead9683ea1c18618d`。
- 变异 V1（`AllocItems(count)` → `AllocItems(capacity)`）：`ok=False`，
  runtime 394B，`firstDiff=122`。
- 变异 V2（`il2cpp_list_obj_convert_all` → `_BREAK`）：cmake 链接失败。
- 变异 V3（`il2cpp_list_obj_as_readonly` → `_BREAK`）：cmake 链接失败。
- 恢复后 `MUT=0`，difftest 复绿；单元 4254/4254（新增 6）；回归 25 用例全绿；
  `publicapi_unmapped_gate` 172/1811 closed=0 new=0 regressed=0，EXIT=0；
  green-gate `-CaseFilter probe-list125` PASS。

## 遗留
- `ConvertAll` 的 boxed-value 结果族（int64/double/decimal/...）未接线，
  转译器对 `genArgs[0]` 非 int32/引用时返回 Loud。
- `readonlycollection` 的 List 载体路径只覆盖 int32 与 listobj 两域；
  其他 List 实例化会落入数组路径并抛 InvalidOperationException。
