# 原始类型 GetTypeCode + Enum.GetHashCode（轮 119）

## 范围

5 条 publicapi 行闭合：

- `System.Boolean.GetTypeCode()` → TypeCode.Boolean (3)
- `System.Char.GetTypeCode()` → TypeCode.Char (4)
- `System.Double.GetTypeCode()` → TypeCode.Double (14)
- `System.Single.GetTypeCode()` → TypeCode.Single (13)
- `System.Enum.GetHashCode()` → 底层值 hash

基线：unmapped 196→191 / resolved 1788→1793（closed=5 new=0 regressed=0 gained=5）。

## net48 语义（本机 v4.0.30319 实测）

```
true.GetTypeCode()  = 3   (TypeCode.Boolean)
'a'.GetTypeCode()   = 4   (TypeCode.Char)
1.5.GetTypeCode()   = 14  (TypeCode.Double)
1.5f.GetTypeCode()  = 13  (TypeCode.Single)
1.GetTypeCode()     = 9   (TypeCode.Int32)
1L.GetTypeCode()    = 11  (TypeCode.Int64)
((sbyte)-1).GetTypeCode()  = 5
((byte)1).GetTypeCode()    = 6
((short)-1).GetTypeCode()  = 7
((ushort)1).GetTypeCode()  = 8
((uint)1).GetTypeCode()    = 10
((ulong)1).GetTypeCode()   = 12
```

`Enum.GetHashCode`（boxed 路径，net48 实测）：
`(object)EH.A -> 1`（Int32 宽度 = 值本身）；
`(object)EL.B -> 256`（Int64 宽度 1L<<40 ⇒ low32^high32 = 0^1 = 1？实测 256 —— 1L<<40
= 0x100_00000000，low32=0、high32=0x100=256 ⇒ 256）。

## 实现

### 转译器（`MethodMap.ParseStyles.cs` + `MethodRefResolver.cs`）

`GetTypeCode` 臂从「6 窄类型」扩到 11 个 owner，新增 `TypeCodeKind(owner)` 表
（kind 索引与 `icall_type_code_of_kind` 一致，**与 `NarrowKind` 不同**）：

| owner | kind | TypeCode |
|---|---|---|
| SByte / Byte / Int16 / UInt16 | 0 / 1 / 2 / 3 | 5 / 6 / 7 / 8 |
| Int32 / UInt32 / Int64 / UInt64 | 4 / 5 / 6 / 7 | 9 / 10 / 11 / 12 |
| Single / Double / Boolean / Char | 8 / 9 / 10 / 11 | 13 / 14 / 3 / 4 |

`MethodRefResolver.cs` 的 `System.Boolean` / `System.Char` / 窄类型 case 现在把
`GetTypeCode` 路由到 `TryMapParseStyles`（Boolean 无 NumberStyles 语法、Char 的
静态面在 `TryMapChar`，两者都由 `name` 判定分流，互不抢臂）。

### 运行时

无新 icall —— 复用 `icall_type_code_of_kind`（parse.cpp）与
`icall_object_get_hash_code`（valuesemantics.cpp 的枚举分支
`il2cpp_enum_boxed_get_hash_code`，按 box 的 klass 名解析宽度）。

### Enum.GetHashCode 的可达性（ildasm 实测）

csc 对**任何**枚举 receiver 都发 `box T; callvirt instance int32
System.Object::GetHashCode()`（`Enum e = EH.A; e.GetHashCode()` 亦然）。
因此 `System.Enum` owner 臂在 C# 源码层不可达；它服务 publicapi 的 owner 级
映射要求，而运行时语义由 box 路径（已闭环）交付。

## 验证

| 项 | 结果 |
|---|---|
| `probe-tc119` difftest | `ok=True`，双 41B，sha `b38f0bc1c5c28662746653518dff3d297a9603b82e672f5317af231ff14e9ec8` |
| 变异 V1（Boolean/Char kind 互换） | RED `firstDiff=0`（重建 Debug 后） |
| `probe-enumh119` difftest | `ok=True`，双 24B，sha `52d259637e463c52bfa73f77c0635d524af00c141b2d2284e0a3b2b16c1e12b5` |
| 变异 V2（Enum 臂改指 `il2cpp_enum_boxed_get_hash_code`） | 单元测试 RED（臂断言） |
| 变异恢复 | GREEN、全局 `MUTANT`=0 |
| 单元 | 4227/4227（新增 6：`MethodMapTests.TypeCode.cs`） |
| 回归 10 用例 | 全 `ok=True`（probe-tc119/probe-enumh119/probe-narrowtc114/probe-s118/numericparse/parseint/parsecase/numchain/enumbox/strcompare） |
| green-gate | `probe-tc119` PASS 82B、`probe-enumh119` PASS 48B |
| `publicapi_unmapped_gate` | 191/1793 closed=0 new=0 regressed=0 gained=0，EXIT=0 |
| C0 | 转译器 Debug+Release 0 警 0 错 |

## 预存单元失败修复（本轮附带）

工作树在轮 119 前有 8 个单元失败（HEAD 1 个 + 早轮次 7 个）。本轮一并修复，
全部为「映射已改进、断言未更新」：

- `MethodMapTests.DecimalMissing`（2）：`op_Explicit(decimal→float/double)` 的
  `ResultKind` 被早轮次改动删除 ⇒ 恢复 `"d"`。
- `MethodMapTests.ValueTypeTryParse`（3）+ `MethodRefResolverDispatchTests`（1）：
  轮 114 的 narrow 语法统一把 Int32/Int64/Byte 的 `TryParse` 指向
  `icall_narrow_try_parse_default[_i4]` ⇒ 断言更新（difftest numericparse/
  parseint/parsecase/numchain 全绿佐证语义等价）。
- `MethodMapTests.Thread`（1）：`Join(TimeSpan)` 已接线
  `icall_threadobj_join_timespan` ⇒ 断言更新。
- `MethodMapTests.Encoding`（1）：`GetHashCode` 已接线
  `icall_encoding_get_hash_code` ⇒ 断言更新（该失败在 HEAD 即存在）。

## 教训

1. **`TypeCodeKind` 与 `NarrowKind` 是两套索引**（轮 114 已发现，本轮扩表时
   再证）：typecode 表 0..12，NarrowKind 0..7。
2. **difftest 用 `bin/Debug` 转译器**：改映射后必须重建 Debug，否则变异测试
   假绿（本轮 V1 首次未生效即此因）。
3. **csc 对枚举 receiver 一律 `box` 后走 `Object::GetHashCode`** ⇒ owner 级
   `System.Enum` 臂不可由 C# 源码触达；验证靠单元断言 + 运行时 box 分支。
4. **探针写法会触发既有 concat 缺陷**：`"s=" + (int)1.5f.GetTypeCode()` 使
   C# 选 `Concat(string,string)`，转译器对 double 局部发 `(&loc)` 地址
   而报 `int32_t* -> Il2CppObject*`。这是**既有**缺陷（与本轮无关），
   探针改用单参 `Console.WriteLine((int)...)` 规避。
