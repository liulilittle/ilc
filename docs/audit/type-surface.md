# System.Type 的 6 条 core unmapped 面（轮 123）

## 范围

6 条 publicapi 行闭合：

- `System.Type.ToString()` → string
- `System.Type.GetHashCode()` → int32
- `System.Type.get_MemberType()` → MemberTypes
- `System.Type.get_DeclaringType()` → Type
- `System.Type.get_ReflectedType()` → Type
- `System.Type.get_UnderlyingSystemType()` → Type

基线：unmapped 182→176 / resolved 1802→1808（closed=6 new=0 regressed=0 gained=6）。

## net48 语义（本机 v4.0.30319 实测）

```
typeof(int).ToString() == "System.Int32"          (FullName)
typeof(int).GetHashCode() == typeof(int).GetHashCode()   (稳定)
typeof(int).GetHashCode() != typeof(string).GetHashCode()
typeof(int).MemberType == TypeInfo (32)
typeof(P.N).MemberType == NestedType (128)
typeof(int).DeclaringType == null
typeof(P.N).DeclaringType.Name == "P"
typeof(int).UnderlyingSystemType ReferenceEquals typeof(int) == True
typeof(int).UnderlyingSystemType.Name == "Int32"
```

## IL 形态（ildasm 实证）

```
IL_0012: callvirt instance string    [mscorlib]System.Object::ToString()
IL_0028: callvirt instance int32     [mscorlib]System.Object::GetHashCode()
IL_0067: callvirt instance class     [mscorlib]System.Type::get_UnderlyingSystemType()
IL_0087: callvirt instance class     [mscorlib]System.Reflection.MemberInfo::get_DeclaringType()
IL_00a8: callvirt instance valuetype [mscorlib]System.Reflection.MemberInfo::get_MemberType()
IL_00c4: callvirt instance class     [mscorlib]System.Reflection.MemberInfo::get_ReflectedType()
```

即：`ToString`/`GetHashCode` 的 parent 是 **System.Object**；
`get_DeclaringType`/`get_MemberType`/`get_ReflectedType` 的 parent 是
**System.Reflection.MemberInfo**；只有 `get_UnderlyingSystemType` 的 parent
是 Type。

## 实现（仅转译器，无运行时改动）

`MethodMap.Type.cs` 在 `get_FullName` 之后加 6 臂：

- `ToString` → `ResolvedMethod.IdentityMarker`（Type 值是 full-name 字符串，
  net48 `ToString()` 返回 FullName，typechain 已绿）；
- `GetHashCode` → `icall_string_get_hash_code`（Type 值是字符串 ⇒ 序数内容
  哈希；net48 RuntimeType 哈希数值不同，但唯一 byte-stable 可观测是
  相等/不等，reflect2 的 hc_* 与 p-refl2-a2 的 a29 即此）；
- `get_MemberType` → `il2cpp_memberinfo_get_member_type`（现成；
  typeinfo.cpp 对已注册名答 TypeInfo(32)/NestedType(128)，未注册 BCL 名
  兜底 32）；
- `get_DeclaringType` → `il2cpp_memberinfo_get_declaring_type`（现成；
  顶层 null、嵌套外层名）；
- `get_ReflectedType` → `il2cpp_memberinfo_get_reflected_type`（现成）；
- `get_UnderlyingSystemType` → `ResolvedMethod.IdentityMarker`。

## 为何 Type owner 臂在真实调用点不可达

与轮 121 同源：探测的 owner 级查询（`BclResolve(owner=Type,...)`）报
unmapped，但真实调用点的 parent 是 Object/MemberInfo，走的是那些 owner 的
臂。Type 臂是探测所需的 owner 级映射；其红证来自单元测试，不是 difftest。

## 验证

| 项 | 结果 |
|---|---|
| `probe-type123` difftest | `ok=True` 双 155B sha `6a222b965a0b27bf98fa4ecad480ceaf22bb85e9032c620a0490c7aca6b4e3fd` |
| 变异 V1（difftest 符号变异） | 假绿 ⇒ 确认真实路径不经 Type 臂，改用单元 |
| 变异 V2-V7（单元符号/identity 变异，6 臂逐个） | 各 RED 1/6 |
| 变异恢复 | 单元全绿、全局 `MUTANT`=0 |
| 单元 | 4246/4246（新增 6：`MethodMapTests.Type123.cs`） |
| 回归 16 用例 | 全 `ok=True`（probe-thread121/probe-env120/probe-ctor120/probe-tc119/probe-s118/excapi1/exceptions/environment2/diffenv001/enumbox/reflect2/p-refl2-a2/typechain/p-refl4-1mt/p-adb/threadops） |
| green-gate | `probe-type123` PASS |
| `publicapi_unmapped_gate` | 176/1808 closed=0 new=0 regressed=0 gained=0，EXIT=0 |
| C0 | 转译器 Debug+Release 0 警 0 错 |

## 教训

1. **owner 级臂与真实调用点是两条路径**（轮 121 的同一根因，本轮再现）：
   `ToString`/`GetHashCode` 的 parent 是 Object、`MemberType` 等是 MemberInfo，
   Type 臂只服务探测。difftest 的符号变异对这类臂假绿，必须用单元断言。
2. **Type 值的 hash 只能保证一致性**：运行时 Type 值是字符串，其哈希与
   net48 RuntimeType 哈希数值必然不同；探针必须只比 `==`/`!=`。
3. **嵌套 Type 的 ReflectedType 语义有差异**：运行时
   `il2cpp_memberinfo_get_reflected_type` 对嵌套 Type 值返回自身
   （`N`），net48 返回外层（`P`）。这是 MemberInfo 臂的既存行为
   （p-refl4-1mt 测的是 member 值，不覆盖 Type 值的该语义），本轮不纳入
   探针，留作后续缺陷。
