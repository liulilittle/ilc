# File factory surface (轮 106)

## 范围

`System.IO.File` 的 9 个静态工厂成员（12 条 publicapi 行）：

| 成员 | 运行时工厂 | net48 转发目标（file.cs） |
|---|---|---|
| `CreateText(path)` | `icall_file_create_text` | `new StreamWriter(path, append:false)` |
| `AppendText(path)` | `icall_file_append_text` | `new StreamWriter(path, append:true)` |
| `OpenText(path)` | `icall_file_open_text` | `new StreamReader(path)` |
| `Create(path)` | `icall_file_create` | `new FileStream(path, Create, ReadWrite, None)` |
| `Create(path,int)` | `icall_file_create_buffered` | 同上 + bufferSize |
| `Create(path,int,FileOptions)` | `icall_file_create_buffered` | 同上 + options |
| `Create(path,int,FileOptions,FileSecurity)` | `icall_file_create_buffered` | 同上 + ACL |
| `Open(path,FileMode)` | `icall_file_open` | `new FileStream(path, mode, 默认 access, None)` |
| `Open(path,FileMode,FileAccess)` | `icall_file_open_access` | 同上 |
| `Open(path,FileMode,FileAccess,FileShare)` | `icall_file_open_access` | 同上 |
| `OpenRead(path)` | `icall_file_open_read` | `new FileStream(path, Open, Read, Read)` |
| `OpenWrite(path)` | `icall_file_open_write` | `new FileStream(path, OpenOrCreate, Write, None)` |

基线：unmapped 251→239（closed=12 new=0）/ resolved 1720→1732（gained=12 regressed=0）。

## 关键设计：工厂 icall 自己分配对象

转译器的静态调用**没有 newobj**（`File.CreateText` 是 `call`，不是 `newobj`），
所以运行时工厂必须自己 `il2cpp_object_new(&System_IO_*_class)` 再跑 ctor。
先例：`il2cpp_stream_memory_from_bytes`（streamio.cpp:2149，同型「分配+初始化合一」）。

这样做的收益：**throw-chain 契约自动继承**。`ArgumentNullException` /
`ArgumentException`（FileMode/FileAccess 组合）/ `FileNotFoundException`
全部来自既有的 `FileStreamCtorCommon` / `*_path_ctor`，不重复实现。

## 顺带修复的既有缺陷：CanRead 不按 FileAccess 收窄

首轮 difftest `firstDiff=122`：`openwrite.canread` oracle=True（即 CanRead==false）
而 runtime=False。

- **根因**：`il2cpp_stream_file_open` 的 capability 只按 `baseMode` 派生
  （`streamio.cpp:668`），而 `FileAccess.Write` + `Open`/`OpenOrCreate` 经
  `StreamTranslateFileMode` 落到 runtime mode 3（`"r+b"`），于是 `canRead=true`。
- **net48 实测**（probe-fo2 逐点 oracle）：
  `Open+Write` → `r=False w=True`；`OpenOrCreate+Write` → `r=False w=True`；
  `Truncate+Write` → `r=False w=True`；`Create+Write` → `r=False w=True`；
  `Open+Read` → `r=True w=False`；`OpenOrCreate+Read` → `r=True w=False`；
  `Open+ReadWrite` → `r=True w=True`。
  ⇒ **capability 跟随 FileAccess，不跟随 fopen 模式**。
- **修法**：在 `baseMode` 派生之后对 write-only 的 mode 3 收窄
  （`streamio.cpp:678`）。字节层 READ/WRITE 守卫本就查 `canRead/canWrite`，
  所以写独占流在字节 API 上也不可读——与 net48 一致。
- **影响面**：该判定被全部 16 个 IO/stream 用例共享，回归全绿。

## 实现

- `src/runtime/src/streamio.cpp`：`FileOpenFactory` / `FileTextFactory` 两个
  匿名-namespace helper + 9 个 icall（置于 `il2cpp::runtime` 内）。
- `src/runtime/include/internal/il2cpp_streamio.h`：9 条声明（green-gate LATENT 门）。
- `src/il2cppc/Emit/MethodMap.IO.cs`：9 组映射臂（`rr=true` +
  `returnTypeName` 供链式解析；FileMode/FileAccess/FileShare 是 enum → `0x11` + `"i"` cast）。

## 验证

| 项 | 结果 |
|---|---|
| `probe-fileopen` difftest | `ok=True`，双 429B，sha `e9e164e74240f5e07d48981a5a7a0255a090a37b43f96c1ac6d4fc9596d0e90f` |
| 变异 A（capability 收窄 `if(false && ...)`）+ B（OpenWrite access 2→3） | RED `firstDiff=122` |
| 变异恢复 | `ok=True`，全局 `MUTANT` 扫描 0，sha 与变异前一致 |
| 回归 16 用例（ioext/streamcase/streamchain/streamdeep2/ioaudit2/4/7/iosymprobe/filestreamcase/streamloud/streamio2/streamwriter/fileops2/fileio2/streamops/streampos/streammem2/filechain/filecopy） | 全 `ok=True` |
| green-gate（probe-fileopen 契约） | PASS（858B） |
| `publicapi_unmapped_gate` | 251→239 closed=12 new=0 / 1720→1732 regressed=0 gained=12，EXIT=0 |
| 基线重生后复跑 gate | 239/1732 closed=0 new=0 regressed=0，EXIT=0 |
| C0 g++ streamio.cpp | 0 错（仅 HEAD 既有 `-Wmissing-field-initializers` 描述符警告） |
| C0 转译器 Debug | 0 警 0 错 |
| `test_timeext` / `test_timezone` | 全 passed |

## 教训

1. **转译器静态调用无 newobj** ⇒ 返回 BCL 对象的静态方法必须由运行时工厂
   自己分配。判据：写 `I(...)` 映射臂前先看该成员在 IL 里是 `call` 还是
   `newobj`（`File.CreateText` 是前者）。
2. **能力标志（CanRead/CanWrite）必须按声明的 FileAccess 派生，不能按后端
   fopen 模式**。`"r+b"` 是实现细节，不是契约；net48 明确按 FileAccess 回答。
3. **oracle 环境脆弱点须登记为范围限制**：net48 在本机对经这些流对象传播过的
   异常，会在进程退出阶段调用 `Exception.ToString()` 失败并中止
   （`EXIT=-532462766`），因此 throw-chain 不能作为逐字节判据。已从探针移除
   异常段并在 green-contracts 注明。
4. **补丁脚本插入位置必须核实命名空间**：首版插到 `} // namespace il2cpp`
   之前（块落在 `il2cpp::runtime` 之外）→ g++ `not declared in this scope`；
   用 `rfind` + 锚 `}} // namespace il2cpp::runtime` 后正确。
