# StringComparer 实例面 + culture getter (轮 113)

## 范围

11 条 publicapi 行（`System.StringComparer`）：

- 6 条实例面：`Compare(object,object)` / `Compare(string,string)`、
  `Equals(object,object)` / `Equals(string,string)`、
  `GetHashCode(object)` / `GetHashCode(string)`
- 4 条 culture getter：`get_CurrentCulture` / `get_CurrentCultureIgnoreCase` /
  `get_InvariantCulture` / `get_InvariantCultureIgnoreCase`
- 1 条**未闭合**：`Create(CultureInfo, bool)`（返回 `System.CultureAwareComparer`，
  运行时无该对象模型；需 culture 名 payload，登记为下轮切片）

基线：unmapped 218→219（新增 Create 进入 core 白名单）/ resolved 1753→1765（+12）。

## net48 语义（本机 v4.0.30319 实测）

### Compare 的返回值

| 输入 | Ordinal | OrdinalIgnoreCase | CurrentCulture |
|---|---|---|---|
| `("a","b")` | -1 | -1 | -1 |
| `("a","c")` | **-2** | **-2** | -1 |
| `("ab","a")` | **98** | — | 1 |
| `("","a")` | **-97** | — | -1 |
| `(null,null)` | 0 | 0 | 0 |
| `(null,"a")` | -1 | -1 | -1 |
| `("a",null)` | 1 | 1 | 1 |

**关键**：Ordinal 系返回**原始单元差**（`CompareOrdinalHelper`），
culture 系返回 `CompareStringEx` 的夹紧 -1/0/+1。既有
`il2cpp_string_compare_ordinal`（string_compare.cpp）是**夹紧**实现，
不能用于 StringComparer —— 新增 `il2cpp_string_compare_raw` /
`_raw_ignore_case`（stringext2.cpp 的 `ComparePayloads`/`ComparePayloadsFold`
导出包装）。

### OrdinalIgnoreCase.GetHashCode 是单累加器

实测 25 样本（含重音拉丁、混合大小写）：

```
h = 5381;
for each unit c: h = ((h << 5) + h) ^ (c & ~0x20);   // 折叠为大写，单累加器
return h;
```

| 输入 | OrdinalIgnoreCase | Ordinal（双累加器） |
|---|---|---|
| `"a"` | 177636 | 372029373 |
| `"A"` | 177636 | 372029405 |
| `""` | 5381 | 371857150 |
| `"abc"` | 193443493 | 1099313834 |

**与 `icall_string_get_hash_code_mode(1)` 不同**：后者是双累加器 + ASCII
小写折叠（netcore 构造）。新增专用
`il2cpp_string_comparer_hash_ordinal_ignore_case`。

### culture getter 的身份

| getter | `ReferenceEquals(x, x)` |
|---|---|
| `Ordinal` / `OrdinalIgnoreCase` / `InvariantCulture` / `InvariantCultureIgnoreCase` | True |
| `CurrentCulture` / `CurrentCultureIgnoreCase` | **False**（每次新对象） |

本机 zh-CN 下 `CurrentCulture` 与 `InvariantCulture` 对全部测例同值
（`-356107186` 等）；但 `CompareInfo` 确实按 locale 分派
（tr-TR 的 `I`/`İ` 与 en-US 不同），故不能统一。

## 实现

- `src/runtime/src/stringext2.cpp`：新增 `il2cpp_string_compare_raw` /
  `_raw_ignore_case`（原始差值）；`il2cpp_string_compare_culture` 重构为
  委托 `il2cpp_string_compare_culture_locale(a,b,ignoreCase,locale)`
  （locale 选择同 `il2cpp_culture_hash`：nullptr=用户默认，""=invariant）。
- `src/runtime/src/arraysort.cpp`：
  - 4 个 culture 单例 klass + getter（klass 名区分 collation）
  - `ClassifyStringComparer`（按 receiver klass 名分派，未知名 LOUD）
  - `il2cpp_string_comparer_compare` / `_equals` / `_hash`
  - `il2cpp_string_comparer_hash_ordinal_ignore_case`（单累加器）
- `src/il2cppc/Emit/MethodMap.Collections.cs`：4 getter 臂 + 3 实例臂
  （含基类 `System.StringComparer` 作为合法 receiver hint）。
- `tools/audit/publicapi_unmapped_gate.py`：`CORE_OWNERS` 增
  `System.StringComparer`（有意拓宽门禁，注释已注明）。

## 验证

| 项 | 结果 |
|---|---|
| `probe-strcmp113` difftest | `ok=True`，双 415B，sha `021eaa3050624def75d4cce628db2b560a74fc8d8f9ab8590c0c71793c7b2753` |
| 变异 V1（OrdinalIgnoreCase hash 用双累加器） | RED `firstDiff=230` |
| 变异 V2（ordinal 比较用夹紧版） | RED `firstDiff=21` |
| 变异 V3（culture 归为 ordinal） | RED `firstDiff=298` |
| 变异恢复 | GREEN、`MUTANT` 全局扫描 0 |
| 回归 13 用例（strsort_ordinal/comparerdeep/strcomp2/stringext/arraysortdeep/p-nb9-usercmp/hseta2/hsetbis4/g4dictstrstr/sortdeep/stringext2/strcompare/arrcomp/linqdeep） | 全 `ok=True` |
| green-gate `probe-strcmp113` | PASS（830B） |
| `publicapi_unmapped_gate` | 219/1765 closed=0 new=0 regressed=0 gained=0，EXIT=0 |
| C0 | 转译器 Debug+Release 0 警 0 错；g++ arraysort/stringext2/string_compare/valuesemantics 0 错 |

## 教训

1. **Ordinal 比较的返回值是原始差值**，不是夹紧 -1/0/1。既有
   `il2cpp_string_compare_ordinal` 是夹紧的（用于排序），直接复用会让
   `Compare("a","c")` 返回 -1 而非 -2。
2. **OrdinalIgnoreCase.GetHashCode 是单累加器**，与 Ordinal 的双累加器、
   与 `icall_string_get_hash_code_mode(1)` 的双累加器小写折叠**三者互不相同**。
   必须逐条实测，不能类推。
3. **探测的 receiverType 提示是 owner 本身**（抽象基类），不是具体子类 ——
   映射臂必须接受基类 hint，否则探测报 unmapped 而实际调用点是 resolved。
4. **探测构建需先 build 转译器的同配置**：ProjectReference 的 `-o` 目录
   复制的是该配置的产物；只 build Debug 转译器而探测用 Release 会拿到旧 dll
   （本轮实测 Release 产物停在 00:40，导致基线假不动）。
5. **gate 的 CORE_OWNERS 白名单决定基线口径**：新增 owner 必须同步白名单
   与基线，否则改动「不计入」基线（假不动）。
