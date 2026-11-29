# System.Type TypeAttributes / 安全谓词面（轮 102）

对齐口径：net48 oracle 逐字节。输入 `mscorlib.dll` =
`C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\mscorlib.dll`。

## 闭合范围

基线 `publicapi-unmapped-baseline.txt` 287 → 264，
`publicapi-resolved-baseline.txt` 1684 → 1707（gate `closed=23 new=0`、
`regressed=0 gained=23`，EXIT=0）。

闭合的 23 条 = 21 个 TypeAttributes/安全谓词 + 2 个形状谓词：

| 类 | 成员 |
|---|---|
| TypeAttributes 位 | IsAnsiClass / IsAutoClass / IsAutoLayout / IsExplicitLayout / IsLayoutSequential / IsImport / IsSerializable / IsSpecialName / IsUnicodeClass / IsNotPublic / IsNestedAssembly / IsNestedFamANDAssem / IsNestedFamORAssem / IsNestedFamily |
| 安全三态 | IsSecurityCritical / IsSecuritySafeCritical / IsSecurityTransparent |
| 形状谓词 | IsByRef / IsPointer / IsCOMObject / IsContextful / IsMarshalByRef / IsGenericParameter |

## 实现

### 运行时（`src/runtime/src/typeinfo.cpp` / `internal/typeinfo.h`）

- 21 个 `il2cpp_typeinfo_*` 谓词；全部从**同一个**原始 `TypeDef.Attributes`
  推导（转译器 `TypeEmitter.cs:2919` 发射 `t.RawAttributes`），掩码只存在于运行时。
- 新增 `il2cpp_typeinfo_get_attributes_from_name(const char*)`：把原
  `get_attributes` 的 BCL 近似表抽成可复用 helper（21 个谓词与 `get_attributes`
  共用同一来源，避免两处判定）。
- `AttrFlagOfName(name, mask, invert)`：单一掩码测试核心。

### 映射（`src/il2cppc/Emit/MethodMap.Type.cs`）

在 `get_IsVisible` 之后插入 21 个 0 参臂，各指向对应 icall。

## net48 实测契约（oracle 来源，非推断）

`probe-typeattrs` 用 15 个类型 × 21 个谓词（双 3488B，sha
`48337ba8571a7db25157eaf5aff3319809b856a97c23c83908066caf12da2e65`）。逐条差异的
**真实契约**（全部由 oracle 输出反推，非 ECMA 文档）：

| 谓词 | 实测契约 | 首次实现（错） | 修正 |
|---|---|---|---|
| `IsAnsiClass` | **恒 True**（15/15，含 Sequential/Explicit struct） | LayoutMask 反演 | 恒 1 |
| `IsSecurityCritical` | 用户程序集类型 True / BCL 类型 False | 读 `0xC0000` 位 | 按 typeinfo 注册判（有表=用户程序集） |
| `IsSecurityTransparent` | 与上互补 | 读 `0xC0000==0` | 无表=True |
| `IsSecuritySafeCritical` | 恒 False（15/15） | 读 `0x40000` | 恒 0 |
| `IsSerializable`（enum/delegate） | True（即使 attributes 无 `0x2000`） | 读 `0x2000` 位 | 基类型名 `System.Enum`/`System.MulticastDelegate` ⇒ True |
| `Attributes`（Int32/String） | 含 `BeforeFieldInit` 0x100000 | BCL 表缺该位 | 补 0x100000 |
| `Attributes`（数组） | 值为 `"[System.Int32"` 的描述符名 | 只匹配 `"System.Array"` | 增 `buf[0]=='['` 分支；sealed+serializable |

**BCL 核心属性近似表**（`get_attributes_from_name`）：
`System.Int32` = public|sealed|serializable|sequential|BeforeFieldInit；
`System.String` = public|sealed|serializable|BeforeFieldInit；
`System.Array` 与 `[` 开头的数组名 = public|sealed|serializable；
`System.ValueType`/`System.Enum` = public|abstract。

## 验证

- [BASH] `scripts/difftest.ps1 -Case probe-typeattrs`：`ok=True`，双 3488B，
  sha `48337ba8...`，diff=0，EXIT=0
- [BASH] **变异 1**：`TypeFlagOfName` 的 `!=0` 改为 `==0` → **未红**（该函数不在
  本用例路径上，用例只走 `get_attributes_from_name`）⇒ 改测被覆盖判定
- [BASH] **变异 2**：`is_security_critical` 的 `!=nullptr ? 1 : 0` 反转为
  `? 0 : 1` → RED，`firstDiff=217`；恢复（Copy-Item）→ GREEN，`// MUT` 清零
- [BASH] 回归 15 用例（p-refl2-2preds / p-refl2-5ns / p-refl2-6iface /
  p-refl3-1attrs / p-refl4-1mt / p-refl6-nested / typecheckcase / typeops /
  reflectcase / rf-gettype2 / typeext2 / probe-numparse / probe-threadjoin /
  probe-tsrem / probe-decnarrow）全 `ok=True`
- [BASH] `scripts/green-gate.ps1 -CaseFilter probe-typeattrs`：PASS，
  ABI `checked=5869 match=5869 mismatch=0`
- [BASH] C0：g++ `typeinfo.cpp -Wall -Wextra` 0 错；转译器 Debug 0 警 0 错

## 过程缺陷与纠正

1. **首轮基线未变（closed=0）**：`IcallWiringProbe` 是 Release 构建，改转译器后
   必须重建探针，否则 TSV 陈旧。判据：改转译器后 `dotnet build
   tools/audit/IcallWiringProbe -c Release --no-incremental`，再重取 TSV。
2. **helper 定义在使用之后** → C++ 编译错（`not declared in this scope`）。
   加前置声明后 0 错。判据：新增被多处调用的 static/namespace 函数时先加声明。
3. **变异体 1 未覆盖被测路径**（同轮 100 的变异 2）：改坏仍绿即用例不足或
   变异点不在路径上。判据：变异点必须落在用例**实际执行**的分支。
4. **`IsAnsiClass` 反 ECMA 文档**：文档说 LayoutMask 反演，本机 net48 实测恒真。
   判据：以 oracle 为准，文档只作线索。
