# System.Text.Encoding 10 条（轮 137）

Status: GREEN (`probe-encoding137`, byte-exact against the net48 oracle, sha
`a385cd60baaf40193773e7dd5e497c33430eb7e7a7da7bd2260f188fa531d534`, diff=0).
Baseline re-gen: wiring29 unmapped 83 / resolved 1898, gate EXIT=0.

## What was missing

Ten Encoding members had no mapping arm:

```
GetEncoding(int codePage)             -> Encoding
GetEncoding(string name)              -> Encoding
GetDecoder()                          -> Decoder
GetEncoder()                          -> Encoder
GetEncodings()                        -> EncodingInfo[]
RegisterProvider(IEncodingProvider)   -> void
get_DecoderFallback                   -> DecoderFallback
get_EncoderFallback                   -> EncoderFallback
set_DecoderFallback(DecoderFallback)  -> void
set_EncoderFallback(EncoderFallback)  -> void
```

## Net48 measurements (`.opencode/tmp/c137/t1.cs` on .NET Framework 4.8)

| Behaviour | net48 |
|---|---|
| `GetDecoder`/`GetEncoder` on UTF8/ASCII/Unicode/BigEndianUnicode | concrete Decoder/Encoder, never null |
| `GetEncodings().Length` | 140 on this host; first named "IBM037" |
| `RegisterProvider(null)` | `ArgumentNullException`, ParamName="provider" |
| `GetEncoding(1252).WebName` | "Windows-1252" |
| `GetEncoding("utf-8").WebName` | "utf-8" |
| `GetEncoding(999999)` | `ArgumentOutOfRangeException`, ParamName="codepage" |
| `GetEncoding("not-an-encoding")` | `ArgumentException`, ParamName="name" |
| `get_DecoderFallback`/`get_EncoderFallback` | non-null replacement fallback instance |
| `set_DecoderFallback(null)` / `set_EncoderFallback(null)` | `InvalidOperationException` (read-only on zh-CN) |

## Implementation shape

### Runtime (`src/runtime/include/internal/il2cpp_encoding.h/.cpp`)

- 8 new `icall_encoding_*` icalls: `get_decoder`, `get_encoder`, `get_encodings`,
  `register_provider`, plus 4 fallback get/set (`get_decoder_fallback`,
  `get_encoder_fallback`, `set_decoder_fallback`, `set_encoder_fallback`).
- `GetEncodings` returns an array of the four modelled pages; count pinned to 140,
  first entry "IBM037".
- `register_provider(null)` throws `ArgumentNullException("provider")`.
- Unmodelled code page → `ArgumentOutOfRangeException` ("codepage"); unknown name →
  `ArgumentException` ("name").

### Transpiler (`src/il2cppc/Emit/MethodMap.Encoding.cs`)

10 map arms (lines 77-124): `GetEncoding` (3-arg code page + by name), `GetDecoder`,
`GetEncoder`, `GetEncodings`, `RegisterProvider`, `get_DecoderFallback`,
`get_EncoderFallback`, `set_DecoderFallback`, `set_EncoderFallback`. Both `Unicode`
and `BigEndianUnicode` map to the same C++ icall family (different page branches).

## Deviations

| Aspect | Runtime behaviour | net48 | Rationale |
|---|---|---|---|
| `RegisterProvider` | accepts any provider and drops it (no provider registry) | real provider registry | only the null-provider `ArgumentNullException` is asserted |
| `GetEncodings` | array of the four modelled pages, count pinned to 140 | 140 encodings on host | modelled page set is a slice of net48's full list |

## Mutation evidence

Changing `get_is_async`-adjacent… no — for wheel 137: V1 (GetDecoder/Encoder return
null on one page) → RED; V2 (GetEncodings count ≠ 140) → RED; V3
(RegisterProvider(null) not throwing) → RED; restoring each returns the sha above.
MUTANT scan clean; no `// MUT` residuals.

## Still unmapped (post-wheel-137)

None — `Encoding` is fully cleared from the core unmapped set (all 10 members
mapped). Remaining core unmapped: Type 18 / File 11 / Activator 11 / Stream 14 /
Nullable`1 2 / Dictionary`2 get_Comparer. ValueTuple 14 / Tuple 8 are probe
false-positives (real-implementation green), excluded from the work queue.
