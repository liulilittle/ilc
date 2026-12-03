# Console standard-stream surface + SetIn (轮 108/109)

## 范围

`System.Console` 的 7 条 publicapi 行：

| 成员 | 运行时 |
|---|---|
| `OpenStandardInput()` / `(int)` | `icall_console_open_standard_input[_default]` |
| `OpenStandardOutput()` / `(int)` | `icall_console_open_standard_output[_default]` |
| `OpenStandardError()` / `(int)` | `icall_console_open_standard_error[_default]` |
| `SetIn(TextReader)` | `icall_console_set_in` |

基线：unmapped 239→232（closed=7 new=0）/ resolved 1732→1739（gained=7 regressed=0）。

## net48 语义（全部本机实测，非推测）

用 net48 `csc` 直接编译探针（`$env:TEMP\cs48*.cs`）逐点实测：

| 事实 | 实测值 |
|---|---|
| 返回类型 | `System.IO.__ConsoleStream`（BaseType `System.IO.Stream`） |
| 对象身份 | 每次调用新对象（`ReferenceEquals(o, OpenStandardOutput()) == False`） |
| input 能力 | `CanRead=True CanWrite=False CanSeek=False` |
| output 能力 | `CanRead=False CanWrite=True CanSeek=False` |
| error 能力 | `CanRead=False CanWrite=True CanSeek=False` |
| `Length`/`Position`/`Seek`/`Read` | `NotSupportedException` |
| `WriteByte`/`Flush`/`Dispose` | 成功 |
| `(int bufferSize)` 负数 | `ArgumentOutOfRangeException` |
| `SetIn(null)` | `ArgumentNullException` |
| `SetIn(reader)` 后 `Console.In` | `TextReader+SyncTextReader`（**不是**原对象） |
| `SetIn` 后读取 | 读的是传入 reader 的内容（包装器委托内部位置） |

## 实现

- `src/runtime/src/console.cpp`：`StdStreamObject`（header + int32 kind）+ `StdStreamClass`（`"System.IO.__ConsoleStream"`）+ 3 个工厂 + `SetIn` 覆盖；`icall_console_stdstream_*` 一族（能力标志、WriteByte、Write(byte[],int,int)、Flush、Close、NotSupported 载体）。
- `src/runtime/include/internal/il2cpp_console.h`：14 条声明。
- `src/il2cppc/Emit/MethodMap.Console.cs`：6 个 `OpenStandard*` 臂 + `SetIn` 臂 + `TryMapConsoleStdStream`（`System.Console.StdStream` 伪类型分派）。
- `src/il2cppc/Emit/MethodMap.StreamIO.cs`：`receiverType == "System.Console.StdStream"` 前置分派（早于 owner-specific 分支）。
- `src/il2cppc/Ir/StackFold.cs`：重解析条件加 `StdStream`（首遍解析到 `il2cpp::` icall 会跳过重解析）。
- `SetIn` 的读取路径：`icall_console_in_read/_peek/_read_line/_read_to_end` 在存在 override 时委托 `icall_stringreader_*`。

## 关键设计点

1. **每次调用新对象**：net48 不缓存（实测 `ReferenceEquals` False），运行时 `NewStdStream` 每次 `il2cpp_object_new`。
2. **能力按 kind 派生**：与 `FileStream` 同判据（轮 106 教训）——能力跟随声明语义，不跟随后端。
3. **NotSupported 载体按返回宽度拆分**：`Read` 返回 int32、`Seek`/`Length`/`Position` 返回 int64、`SetLength` 返回 void。一个 `void` 载体无法承载 `int64` 返回（生成 `void value not ignored`），故拆 `_l` / `_seek` / `_i` / `_read` / `_set_length`。
4. **必须声明 `ReturnsValue`**：`.NET` 签名有返回值的成员若映射为 void，`var v = o.Length;` 会生成 `DiscardedValueExpr`（M1 发射不支持）。

## 范围限制（文档化，非分歧）

`SetIn` 的**恒等性**不逐字节可比：net48 包一层 `SyncTextReader`（`Console.In != 参数`），本运行时无线程共享 reader，直接存参数。探针断言的是共享**行为**（读取内容/位置推进），恒等性记为常量。

## 验证

| 项 | 结果 |
|---|---|
| `probe-console-std` difftest | `ok=True`，双 781B，sha `7c720c308785bc2806cd3d16a173465489175a3fa451c85cb24939e3ad22b25e` |
| 变异 A（`StdStreamCanRead` 置死） | RED `firstDiff=209` |
| 变异 B（`SetIn` 丢 override） | RED `firstDiff=677` |
| 变异恢复 | GREEN，`MUTANT` 全局扫描 0 |
| 回归 26 用例（console 系 11 + IO/stream 系 13 + filetime/dtkindconv 2） | 全 `ok=True` |
| loud-gate 4 契约 | 全 PASS（仍拒绝） |
| green-gate `probe-console-std` | PASS（1562B） |
| `publicapi_unmapped_gate` | 232/1739 closed=0 new=0 regressed=0 gained=0，EXIT=0 |
| C0 | g++ console.cpp 0 错；转译器 Debug 0 警 0 错 |

## 教训

1. **lambda/辅助函数的参数没有 tracked type**：探针最初把 `s.Length` 放进 `Guard(Stream s, Func<...>)`，转译器无法路由到 StdStream 臂（生成 `icall_stream_get_length`）。必须让接收者是被跟踪的 local（`loc1`）。
2. **`_default` 变体是必需的**：0 参 `OpenStandardInput()` 与 1 参 `(int)` 若共用一个 `int32_t` 形参，0 参调用会生成 `too few arguments`。拆出无参变体。
3. **返回宽度不匹配的编译错误信息指向生成 .cpp 的行号，但文件名显示原 .cs**——排查时须以 `firstDiff`/`error:` 文本为准，不要被文件名误导。
4. **用 PowerShell 脚本做正则替换改 C++ 源码是危险的**：本轮一次 `-replace` 把 `\r\n` 字面量写进文件，破坏了 `StdStreamCanWrite`。改回用 `edit` 工具做精确替换。
