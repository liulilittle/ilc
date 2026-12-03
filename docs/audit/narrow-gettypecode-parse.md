# 窄整数 GetTypeCode + Parse(string) (轮 114)

## 范围

13 条 publicapi 行闭合：

- 6 个窄类型（`System.SByte` / `Byte` / `Int16` / `UInt16` / `UInt32` /
  `UInt64`）各自的 `GetTypeCode()` 与 `Parse(string)`
- 附带闭合 `System.Int64` 的 `GetTypeCode()`（与既有 Int64 Parse 同臂顺带）

基线：unmapped 219→206（closed=13 new=0）/ resolved 1765→1778（gained=13）。

## net48 语义（本机 v4.0.30319 实测）

### GetTypeCode

| 类型 | TypeCode | 值 |
|---|---|---|
| SByte | SByte | 5 |
| Byte | Byte | 6 |
| Int16 | Int16 | 7 |
| UInt16 | UInt16 | 8 |
| Int32 | Int32 | 9 |
| UInt32 | UInt32 | 10 |
| Int64 | Int64 | 11 |
| UInt64 | UInt64 | 12 |

`GetTypeCode()` 是各 primitive **自身声明**的 public 实例方法（`typeof(byte)`
的 `GetMethods` 可见），所以 C# 里 `b.GetTypeCode()`（b 为值类型局部）的
MemberRef owner 是**该 primitive**，不是 `IConvertible`。

### Parse(string)

| 调用 | 结果 |
|---|---|
| `byte.Parse("200")` | 200 |
| `sbyte.Parse("-100")` | -100 |
| `short.Parse("-30000")` | -30000 |
| `ushort.Parse("60000")` | 60000 |
| `uint.Parse("4000000000")` | 4000000000 |
| `ulong.Parse("18000000000000000000")` | 18000000000000000000 |

## 关键陷阱：两套 kind 表不一致

`NarrowKind`（MethodMap.ParseStyles.cs）与
`icall_type_code_of_kind`（parse.cpp）的索引**不同**：

| 类型 | NarrowKind | typecode 表 |
|---|---|---|
| SByte | 0 | 0 |
| Byte | 1 | 1 |
| Int16 | 2 | 2 |
| UInt16 | 3 | 3 |
| UInt32 | 4 | **5** |
| UInt64 | 5 | **7** |

直接传 `NarrowKind` 会让 `UInt64.GetTypeCode()` 返回 10（UInt32）而非 12。
本臂显式映射（`tcKind` switch）。

## 实现

- `src/il2cppc/Emit/MethodMap.ParseStyles.cs`：
  - 6 条 `GetTypeCode` 臂 → `icall_type_code_of_kind`（kind 字面量走
    `appendLiterals`；receiver 槽为 `drop`，因 `pc=0` 时 receiver 不发射）。
  - 6 条 `Parse(string)` 臂：
    - UInt64 → `icall_string_parse_uint64_provider`（无符号范围检查）
    - Int64 → `icall_string_parse_int64_provider`
    - 其余 4 个窄类型 → `icall_narrow_parse_styles(text, 7, kind, 0)`；
      单 IL 实参经 `argOrder: {0,0}` 扩展为两槽（第二槽是 `lit:7` 字面量）。

## 验证

| 项 | 结果 |
|---|---|
| `probe-narrowtc114` difftest | `ok=True`，双 93B，sha `dae937f92819c9604d677d2a5d2a17ad35e56730e0284eac3834402d51dad700` |
| 变异 V1（UInt64 tcKind 用 5） | RED `firstDiff=17` |
| 变异 V2（UInt32 deref 改 deref:i） | **假绿** —— 该 cast 是死代码（receiver 不发射） |
| 变异 V3（UInt64 Parse 走窄表） | RED（uint64 溢出抛异常） |
| 变异恢复 | GREEN、`MUTANT` 全局扫描 0 |
| 回归 10 用例（typecheckcase/parseint/parsegroupsep1/int64deep/charconv/uintcase/numchain/convcase/convertcase/p-nb9-float/strcomp2） | 全 `ok=True` |
| green-gate `probe-narrowtc114` | PASS（186B） |
| `publicapi_unmapped_gate` | 206/1778 closed=0 new=0 regressed=0 gained=0，EXIT=0 |
| C0 | 转译器 Debug+Release 0 警 0 错；g++ parse/typecheck 0 错 |

## 教训

1. **两套 kind 表不一致是静默错值的经典来源**：`NarrowKind` 与
   `icall_type_code_of_kind` 索引不同，直接复用会返回错值（UInt64→10）。
   判据：跨表传 kind 必须显式映射，并在探针里覆盖每个 kind。
2. **死代码 cast**：`pc=0` 时 receiver 槽不发射，写 `deref:*` 是死代码；
   变异改它仍绿。应写 `drop` 并在注释里说明（否则下一个人会以为它有用）。
3. **单实参扩展成多实参**靠 `argOrder`：`slotCount` 取 `argOrder.Length`，
   槽值 `-1` 发 nullptr、指向同一 IL 实参（`{0,0}`）则发两遍；
   字面量走 `lit:` 前缀。
4. **`Console.WriteLine(enum)` 走 `il2cpp_enum_to_string`**（既有 gap），
   探针要 `(int)` 强转后再打印，否则测的是另一个坏路径。
5. **字符串拼接 `"lit" + int`** 走 `icall_string_concat_2((&loc), ...)`，
   传 int32_t* 给 Il2CppObject* 形参（既有 cast 缺陷）；探针改用
   `Console.WriteLine(int)` 避开。
