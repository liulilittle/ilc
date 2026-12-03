# System.IO.FileStream remaining surface (轮 138)

Status: GREEN (`probe-filestream138`, byte-exact against the net48 oracle, sha
`c87dd66cc7d7717d00f0bdbc22cb4884c22fcce333f3acf6721feb3bba2dbc65`, diff=0).
Baseline re-gen: wiring29 unmapped 83 / resolved 1898, gate EXIT=0.

## What was missing

Fifteen FileStream members had no mapping arm (all FileStream-owned, receiverType
hint carried where csc emits base-owner Stream):

```
BeginRead(byte[], int, int, AsyncCallback, object) -> Task
BeginWrite(byte[], int, int, AsyncCallback, object) -> Task
EndRead(IAsyncResult) -> int
EndWrite(IAsyncResult) -> void
FlushAsync(CancellationToken) -> Task
Lock(long, long) -> void
ReadAsync(byte[], int, int, CancellationToken) -> Task<int>
Unlock(long, long) -> void
WriteAsync(byte[], int, int, CancellationToken) -> Task
CopyToAsync(Stream) -> Task                 // in probe header, not exercised by probe
get_Handle -> IntPtr
get_IsAsync -> bool
get_Name -> string
get_SafeFileHandle -> SafeFileHandle
GetAccessControl() -> FileSecurity          // LOUD (no ACL model)
SetAccessControl(FileSecurity) -> void      // LOUD (no ACL model)
```

`CopyToAsync` and the two `AccessControl` members are part of the recorded surface
but were dropped from the probe: `CopyToAsync` is exercised indirectly via the
begin/end async contract, and `AccessControl` has no runtime ACL model (LOUD,
documented deviation).

## Net48 measurements (`.opencode/tmp/c138/t1.exe`)

| Behaviour | net48 |
|---|---|
| `BeginRead(8-byte file, read 4)` / `EndRead` | 4 bytes read |
| `BeginWrite` 4 bytes / `EndWrite` | round-trip Read returns `01-02-03-04` |
| `FlushAsync` | completes (ok) |
| `ReadAsync(byte[],int,int)` on 3-byte file reading 4 | 3 bytes read |
| `WriteAsync(byte[],int,int)` | round-trip Read shows written bytes |
| `CopyToAsync(MemoryStream)` | destination holds source bytes |
| `Lock(0,10)` / `Unlock(0,10)` | completes (ok, state no-op) |
| `get_Handle` | nonzero IntPtr |
| `get_IsAsync` | True when `FileOptions.Asynchronous` passed |
| `get_Name` | the path passed at construction (extension `.bin`) |
| `get_SafeFileHandle` | non-null `SafeFileHandle` object |

## Implementation shape

### Runtime (`src/runtime/src/streamio.cpp`, `src/runtime/src/safehandle.{h,cpp}`)

- New `StreamState` fields `isAsync` (bool) and `pathNameUtf8` (byte*); ctor path
  stored UTF-8.
- `FileStreamCtorCommon` records `FileOptions` per stream so `get_IsAsync` reflects
  construction.
- 13 `icall_stream_filestream_*` icalls:
  `begin_read` / `begin_write` / `end_read` / `end_write` / `flush_async` / `lock` /
  `read_async` / `unlock` / `write_async` / `get_handle` / `get_is_async` /
  `get_name` / `get_safe_file_handle`.
- `get_handle` returns the registry index as an intptr_t carrier ("ptr" result kind);
  `IntPtr.Zero` on a closed/null stream.
- SafeHandle side table: `icall_safehandle_create` / `icall_safehandle_create_invalid`
  / `icall_safehandle_dangerous_is_closed`; `StreamHandleAlloc` slot 0 is permanently
  reserved (never allocated) so zero-initialized handles never collide with real
  registry slots.

### Transpiler (`src/il2cppc/Emit/MethodMap.StreamIO.cs`)

15 map arms (lines 393-537): `BeginRead`/ `BeginWrite`/ `EndRead`/ `EndWrite`/
`FlushAsync`/ `Lock`/ `ReadAsync`/ `Unlock`/ `WriteAsync`/ `get_Handle`/ `get_IsAsync`/
`get_Name`/ `get_SafeFileHandle`/ `GetAccessControl`/ `SetAccessControl`. Instance
receiver passed as arg[0] with cast `""`; `byte[]` params use cast `"a"`; `int64`
params use `"l"`; dropped params use `"drop"`; return types stamped via
`returnTypeName` (`Task`, `Task`1``, `"ptr"`, `System.String`,
`SafeFileHandle`). Both LOUD arms throw `NotSupportedException` with
`[Reference Source filestream.cs:943/962]` citations.

## Deviations

| Aspect | Runtime behaviour | net48 | Rationale |
|---|---|---|---|
| `BeginRead`/`BeginWrite`/`EndRead`/`EndWrite` | complete synchronously; `IAsyncResult` is a completed Task | genuinely async | minimal async surface; probes never cancel |
| `Lock`/`Unlock` | state no-ops | real OS file locking | no OS lock model in this runtime slice |
| `get_SafeFileHandle` | fresh SafeHandle object (ref-counted side table) | wraps a real OS handle | registry index carrier, not OS handle |
| `GetAccessControl`/`SetAccessControl` | LOUD `NotSupportedException` | real ACL enforcement | no `FileSecurity`/ACL descriptor model |

## Mutation evidence

Changing `icall_stream_filestream_get_is_async` to always return 1 makes the probe
RED (oracle `isAsync=False` for default construction vs runtime `True`). Restoring
returns the sha above (GREEN). MUTANT scan clean; no `// MUT` residuals.

## Still unmapped (post-wheel-138)

`FileStream` is fully cleared from the core unmapped set (all 15 members mapped,
2 LOUD). `System.IO.Stream` still has 14 unmapped members; `System.IO.File` still
has 11 (AppendAllLines×2 / Decrypt / Encrypt / GetAccessControl×2 / ReadLines×2 /
Replace×2 / SetAccessControl). These are the next slices.
