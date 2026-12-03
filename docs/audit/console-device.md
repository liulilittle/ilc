# audit: System.Console device surface（24 条 unmapped）

轮 134。core unmapped 基线 152/1831 → **128/1855**（Console 清零）。

## 1. 契约（net48 逐字节实测）

来源：`.opencode/tmp/c134/f2/f4/f5/f6.cs` 在 net48 下运行，**stdio 双重重定向**
（difftest harness 的真实条件）。

| 成员 | net48 行为 |
|---|---|
| `Clear` / `Beep` / `Title` / 颜色 / `CursorLeft`/`Top` / `WindowWidth`/`Height` / `BufferWidth`/`Height` / `CursorVisible` | **IOException HResult=0x80070006** |
| `get_CursorSize` | IOException 0x80070006 |
| `set_CursorSize(v)` v∈[1,100] | IOException 0x80070006 |
| `set_CursorSize(0)` / `(101)` | **ArgumentOutOfRangeException 0x80131502, ParamName="value"** |
| `SetCursorPosition(-1,0)` | **ArgumentOutOfRangeException 0x80131502, ParamName="left"** |
| `SetCursorPosition(0,-1)` | ArgumentOutOfRangeException, ParamName="top" |
| `SetCursorPosition(0,0)` | IOException 0x80070006 |
| `SetWindowSize(w,h)` w<1 | **ArgumentOutOfRangeException, ParamName="width"**（先于设备调用） |
| `SetWindowSize(w,h)` h<1 | ArgumentOutOfRangeException, ParamName="height" |
| `SetWindowSize(80,25)` | IOException 0x80070006 |
| `SetBufferSize(0,0)` / `(-1,1)` | IOException（**无**托管校验） |
| `SetWindowPosition` / `MoveBufferArea`（6 参 / 9 参） | IOException |
| `get_KeyAvailable` | **InvalidOperationException 0x80131509**（stdin 重定向，先于设备） |
| `get_CapsLock` / `get_NumberLock` | **False**，不抛（不触句柄） |
| `get_LargestWindowWidth` / `get_LargestWindowHeight` | **0**，不抛 |
| `add_CancelKeyPress` / `remove_CancelKeyPress` | 接受并丢弃，不抛 |

IOException 的消息文本是 **Win32 错误 6 的本地化串**（本机 7 个 UTF-16 单元，
`53e5 67c4 65e0 6548 3002 000d 000a`；`FormatMessageW` 实测与 net48 逐字符相同）。

**关键判据**：net48 的 `IOException.HResult` 是**失败的 Win32 调用返回的错误码**
（0x80070006），不是类型默认的 COR_E_IO（0x80131620）。这要求异常载体能携带
显式 HResult，不能只按类型查默认值。

## 2. 改动

### 2.1 异常传输层（本轮新增能力）

- `DotNetException` 增加 `int32_t m_hresult` 与 `hresult()`；新增带 HResult 的
  构造重载（默认 0 = 按类型取默认）。
- `il2cpp_exception_ext.h` / `exceptionext.cpp`：新增
  `il2cpp_throw_io_exception_hresult(message, hresult)`；
  新增 `il2cpp_exception_default_hresult_for_type(fullTypeName)`（把
  `marshalext3.cpp` 既有的 60 条 short-name 表提升为共享入口，按 full name 查表）。
- `stubs.h` / `stubs.cpp`：新增
  `il2cpp_exception_carrier_new_hresult(chain, message, hresult)`；
  原 `il2cpp_exception_carrier_new` 转发到它（hresult=0）。
  载体建表时 `entry->hresult = hresult != 0 ? hresult : 类型默认`。
- `CodeGenerator.cs`：catch 载体的生成从 `carrier_new(...)` 改为
  `carrier_new_hresult(..., __il2cpp_ex.type_name(), __il2cpp_ex.message_text(), __il2cpp_ex.hresult())`。
- `carrier_new` 的消息解码从 `il2cpp_string_new_from_cs`（ASCII-only，≥0x80 字节
  直接丢弃）改为 `il2cpp_string_new_from_utf8`，否则本地化错误文本被截断。

### 2.2 运行时

`il2cpp_console.h` / `console.cpp` 新增 14 个入口：
- `icall_console_device_io_exception()` / `_get_int()` / `_set_int(int32)`
  —— 共用 `ThrowConsoleDeviceIOException()`
- `icall_console_set_cursor_size(int32)` —— 先校验 1..100 再抛
- `icall_console_set_cursor_position(int32,int32)` —— 先校验 left 再 top 再抛
- `icall_console_set_window_size(int32,int32)` —— 先校验 width 再 height 再抛
- `icall_console_set_buffer_size` / `_move_buffer_area` / `_move_buffer_area_char` /
  `_set_window_position` —— 无托管校验，直接抛
