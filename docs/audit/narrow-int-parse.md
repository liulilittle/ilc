# 窄整数 Parse/TryParse + 浮点比较符 + GetTypeCode（轮 100）

对齐口径：net48 oracle 逐字节。输入 `mscorlib.dll` =
`C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\mscorlib.dll`。

## 闭合范围

基线 `publicapi-unmapped-baseline.txt` 341 → 288，
`publicapi-resolved-baseline.txt` 1630 → 1683（gate `closed=53 new=0`、
`regressed=0 gained=53`，EXIT=0）。

53 条的**逐类分解**（`git show HEAD:<baseline>` 减去当前基线，按 owner×name 统计）：

| 类 | 条数 |
|---|---|
| `Parse` | 24 |
| `TryParse` | 13 |
| `op_Equality`/`op_Inequality`/`op_LessThan`/`op_GreaterThan`/`op_LessThanOrEqual`/`op_GreaterThanOrEqual`（Double + Single） | 12 |
| `GetTypeCode`（Convert(object) / Enum() / String() / Int32()） | 4 |
| 合计 | 53 |

| owner | 条数 |
|---|---|
| System.Double / System.Single | 6 / 6 |
| System.Int16 / System.Int32 / System.SByte / System.UInt16 / System.UInt32 / System.UInt64 | 5 each |
| System.Byte / System.Int64 | 4 each |
| System.Convert / System.Enum / System.String | 1 each |

`Parse`/`TryParse` 的 24+13=37 条覆盖 8 个整数 owner（含 Int32/Int64 的
styles/provider 变体）；`GetTypeCode` 4 条中 3 条（Enum/String/Int32）来自
本轮 `icall_type_code_of_kind` 与 `MethodMap.ValueType.cs`/`Enum.cs`/`String.cs`
的 0 参臂，`Convert.GetTypeCode(object)` 1 条来自 `MethodMap.Convert.cs`。

## 实现

### 运行时（`src/runtime/src/parse.cpp` / `internal/il2cpp_parse.h`）

- `ParseStyledInteger`：单一解析核心。语法（前导/尾随空白、符号、`0x` 前缀、
  数字位、尾随空白校验）与范围检查（`minVal`/`maxVal`）分离；
  `ParseStatus` 三态 `Ok`/`Format`/`Overflow`。
- `ParseStyledU64`：无符号 64 位同文法，范围 `[0, UINT64_MAX]`；
  负号 → `Overflow`（net48 `ulong.Parse("-1")` 抛 OverflowException）。
- 8 个 owner 的入口：`icall_string_parse_int32_styles` / `_int64_styles` /
  `_uint64_styles` / `_provider` 与窄族 `icall_narrow_parse_styles`、
  `icall_narrow_try_parse_default(_i4)` / `_styles(_i4)`。
  `kind` 表把 owner 映射到窄宽（`SByte`=1 … `UInt64`=5）；
  `UInt64` 在 TryParse 侧走独立快路径（否则 `int64_t` 载体会把 2^64-1 判溢出）。
- 12 个 `il2cpp_{double,single}_op_*` 比较 icall（含 NaN 语义：
  `NaN == NaN` 为 false、`NaN < x` 为 false）。
- `icall_type_code_of_kind`：按运行时 kind 返回 `TypeCode` 数值
  （`Boolean=3` … `UInt64=11`）。

### 映射（`src/il2cppc/Emit/`）

- `MethodMap.ParseStyles.cs`：`TryMapIntegerParse`（8 owner × 6 形）+
  `NarrowKind`/`NarrowOutByte` 表。owner 门扩至 8 个整数 owner。
- `MethodMap.ValueType.cs`：Int32/Int64 的 Parse styles/provider/TryParse styles 臂；
  Double/Single 12 个比较符臂。
- `MethodMap.Convert.cs`：`GetTypeCode(object)` 臂（`new[]{""}, "i"`）。
- `MethodRefResolver.cs`：6 个窄 owner 路由到 `TryMapParseStyles`
  （`System.Int32`/`System.Int64` 保留在 ValueType 的既有臂，不重复注册）。

## net48 实测契约（oracle 来源，非推断）

`NumberStyles` 数值必须实测，用例里不得写「常见值」：

| 名称 | 值 |
|---|---|
| `Integer` | 7（=AllowLeadingWhite\|AllowTrailingWhite\|AllowLeadingSign = 1\|2\|4） |
| `AllowHexSpecifier` | 512（0x200，**独占**；与任何其他位组合即 ArgumentException） |
| `AllowThousands` | 64 |

错误分类（`Parse`）：`null` → ArgumentNullException；malformed →
FormatException；越界 → OverflowException；未定义 style 位 → ArgumentException
（**先于**文本校验）；HexNumber 不接受符号；整数解析不接受千分位分隔符。

`ulong` 的无符号范围：`18446744073709551615` 通过；`-1` 与
`18446744073709551616` 抛 OverflowException。

## 验证

- [BASH] `scripts/difftest.ps1 -Case probe-numparse`：`ok=True`，双 1340B，
  sha `53a35878ff87a6fc8872ddb24277cfe0979fc56d92258518012dbb5c21e3590e`，diff=0。
- [BASH] 变异 1（hex 分支 `radix = hex ? 10 : base`）→ RED，firstDiff=89；
  恢复 → GREEN，`// MUT` 清零。
- [BASH] 变异 2（`ParseStyledU64` 负号返回 `Ok`）→ RED；恢复 → GREEN，MUT=0。
- [BASH] 回归 8 用例（probe-tsrem / probe-decrem / probe-decnarrow /
  decimalcase / timeext / convertcase / probe-convdt / typecheckcase）全 `ok=True`。
- [BASH] `scripts/green-gate.ps1 -CaseFilter probe-numparse`：PASS，
  ABI `checked=5845 match=5845 mismatch=0`。
- [BASH] C0：g++ `parse.cpp -Wall -Wextra` 0 警 0 错；
  `dotnet build src/il2cppc/il2cppc.csproj -c Debug --no-incremental` 0 警 0 错。

## 过程缺陷与纠正

1. **`icall_narrow_parse_styles` 的 kind 表漏 Int32/Int64**（表只到 5）。
   症状：`i32.p_styles` 等抛 OverflowException。补 `case 6` + default 后闭合。
2. **hex 分支误用 `base`**（`const int radix = hex ? 16 : base` 写反）。
   症状：`i16 hex FF` 得 0 而非 255。
3. **provider-only 默认 styles 写成 3**（应为 `Integer`=7）。
   症状：`i32.p2` 分歧。
4. **`ValueType.cs:125` 不可达 return**（`switch` 分支 `break` 后的同 case 语句）
   → CS0162 警告。判据与轮 98 同：`switch` 分支 `break` 后的同 case 语句是死代码。
5. **`ParseStyles.cs:129` 未用局部 `sText`** → CS0219。删除。
