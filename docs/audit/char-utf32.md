# System.Char UTF-32 / 文化大小写 / TryParse 表面（轮 93）

## 范围

net48 mscorlib `System.Char` 的 11 条 unmapped 中，本轮闭合 10 条：

| 成员 | 签名 | 运行时入口 |
|---|---|---|
| `ConvertFromUtf32` | `String (Int32)` | `icall_char_convert_from_utf32` |
| `ConvertToUtf32` | `Int32 (Char, Char)` | `icall_char_convert_to_utf32_pair` |
| `ConvertToUtf32` | `Int32 (String, Int32)` | `icall_char_convert_to_utf32` |
| `GetUnicodeCategory` | `UnicodeCategory (Char)` | `icall_char_get_unicode_category` |
| `IsLetterOrDigit` | `Boolean (String, Int32)` | `icall_char_s_is_letter_or_digit` |
| `IsNumber` | `Boolean (Char)` | `icall_char_is_number` |
| `ToLower` | `Char (Char, CultureInfo)` | `icall_char_to_lower_culture` |
| `ToUpper` | `Char (Char, CultureInfo)` | `icall_char_to_upper_culture` |
| `ToString` | `String (IFormatProvider)` | `icall_char_to_string_culture` |
| `TryParse` | `Boolean (String, Char&)` | `icall_char_try_parse` |

未闭合：`ToString ()` / `ToString (Char)` 已在轮 86 闭合；net48 `System.Char` 的
publicapi 行现为 0 条 unmapped（本轮基线 unmapped 387→377 / resolved 1584→1594）。

## 逐字节证据（net48 oracle）

用例 `tests/cases/probe-charutf`，759B 双侧一致，sha
`01f8a8365940f34fe2608a4405117a2194925991013038df016d3aa2cf74ded6`，diff=0。

关键语义（全部由 oracle 实测，非推断）：

- `ConvertFromUtf32(-1)` / `(0x110000)` → `ArgumentOutOfRangeException`。
- `ConvertToUtf32('A','B')` → `ArgumentOutOfRangeException`（非代理项对）。
- `ConvertToUtf32("AB",1)` = 0x66；越界 → `ArgumentOutOfRangeException`。
- 孤立高代理项 → `ArgumentException`；null → `ArgumentNullException`。
- `GetUnicodeCategory`：`'\n'` = 14（**Control 必须先于 whitespace** 判定）、
  `' '` = 11、`'A'` = 0、`'1'` = 8、`ǅ` = 2（TitlecaseLetter）、
  `😀` 单元 = 16、`é` = 1、`€` = 26（CurrencySymbol）、`◌̀` = 5（NonSpacingMark）。
- `IsNumber`：`'5'`/`²`/`٠`/`Ⅰ`/`½` 全 true，`'A'` false（Nd|Nl|No）。
- `IsLetterOrDigit(s,i)` 越界 → `ArgumentOutOfRangeException`，null → `ArgumentNullException`。
- `ToLower('I', invariant)` = `i`；`ToUpper('i', invariant)` = `I`。
- `TryParse`：`"A"`→`True:A`；`"AB"`/`""`/`null`→`False:<NUL>`（out 槽清零，永不抛）。
- `ToString(IFormatProvider)`：`'A'`→`A`、`'z'`→`z`、`'!'`→`!`（provider 丢弃）。

## 签名码事实（本轮实测，禁止凭直觉复用）

- `char` 参数码 = **0x03**（不是 0x04）；`char&`（TryParse 的 out）也是 **0x03**。
- `IFormatProvider` / `CultureInfo` = **0x12**（ELEMENT_TYPE_CLASS）。
- `NormalizationForm`/枚举 = 0x11；`Decimal` = 0x11（同码，须按 arg0Type 区分）。
- `deref:c` 不存在于 cast 码表；`unbox:c` 无条件 `static_cast<Il2CppObject*>`。
- `ArgOrder` 槽 `-1` → 发 `nullptr` 且**忽略** `lit:`；`drop` 使该实参消失
  （发射参数个数 = 非 drop 槽数，**必须等于运行时 arity**）。
- 2 参 `(char, CultureInfo)` 且丢弃 provider 的可行形状：
  `pc=2` + `casts {"c",""}` + `argOrder {0,-1}`（运行时 2 参，culture 收 nullptr）。
- `ToString(IFormatProvider)` 的可行形状：`pc=2` + `casts {"deref:u2","drop"}`
  → 发射 1 个实参（receiver 的地址被 deref 成 2 字节单元），运行时 1 参
  `int32_t`。provider 是 0x12 CLASS，**不能**用 `drop` 之外的方式丢弃。
- `char.ToString(IFormatProvider)` 的 receiver 以 **ldloca 地址**到达（值类型
  `this` ABI）→ 用 `deref:u2` 读原生 2 字节单元。

## 变异测试

- 改坏 `icall_char_convert_to_utf32_pair`（高低位互换）→ `ok=False`、
  `firstDiff stdout=174`（RED）。
- 恢复（`Copy-Item` + 刷新 mtime）→ `ok=True`、sha 一致（GREEN），`MUT=0`。

## 已知边界

- 运行时 char 域为 ASCII/Latin-1：`ToLower/ToUpper(char, CultureInfo)` 丢弃
  culture（invariant 映射）。net48 在 invariant 下与本运行时逐字节一致；
  非 invariant culture 的大小写差异**未验证**（本轮未覆盖）。
- `ConvertFromUtf32` 的 surrogate 区间（0xD800-0xDFFF）→ `ArgumentOutOfRangeException`，
  已由 `chi`/`cneg` 两条负路径覆盖。
