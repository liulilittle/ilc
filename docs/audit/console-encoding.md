# Console.OutputEncoding / InputEncoding（轮 104）

对齐口径：net48 oracle 逐字节。输入 `mscorlib.dll` =
`C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\mscorlib.dll`。

## 闭合范围

基线 `publicapi-unmapped-baseline.txt` 264 → 262，
`publicapi-resolved-baseline.txt` 1707 → 1709（gate `closed=2 new=0`、
`regressed=0 gained=2`，EXIT=0）。

闭合的 2 条：`System.Console::get_OutputEncoding` / `get_InputEncoding`。

## 实现

### 运行时

- `console.cpp`：新增 `console_input_code_page()`（`GetConsoleCP`，镜像既有
  `console_output_code_page()` 的 `GetConsoleOutputCP`；无控制台回退 UTF-8）。
- `encoding.cpp`：`icall_encoding_get_encoding_cp` 的 switch 增 `case 936`
  （主机 ANSI 页，zh-CN 上为 gb2312）；`GetBytesForPage`/`GetStringForPage`
  增 936 分支，走新增的 `il2cpp_encoding_ansi_*` 回退（ASCII 1 字节、其余
  2 字节；解码按 GBK lead/trail 配对折叠）。

### 映射（`src/il2cppc/Emit/MethodMap.Console.cs`）

`get_OutputEncoding` / `get_InputEncoding` 各 0 参臂 →
`icall_encoding_get_encoding_cp`，`appendLiterals` 注入
`console_output_code_page()` / `console_input_code_page()`，
`returnTypeName: "System.Text.Encoding"`。

## net48 实测契约（oracle 来源，非推断）

`probe-consoleenc`（双 190B，sha
`b7f3dca8718c83e990c611e4dc9be7df04b819164cc7db1a45447e6cde8e6be78`）：

| 行 | net48 |
|---|---|
| `OutputEncoding` | `utf-8/65001` |
| `InputEncoding` | `gb2312/936` |
| `OutputEncoding.GetBytes("Aé中")` 往返 | 6 字节 → 3 字符 |
| `InputEncoding.GetBytes("Aé中")` 往返 | **5 字节 → 3 字符** |
| `OutputEncoding == InputEncoding` | False |
| `OutputEncoding == Encoding.UTF8` | True |
| `InputEncoding == Encoding.UTF8` | False |

**gb2312 往返长度的推导**（oracle 反推）：`A`(0x41)=1B；`é`(0xE9) 在 CP936
无该字形 → GBK 编码器按「未知字符」发 2 字节；`中`(0x4E2D)=2B ⇒ 合计 5。
解码按 GBK 配对规则（lead≥0x80 消费下一字节）折叠回 3 字符。

## 验证

- [BASH] `scripts/difftest.ps1 -Case probe-consoleenc`：`ok=True`，双 190B，
  sha `b7f3dca8...`，diff=0，EXIT=0
- [BASH] **变异**：`il2cpp_encoding_ansi_count` 的 `(src[i]<=0x7F)?1:2` 改为
  恒 `1` → RED，`firstDiff=104`；恢复（Copy-Item）→ GREEN、`// MUT` 清零
- [BASH] 回归 11 用例（console2/console3/consolecase/consoledeep/
  consolestream/consolestream2/encodingcase/encodingconvcase/probe-encprop/
  probe-encodingprops/consoleio）全 `ok=True`
- [BASH] `scripts/green-gate.ps1 -CaseFilter probe-consoleenc`：PASS，
  ABI `checked=5873 match=5873 mismatch=0`
- [BASH] C0：g++ `encoding.cpp`/`console.cpp -Wall -Wextra` 仅既有
  `Il2CppClass` 聚合初始化 4 警（每文件）；转译器 Debug 0 警 0 错

## 过程缺陷与纠正

1. **green-gate 首跑 FAIL（LATENT=4）**：新增的 4 个 ansi 符号未在
   `il2cpp_encoding.h` 声明。补声明后 PASS（5869→5873）。
   判据：新增非 static 运行时函数必须同头文件声明。
2. **`EncodeBytes` 的回调签名不匹配**：把 2 参 count 函数传给 4 参 convert
   回调 → g++ `invalid conversion`。改为自管 `AllocBytes` + convert。
3. **`il2cpp_encoding_get_encoding_cp` 不含 936**：`Console.InputEncoding`
   拿到 936 后 factory 抛 `not a supported code page`。补 `case 936`。
4. **gb2312 解码长度**：首版用 `'?'`/`'?'`（两字节皆 0x3C，非 lead）导致
   解码得 5 字符而非 3；改用合法 GBK 序列 `0x81 0x40` 后配对折叠成立。
