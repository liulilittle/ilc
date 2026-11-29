# System.Decimal 窄整数显式/隐式转换（轮 95）

## 范围

net48 mscorlib `System.Decimal` 的 26 条 unmapped 中，本轮闭合 10 条：

| 成员 | 签名 | 运行时入口 |
|---|---|---|
| `op_Explicit` | `Byte (Decimal)` | `icall_decimal_to_byte` |
| `op_Explicit` | `SByte (Decimal)` | `icall_decimal_to_sbyte` |
| `op_Explicit` | `Int16 (Decimal)` | `icall_decimal_to_int16` |
| `op_Explicit` | `UInt16 (Decimal)` | `icall_decimal_to_uint16` |
| `op_Explicit` | `Char (Decimal)` | `icall_decimal_to_uint16`（同 ushort 路径） |
| `op_Implicit` | `Decimal (Byte)` | `icall_decimal_ctor_uint32` |
| `op_Implicit` | `Decimal (SByte)` | `icall_decimal_ctor_int32` |
| `op_Implicit` | `Decimal (Int16)` | `icall_decimal_ctor_int32` |
| `op_Implicit` | `Decimal (UInt16)` | `icall_decimal_ctor_uint32` |
| `op_Implicit` | `Decimal (Char)` | `icall_decimal_ctor_uint32` |

未闭合 16 条（见 plan.md「Decimal 剩余」）。

## 关键语义区分（易错）

**`op_Explicit`/ToXxx 是「斩断」，不是「四舍五入」**：

- `(byte)256m` → `OverflowException`（不是 0）
- `(byte)1.9m` → `1`（斩断）
- `(byte)(-1m)` → `OverflowException`（无符号目标拒绝负值）
- `(short)32768m` → `OverflowException`；`(short)(-32769m)` → `OverflowException`
- `(char)65536m` → `OverflowException`

`Convert.ToByte(decimal)` 等则是**四舍五入到偶数**再范围检查
（`icall_decimal_to_*_round` 族），两条契约不可混用。

## 签名码事实（本轮实测）

`MethodSignatureCoder.EncodePropertyType` 的 switch（`:270-283`）：

```
0x02=Boolean  0x03=Char     0x04=SByte    0x05=Byte
0x06=Int16    0x07=UInt16   0x08=Int32    0x09=UInt32
0x0A=Int64    0x0B=UInt64   0x0C=Single   0x0D=Double
```

**有符号在对应无符号之前**（`sbyte(0x04) < byte(0x05)`，`int16(0x06) < uint16(0x07)`）。
轮 94 曾按直觉写反，导致 `(short)32767m` 被路由到 `to_sbyte`（返回 -127）。

## 逐字节证据（net48 oracle）

用例 `tests/cases/probe-decnarrow`，724B 双侧一致，sha
`03c9c81c2c5b3f7613229bbceaf021597b81f05cd8e86066f272350bad1a6542`，diff=0。

实测输出（26 行）要点：
- `b_255=255 / b_256=OverflowException / b_frac=1 / b_neg=OverflowException`
- `s_127=127 / s_128=OverflowException / s_n128=-128 / s_n129=OverflowException`
- `i_32767=32767 / i_32768=OverflowException / i_n32768=-32768 / i_n32769=OverflowException`
- `u_65535=65535 / u_65536=OverflowException / u_neg1=OverflowException`
- `c_65=65 / c_65535=65535 / c_65536=OverflowException / c_frac=65`
- 隐式：`imp_b=200 / imp_s=-50 / imp_i=-1234 / imp_u=40000 / imp_c=90`，三等值 True

## 变异测试

- 把 `icall_decimal_to_byte` 的 `if (r > 255)` 改成 `> 254` → `ok=False`、
  `firstDiff stdout=34`（RED）。
- 恢复（`Copy-Item` + 刷新 mtime）→ `ok=True`、sha 一致（GREEN），`// MUT` 清零。

## 实现要点

- 4 个新 icall 全部 **truncate 优先**（复用 `ToUInt64Core`/`ToInt64Core`），
  再做窄范围检查；结果一律走 int32 ABI 槽（与既有 `*_round` 族一致）。
- `op_Implicit` 的窄源按 C# 源语义选 ctor：byte/ushort/char → `ctor_uint32`
  （源码是 `new decimal((uint)value)`），sbyte/int16 → `ctor_int32`
  （源码是 `new decimal(value)`）。
