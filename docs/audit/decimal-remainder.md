# System.Decimal 剩余面接线（轮 96，decimalrem）

## 目标

把 net48 mscorlib `System.Decimal` 的 `publicapi unmapped` 从 16 条压到 1 条
（只剩 `.ctor(int[])`），并给每条接线附逐字节 oracle 证据与变异测试。

## 闭合的 15 条

| 成员 | 运行时 icall | 语义依据 |
|---|---|---|
| `op_Increment(decimal)` | `icall_decimal_increment` | net48 `operator ++(decimal d) => Add(d, 1)` |
| `op_Decrement(decimal)` | `icall_decimal_decrement` | net48 `operator --(decimal d) => Subtract(d, 1)` |
| `op_UnaryPlus(decimal)` | `icall_decimal_copy` | net48 `operator +(decimal d) => d`（恒等） |
| `ToByte(decimal)` | `icall_decimal_to_byte_value` | 截断 + 范围检查（与 op_Explicit 同契约） |
| `ToSByte(decimal)` | `icall_decimal_to_sbyte_value` | 同上 |
| `ToInt16(decimal)` | `icall_decimal_to_int16_value` | 同上 |
| `ToUInt16(decimal)` | `icall_decimal_to_uint16_value` | 同上 |
| `Round(decimal, MidpointRounding)` | `icall_decimal_round_mode` | net48 2 参形状 decimals 缺省 0 |
| `Equals(decimal, decimal)`（static） | `icall_decimal_equals` | DecCalc.Equals（scale 不敏感） |
| `GetTypeCode()` | `icall_decimal_get_type_code` | 常量 TypeCode.Decimal == 15 |
| `GetBits(decimal)` | `icall_decimal_get_bits` | `new int[]{ lo, mid, hi, flags }` |
| `FromOACurrency(long)` | `icall_decimal_from_oa_currency` | 尾零折算进 scale |
| `ToOACurrency(decimal)` | `icall_decimal_to_oa_currency` | 半偶舍入到 4 位再 ×10000 |
| `op_Explicit(double) -> decimal` | `icall_decimal_ctor_double` | `new decimal(value)`（15 位有效数字） |
| `op_Explicit(single) -> decimal` | `icall_decimal_ctor_float` | `new decimal(value)`（7 位有效数字） |

## 关键实测事实（net48 oracle）

以下均由本机 .NET Framework 4.8 反射/执行取得，命令与输出见
`.opencode/tmp/decoracle`（构建 + 运行日志）：

- `op_Increment(1.5m)=2.5`，`op_Decrement(1.5m)=0.5`，`op_UnaryPlus(-1.5m)=-1.5`
- `op_Increment(0m)=1`，`op_Decrement(0m)=-1`
- `op_Increment(decimal.MaxValue)` / `op_Decrement(decimal.MinValue)` → **OverflowException**
- `Round(1.5m, ToEven)=2`，`Round(2.5m, ToEven)=2`，`Round(2.5m, AwayFromZero)=3`
- `Round(d, (MidpointRounding)2)` → **ArgumentException**（net48 只收 0/1）
- `GetTypeCode()` == 15（`(int)((IConvertible)1.5m).GetTypeCode()` 同）
- `GetBits(1234.5678m)` = `{12345678, 0, 0, 262144}`（262144 = 0x40000，scale 4）
- `GetBits(-1.5m)` 的 flags = `-2147418112` = `0x80010000`（符号位 + scale 1）
- `FromOACurrency(0)` = `"0.0000"`（scale 4），`FromOACurrency(1)` = `"0.0001"`
- `FromOACurrency(129900)` = `"12.99"`，`FromOACurrency(9999999999999999)` = `"999999999999.9999"`
- `ToOACurrency(12.99m)=129900`，`ToOACurrency(0.00005m)=0`（半偶），
  `ToOACurrency(decimal.MaxValue)` → **OverflowException**
- `(decimal)1.5 == 1.5m`，`(decimal)(1f/3f) == 0.3333333m`，
  `(decimal)16777216f == 16777220m`

## IL 形状实测

`d++`（decimal）经 Roslyn 编译为 `call Decimal::op_Increment`，再赋值：

```
ldc.i4.s 15; ldc.i4.0 ×3; ldc.i4.1; newobj Decimal::.ctor; call Decimal::op_Increment; pop
```

（`.opencode/tmp/decinc` 的 MethodBody 解码，token `0A00001D`。）
因此映射臂按普通静态调用形状写即可，无需特殊 ++ 处理。

## 签名码

- decimal 形参 = `0x11`（VALUETYPE，与 enum/DateTime 同码，须按 owner 区分）。
- `op_Explicit` 的反向（double/single → decimal）：源字节 `0x0D`/`0x0C`，
  目标 decimal 只在 **返回字节** `0x11` 可见 —— 必须同时判 `ret`。
- `Round(decimal, MidpointRounding)`：`ps = [0x11, 0x11]`（mode 是 enum）。
- `FromOACurrency` 的 `long` = `0x0A`；`ToOACurrency` 返回 `int64`（ResultKind `"l"`）。

## 证据

- `probe-decrem`：1453B，oracle 与 runtime sha 均为
  `247f4313c1cfdca8ddec200c43f7c06398cf97b72a9fd891d56e618314e9489a`，`diff=0`。
- 变异 1：`icall_decimal_increment` 的 `ctor_int32(&one, 1)` → `2`，
  `ok=False`，`firstDiff=56`（RED）。
- 变异 2：`icall_decimal_to_oa_currency` 的 `RoundCore(v, 4, 0)` → `RoundCore(v, 4, 1)`
  （AwayFromZero），`ok=False`，`firstDiff=1252`（RED）。
- 两次恢复后 `// MUT` 清零、`ok=True`（GREEN）。
- `publicapi_unmapped_gate`：`unmapped 367→352 closed=15 new=0`、
  `resolved 1604→1619 regressed=0 gained=15`，`EXIT=0`。
- C0：`g++ -Wall -Wextra decimal.cpp` 0 错 0 警；转译器 Debug 0 警 0 错。
- green-gate `-CaseFilter probe-decrem` PASS（2906B）。

## 遗留

- `.ctor(int[])`：需 `int32[]` → 4 字段 decimal 构造，本轮不做（保持 unmapped）。
- `System.Decimal` 剩余 1 条 unmapped；其余 core owner 的大族（Type 47 / Console 35 /
  File 34 / ArrayList 27 / Thread 27 / Convert 24 / Encoding 10 / GC 8）未动。
