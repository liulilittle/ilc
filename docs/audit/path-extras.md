# Path 扩展面 (轮 112)

## 范围

6 条 publicapi 行：
- `System.IO.Path`：`GetInvalidFileNameChars()`、`GetInvalidPathChars()`、`GetPathRoot(string)`、`IsPathRooted(string)`、`GetRandomFileName()`、`GetTempFileName()`

基线：unmapped 224→218（closed=6 new=0）/ resolved 1747→1753（gained=6 regressed=0）。

## net48 语义（本机 v4.0.30319 实测）

### GetInvalidFileNameChars / GetInvalidPathChars

| 集合 | 内容 | 数量 |
|---|---|---|
| FileName | 34,60,62,124,0..31,58,42,63,92,47 | 41 |
| Path | 34,60,62,124,0..31 | 36 |

两者都返回 **FRESH 数组**（实测 `ReferenceEquals` False）。

### GetPathRoot

| 输入 | 输出 |
|---|---|
| `C:\a\b` | `C:\` |
| `/`、`/a/b` | `\` |
| `\\srv\share\a` | `\\srv\share` |
| `\\srv` | `\\srv` |
| `a\b`、`a/b` | ``（空串） |
| `null` | `null` |
| ``（空串） | **ArgumentException** |

### IsPathRooted

| 输入 | 输出 |
|---|---|
| `C:\a` | True |
| `/a`、`\\srv\share` | True |
| `a\b`、`a/b` | False |
| ``、`null` | False |

### GetRandomFileName

12 字符：8 个随机 `a-z0-9` + `.` + 3 个随机 `a-z0-9`（实测 dot 恒在第 8 位）。

### GetTempFileName

在临时目录下创建 **0 字节** 的 `tmpXXXX.tmp` 并返回全路径；实测返回时文件已存在。

## 实现

- `src/runtime/include/internal/il2cpp_io.h` + `io.cpp`：6 条声明与定义。
  - `CharArrayFromCodeUnits`：**char 是 2 字节元素**，必须按 `char16_t` 写入
    （逐字节写会留下高字节残留：实测 0x22 变 0x3C22）。
  - `icall_path_get_path_root` 的 UNC 分支：先定位服务器名后的分隔符
    （共享名起点），再定位共享名后的分隔符（根终点）。
  - `icall_path_get_random_file_name` / `icall_path_get_temp_file_name` 用
    `il2cpp_rng_fill`（CSPRNG），临时文件用 `plat_file_open(...,"wb")` 创建。
- `src/il2cppc/Emit/MethodMap.IO.cs`：6 臂。

## 验证

| 项 | 结果 |
|---|---|
| `probe-pathex` difftest | `ok=True`，双 660B，sha `b6dc93f7d91c22949f41997da10b5068038c0a883f814367fb2e0d3dc91ee0d1` |
| 变异 P1（IsPathRooted 全部非空返回 true） | RED `firstDiff=457` |
| 变异 P2（GetPathRoot 空串不抛异常） | RED `firstDiff=368` |
| 变异恢复 | GREEN、`MUTANT` 全局扫描 0 |
| 回归 14 用例（pathext/pathdeep2/p-nb2-iopath/ioext/iochain/iocase/strpath/ioaudit1/ioaudit3/fileio2/fileops2/filecopy/filestreamcase/probe-fileopen） | 全 `ok=True` |
| green-gate `probe-pathex` | PASS（1320B） |
| `publicapi_unmapped_gate` | 218/1753 closed=0 new=0 regressed=0 gained=0，EXIT=0 |
| C0 | g++ io.cpp 0 错（4 条描述符 warning 为 HEAD 既有）；转译器 Debug 0 警 0 错 |

## 教训

1. **char[] 元素宽度是 2 字节**：`il2cpp_array_new(nullptr, 1, false, n)` 建的是
   1 字节元素数组，读出来高字节残留。必须 `elemSize=2` 并按 `char16_t` 写。
2. **探针里避免 `Array.ConvertAll<char,int>`**：运行时的 char[] 元素类型与
   该 API 期望的不匹配会抛「source array element kind mismatch」；改用显式
   循环读 `(int)chars[i]`。
3. **UNC 根本质是「服务器名 + 共享名」**：要定位两个分隔符（共享名起点与
   终点），只找一个会得到 `\\srv`。
4. **GetPathRoot 的空串是异常而非空结果**：与 null（→null）、相对路径（→空串）
   三者行为不同，必须分别覆盖。