- `icall_console_get_key_available()` —— 先查 stdin 重定向（抛
  InvalidOperationException），否则抛 IOException
- `icall_console_get_caps_lock` / `_get_number_lock` /
  `_get_largest_window_width` / `_get_largest_window_height` —— 返回 0
- `icall_console_add_cancel_key_press` / `_remove_cancel_key_press` —— 空实现

`ConsoleDeviceIOExceptionText()` 用 **进程级 static 缓冲**缓存 `FormatMessageW`
的结果：异常传输只保存 message **指针**，栈缓冲会在 catch 处理时悬垂
（实测截断为 2 字节）。

### 2.3 转译器

`MethodMap.Console.cs`：新增 24 条映射（`SetBufferSize` / `SetWindowSize` /
`SetWindowPosition` / `MoveBufferArea` 6 与 9 参 / 8 个 int setter /
`get_CapsLock` / `get_NumberLock` / `get_KeyAvailable` /
`get_LargestWindow*` / `add_`+`remove_CancelKeyPress` / `set_CursorSize` /
`get_CursorSize` / `get_TreatControlCAsInput` / `get_WindowLeft` / `get_WindowTop`）。

**范围界定**：只覆盖 gate 报的 24 条 unmapped。`Clear`/`Beep`/`Title`/颜色/
`CursorLeft`/`CursorTop`/`WindowWidth`/`WindowHeight`/`BufferWidth`/
`BufferHeight`/`CursorVisible` 在 net48 下**不抛**（实测），而本运行时把它们
保持为 LOUD 白名单 —— 这是**已知偏差**，见 §5。

## 3. 关键坑（判据）

1. **异常消息只能传稳定指针**：`DotNetException` 存 `const char*`，栈数组在
   unwind 后悬垂（实测 len:2 / txt 空）。
2. **`IOException.HResult` 是 Win32 错误码**：0x80070006 而非 COR_E_IO。
   必须让抛点显式携带，不能只靠"类型→默认 HResult"查表。
3. **`il2cpp_string_new_from_cs` 丢弃 ≥0x80 的字节**：本地化错误文本必须走
   `il2cpp_string_new_from_utf8`。
4. **`MoveBufferArea` 的静态成员是 9 参**（不是 5 参）：`(int,int,int,int,int,int,
   char,ConsoleColor,ConsoleColor)`。按 `count==5` 分派会落到 null → 转译期
   `not wired in M5`。
5. **命名空间必须与头声明一致**：`marshalext3.cpp` 的定义原本落在匿名命名空间
   （内部链接），链接期 `undefined reference`。

## 4. 证据

- difftest `probe-cons134`：`ok=True`，oracle/runtime 各 **1655B**，sha
  `9d20c1e1fa8bd78751d1b5d6d4bbe184dd75b81ff4b9e164753e466dd5d599b2`，diff=0
- 变异：V1（HResult 改 COR_E_IO）RED 229；V2（KeyAvailable 不查重定向）RED 47；
  V3（CursorSize 范围校验放行）RED 94；恢复 MUT=0 复绿（sha 与上同）
- 单元：`MethodMapTests.ConsoleDevice134` **20/20**；全量 **4304/4304**
- green-gate `-CaseFilter probe-cons134 -SkipEvidence` PASS（producedBytes=3310）；
  green-contracts 行 544
- gate `--wiring .opencode/tmp/wiring26.tsv`：unmapped **128/128** closed=0 new=0；
  resolved **1855/1855** regressed=0 gained=0；EXIT=0
- C0：cmake 构建 `il2cpp_runtime` BUILD=0，`console.cpp` error 0；转译器 Debug/Release 0 警 0 错
- 回归：probe-conv133 / probe-dict132 / probe-ht131 / consoleio / diffio001 /
  conv-obj 全 EXIT=0 `ok=True`

## 5. 已知偏差（记录，未闭合）

net48 在**有控制台**的进程里，`Clear`/`Beep`/`Title`/颜色/`CursorLeft`/`CursorTop`/
`WindowWidth`/`WindowHeight`/`BufferWidth`/`BufferHeight`/`CursorVisible` 的行为
**未验证**（本轮只在 stdio 重定向条件下实测）。本运行时对它们仍是 LOUD 白名单
（转译期跳过并生成抛异常的 stub），即这些成员在**任何**环境下都会抛
NotSupportedException，与本轮实测的重定向契约不同。
这些成员不在 core unmapped 基线内（wiring 记为 `loud`，不是 `unmapped`），
因此基线计数不变。
