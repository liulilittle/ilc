# String.StartsWith/EndsWith(string, bool, CultureInfo)（轮 118）

## 范围

2 条 `System.String` publicapi 行闭合：

- `StartsWith(String, Boolean, CultureInfo)`
- `EndsWith(String, Boolean, CultureInfo)`

基线：unmapped 198→196 / resolved 1786→1788（closed=2 new=0 regressed=0 gained=2）。

## net48 语义（本机 v4.0.30319 实测）

```
s = "Hello World"; ci = InvariantCulture
s.StartsWith("Hello", false, ci) -> True
s.StartsWith("hello", false, ci) -> False     (ordinal 区分大小写)
s.StartsWith("hello", true,  ci) -> True      (ignoreCase)
s.EndsWith("World", false, ci)   -> True
s.EndsWith("world", true,  ci)   -> True
s.StartsWith("", false, ci)      -> True      (空 needle 恒真)
s.StartsWith(longer, false, ci)  -> False     (needle 更长)
st = "Straße"
st.StartsWith("STRA", true, ci)              -> True
st.StartsWith("strasse", true, de-DE)        -> False  (culture 不展开 ß==ss)
st.EndsWith("ßE", true, ci)                  -> True
```

结论：`(value, ignoreCase, culture)` 折叠为 **ordinal** 模式 ——
`ignoreCase == true` → OrdinalIgnoreCase；`false` → Ordinal。
`CultureInfo` 参数被接受但不改变 ASCII 域的比较（`ß`/`ss` 不展开，
与 `StringComparison.InvariantCultureIgnoreCase` 同族的文档化偏差）。

## 实现

### 运行时（`stringext3.cpp` + `il2cpp_string_ext3.h`）

新增两个 icall：

- `icall_string_startswith_bool(this, value, ignoreCase)` → `PrefixMatches(..., ignoreCase)`
- `icall_string_endswith_bool(this, value, ignoreCase)` → `SuffixMatches(..., ignoreCase)`

null 语义与既有 `StartsWith(string)` 一致：receiver null → NRE；
`value` null → ArgumentNullException。

### 转译器（`MethodMap.String.cs`）

3 参形态映射到 bool icall：`ParamCount=3`（折叠弹 3 个值）、
`casts={"","","i"}`、`argOrder={0,1,2}` —— 第三槽取 IL 的 bool 参数
（索引 2），`CultureInfo` 参数（索引 3）无槽，不发射。

**关键陷阱**：`ParamCount` 必须等于 IL 参数个数，否则折叠弹栈数不足会
在 IL 栈上遗留参数（ValueTuple `.ctor` 臂的同一契约）；
`casts`/`argOrder` 只描述**要发射的槽**，多余的 IL 参数直接省略即可
（不需要 `drop` 占位，`drop` 反而会让该槽不发射）。

## 验证

| 项 | 结果 |
|---|---|
| `probe-s118` difftest | `ok=True`，双 153B，sha `b2b8f25ff884704c5a3d427213f7459632490250f086e626b2a4b7dc4597f0aa` |
| 变异（两个 bool icall 的 `ignoreCase` 取反） | RED `firstDiff=19` |
| 变异恢复 | GREEN、`MUTANT` 全局扫描 0 |
| 回归 12 用例 | 全 `ok=True`（strcompare/strcomp2/stringext/stringext2/strsort_ordinal/probe-s118/probe-strcmp113/parseint/strdeep/strpath/numchain） |
| green-gate `probe-s118` | PASS（306B） |
| `publicapi_unmapped_gate` | 196/1788 closed=0 new=0 regressed=0 gained=0，EXIT=0 |
| C0 | 转译器 Debug+Release 0 警 0 错；g++ stringext3.cpp `-Wall -Wextra` 0 错 |

## 教训

1. **`ParamCount` = IL 参数数，`casts`/`argOrder` = 发射槽**：两者独立。
   折叠按 `ParamCount` 弹栈，发射按 `casts`/`argOrder` 决定发什么。
   多余的 IL 参数直接不给槽，不用 `drop` 占位。
2. **`argOrder` 的索引指向折叠后的 `args` 列表**（含 receiver 在索引 0）：
   `args[0]=receiver, args[1]=value, args[2]=bool, args[3]=culture`。
   需要 bool 就 `{0,1,2}`，需要 culture 就 `{0,1,3}`。
3. **bool 常量经折叠后是 `IntConstExpr`**，发射为 `static_cast<int32_t>(0LL)`，
   与运行时 `bool` 形参布局兼容。
