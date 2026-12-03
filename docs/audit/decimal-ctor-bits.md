# audit: System.Decimal 的 .ctor(int[]) 四词构造

轮次 127。core unmapped 基线 164/1819 → 163/1820。

## 1. 契约（net48 逐字节实测）

来源：`.opencode/tmp/gc126/dc.cs` 在 net48 下运行。

| 输入 | net48 行为 |
|---|---|
| `new decimal(null)` | `ArgumentNullException` |
| `new decimal(new int[3])` / `new int[5]` | `ArgumentException` |
| `bits[3]` scale > 28 | `ArgumentException` |
| `bits[3]` 保留位（0x40000000 等） | `ArgumentException` |
| 正常四词 | 16 字节映像即 `{lo=w0, mid=w1, hi=w2, flags=w3}` |
| `new decimal(new int[]{0,0,0,unchecked((int)0x80000000u)})` | 打印 `0`（**不是 `-0`**） |

判据：`il2cpp_decimal_is_valid_flags(int32_t)` 是既有校验器（scale ≤ 28 且无保留位）。

## 2. 改动

### 2.1 运行时

`src/runtime/include/internal/decimal.h` 新增：

```cpp
void icall_decimal_ctor_bits(Il2CppDecimal* out, il2cpp::Il2CppObject* bits);
```

`src/runtime/src/decimal.cpp` 新增实现（`icall_decimal_ctor_bits`，约 2409 行后）：

```cpp
if (bits == nullptr) { ... ArgumentNullException ... }
auto* arr = reinterpret_cast<il2cpp::Il2CppArray*>(bits);
if (arr->length != 4) { ... ArgumentException ... }
int32_t* w = reinterpret_cast<int32_t*>(arr->data);
const int32_t flags = w[3];
if (!il2cpp_decimal_is_valid_flags(flags)) { ... ArgumentException ... }
const bool negative = (flags & kDecimalSignMask) != 0
                      && (w[0] != 0 || w[1] != 0 || w[2] != 0);
out->lo64 = (uint32_t)w[0] | ((uint64_t)(uint32_t)w[1] << 32);
out->hi32 = (uint32_t)w[2];
out->flags = (flags & kDecimalScaleMask) | (negative ? kDecimalSignMask : 0);
```

### 2.2 转译器

`src/il2cppc/Emit/MethodMap.Decimal.cs` 的 `case ".ctor"` 新增臂：

```csharp
if (ps.Length == 1 && ps[0] == 0x1D)
    return I("il2cpp::runtime::icall_decimal_ctor_bits", 1, false, false, true,
        new[] { "r:il2cpp::Il2CppArray*" }, "dec");
```

## 3. 关键坑（判据）

1. **映射 cast `r:` 是直通**：`EmitIcallCallArgs` 的
   `var rc when rc.StartsWith("r:") => code`（`CodeGenerator.cs:14133`）直接发射表达式，
   **不做 static_cast**。生成实参是 `Il2CppObject*`，与 `Il2CppArray*` 形参不兼容 ⇒
   运行时签名用 `il2cpp::Il2CppObject*`，函数内 `reinterpret_cast<Il2CppArray*>`。
2. **sign-only 归零 + scale 掩码必须同时保留**：首版 `flags = negative?sign:0`
   丢了 scale（difftest `firstDiff=45`）；改归零后 `-0` 差异（`firstDiff=356`）暴露。
3. **单元合成 PE 的 SZARRAY 需元素 TypeRef**：`0x1D` 后必须跟 TypeDefOrRef coded index，
   否则解码器 `Read out of bounds`（`MethodSignatureCoder.cs:376`）。

## 4. 证据

- difftest `probe-dec127`：`ok=True`，oracle/runtime 各 359B，sha
  `97956b3e3742d745caa1ad4edbd2ae14fc8fcdbeda7dddf66005c5790c46461e`
- 变异：V1（去 sign-only 归零）RED `firstDiff=356`；V2（flags 原样透传）RED 356；
  V3（length≠4 不抛）RED 213；恢复 MUT=0
- 单元：`MethodMapTests.DecimalCtorBits127` 2 断言；全量 4266/4266
- green-gate `-CaseFilter probe-dec127` PASS；green-contracts 登记于行 516
- gate：`publicapi_unmapped_gate --wiring .opencode/tmp/wiring17.tsv
  --baseline scripts/publicapi-unmapped-baseline.txt
  --resolved-baseline scripts/publicapi-resolved-baseline.txt` →
  unmapped 163/163 closed=0 new=0；resolved 1820/1820 regressed=0 gained=0；EXIT=0
- C0：`decimal.cpp` g++ `-std=c++17 -Wall -Wextra` 0 error；转译器 Debug/Release 0 警 0 错
- 回归：decimalcase/decimalhash1/decimalops2/decfmt/decformat/decimaldeep2/
  decimalparse/decrvalue 全 `ok=True`
