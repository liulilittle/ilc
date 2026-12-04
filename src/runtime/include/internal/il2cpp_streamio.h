#pragma once
//------------------------------------------------------------------------------
// il2cpp_streamio.h -- System.IO stream OBJECT model (the class descriptors +
// object-typed icall surface for FileStream / StreamReader / StreamWriter /
// MemoryStream). See streamio.h for the underlying HANDLE layer (the
// StreamState factories and raw handle functions this layer delegates to).
//
// OBJECT MODEL (the System_WeakReference_class / System_StringReader_class
// precedent -- the transpiler emits il2cpp_object_new(&System_IO_*_class) for
// newobj/isinst/castclass on these BCL types):
//
//   * Four GLOBAL-scope runtime descriptors -- System_IO_FileStream_class /
//     System_IO_StreamReader_class / System_IO_StreamWriter_class /
//     System_IO_MemoryStream_class -- all over the SAME C++ layout:
//
//         struct Il2CppStreamObject { Il2CppObject obj; int32_t handle; }
//
//     object header + an int32 HANDLE. There are NO GC reference fields
//     (refFieldBitmap 0), so the objects move freely under the Gen0
//     compaction (gc.cpp Phase A) -- the handle is copied verbatim and stays
//     valid, exactly like the gcext weak-target handle.
//   * The handle indexes the stream HANDLE REGISTRY (a static C++ array of
//     StreamState* -- NON-MOVING memory owned by streamio.cpp, the same
//     contract as the gcext weak-target table). The registry IS the
//     object -> FILE* mapping: every object icall reads the receiver's
//     int32 handle and looks up the backend state (StreamStateOf).
//   * StreamReader / StreamWriter SHARE the wrapped stream's backend state
//     (net48 ownership: a wrapper takes over the wrapped stream -- closing
//     the wrapper closes the underlying file). StreamState refCounts its
//     live handles: close closes the underlying FILE* once and frees the
//     state when the LAST handle closes (idempotent, no double-fclose).
//   * Handle lifetime: allocated by a ctor icall, released by Close. A
//     fresh object's ZERO-INITIALIZED handle is overwritten by the ctor --
//     never released as a stale index (the WeakReference ctor precedent:
//     handle == 0 is also the first valid index once the registry arms).
//   * After Close the OBJECT-layer instance calls throw the net48
//     ObjectDisposedException-equivalent (invalid-operation, "Cannot access a
//     closed Stream.") -- the net48 parity adopted in the F4 batch
//     (2026-10-05), with the documented exceptions that stay SILENT on a
//     closed receiver: CanRead/CanWrite/CanSeek (0), Close (idempotent),
//     MemoryStream.Flush / BinaryWriter.Flush (no-op), and
//     MemoryStream.ToArray (returns the RETAINED data -- net48 oracle). The
//     handle layer below (il2cpp_stream_*) keeps its documented -1/nullptr/0
//     conventions; stringrw.h follows the same object-layer throw contract.
//   * Ctor failures THROW (net48 semantics): null path -> ArgumentNullException,
//     invalid FileMode/FileAccess -> ArgumentException, unopenable file ->
//     FileNotFoundException; a null receiver -> NullReferenceException.
//------------------------------------------------------------------------------

#include "il2cpp_array.h"     // Il2CppArray (byte[] Read/Write icalls)
#include "decimal.h"            // Il2CppDecimal (binary decimal protocol)
#include "il2cpp_object.h"    // Il2CppObject
#include "il2cpp_metadata.h"  // Il2CppClass descriptor type; System_Object_class
#include "il2cpp_com.h"       // stage 12/13: the COM icalls (CreateStreamOnHGlobal / BSTR bridge) the generated code calls

#include <cstdint>

// System.IO stream runtime descriptors (GLOBAL scope -- the transpiler emits
// &System_IO_*_class for newobj/isinst/castclass; defined in streamio.cpp,
// registered lazily through il2cpp_stream_register_classes()).
extern il2cpp::Il2CppClass System_IO_FileStream_class;
extern il2cpp::Il2CppClass System_IO_StreamReader_class;
extern il2cpp::Il2CppClass System_IO_StreamWriter_class;
extern il2cpp::Il2CppClass System_IO_MemoryStream_class;

// System.IO.BinaryReader / BinaryWriter runtime descriptors (the binrw-b23
// object closure -- the C56 protocol over a WRAPPED stream). Same layout
// contract as the four stream classes: the shared Il2CppStreamObject shape
// (object header + int32 handle into the streamio handle registry). The
// descriptor allocates through the transpiler's newobj fallback
// (il2cpp_object_new(&System_IO_BinaryReader_class)) and registers through
// il2cpp_stream_register_classes() (the wrapper ctors call it).
extern il2cpp::Il2CppClass System_IO_BinaryReader_class;
extern il2cpp::Il2CppClass System_IO_BinaryWriter_class;

namespace il2cpp {

// Managed System.IO stream layout (shared by all four stream classes): object
// header + an int32 handle into the streamio handle registry. The handle is
// -1 after Close (no live handle); the registry entry lives in non-moving
// memory so the object's compaction copies never invalidate it.
//
// Slot 2 (offset 16) is the BinaryReader/BinaryWriter WRAPPED stream (a GC
// reference -- refFieldBitmap bit 2): net48 exposes it through get_BaseStream.
// The other four classes leave it null (zero-initialized by the allocator).
struct Il2CppStreamObject
{
    Il2CppObject obj;       // object header (klass pointer, offset 0)
    int32_t handle;         // registry index (offset 8)
    Il2CppObject* baseStream; // slot 2: wrapped stream (BinaryReader/Writer only, GC ref)
};

// Register the four System_IO_*_class descriptors (idempotent --
// il2cpp_class_register dedupes by pointer). Call before any newobj /
// isinst / castclass that may target a stream type.
void il2cpp_stream_register_classes();

} // namespace il2cpp

namespace il2cpp { namespace runtime {

// A read-only MemoryStream object seeded with a COPY of 'data' (position 0,
// length = len). Used by Assembly.GetManifestResourceStream -- the e2e
// contract is `Stream s = ...; s.Read(buf, 0, n)` (a raw byte[] receiver
// would not be a stream object). The handle registry keeps the state alive.
Il2CppObject* il2cpp_stream_memory_from_bytes(const uint8_t* data, int32_t len);

//------------------------------------------------------------------------------
// COM stream bridge (stage 12 -- Marshal.CreateStreamOnHGlobal, the com.cpp
// consumer). A ComStream object is a streamio handle-registry state of kind
// kCom whose read/write/position/length/seek/set_length delegate to the
// wrapped native IStream through the ABI-safe icalls (il2cpp_com.h). The
// object is NOT an RCW (IsComObject false) and is never transpiler-emitted
// (the RcwClass precedent -- a runtime-only descriptor).
//------------------------------------------------------------------------------

// Wrap a native IStream* (an OWNED reference -- the runtime holds it) behind
// a ComStream stream object. 'deleteOnRelease' records CreateStreamOnHGlobal's
// fDeleteOnRelease flag; closing the stream releases the IStream reference
// (the HGLOBAL lifetime is the native stream's own -- Release frees it only
// when fDeleteOnRelease was set). Windows: full implementation. Non-Windows:
// returns nullptr (the runtime's create icall throws NotSupportedException
// before ever calling this).
Il2CppObject* il2cpp_stream_com_create(intptr_t iStream, int32_t deleteOnRelease);

// The wrapped IStream* of a ComStream object (as the intptr carrier), or 0
// when 'stream' is not a live COM stream (null, a different stream class, or
// a closed ComStream).
intptr_t il2cpp_stream_com_get_iunknown(Il2CppObject* stream);

//------------------------------------------------------------------------------
// Object ctors (each arms the receiver's handle; failures throw the M3
// exception carrier, matching net48's throwing ctors).
//------------------------------------------------------------------------------

// FileStream(string path, FileMode fileMode, FileAccess fileAccess): opens
// 'path' with the .NET FileMode (1..6) / FileAccess (1..3) constants
// translated to the runtime mode (0..4, see streamio.h). Null path ->
// ArgumentNullException; invalid mode/access -> ArgumentException; an
// incompatible FileMode/FileAccess combination (FileMode.Create/CreateNew/
// Truncate without Write, or FileMode.Append with anything but Write -- net48
// matrix) -> ArgumentException; an unopenable target (missing file in read
// mode, missing directory in write mode, ...) -> FileNotFoundException. Null
// receiver -> NullReferenceException.
void icall_stream_file_ctor(Il2CppObject* self, Il2CppObject* path,
                            int32_t fileMode, int32_t fileAccess);

// FileStream(string path, FileMode fileMode): the 2-arg net48 ctor. The
// access default is the net48 rule -- FileMode.Append -> FileAccess.Write,
// every other mode -> FileAccess.ReadWrite (FileShare.Read is not modeled,
// same as the 3-arg ctor). Errors as icall_stream_file_ctor.
void icall_stream_file_ctor2(Il2CppObject* self, Il2CppObject* path,
                             int32_t fileMode);

// MemoryStream(): an in-memory read-write stream (malloc-backed buffer).
// Null receiver -> NullReferenceException.
void icall_stream_memory_ctor(Il2CppObject* self);

// P2 IO-symmetry (2026-09-19): the MemoryStream 1-arg ctors.
//   MemoryStream(byte[] buffer): ADOPTS the caller's array (no copy; fixed
//   size, non-exposable, writes visible through the array). MemoryStream(int
//   capacity): empty stream with that initial buffer capacity (length 0,
//   growable, exposable).
// io2 B1 (2026-10-24): the rest of the net48 ctor family -- the (byte[],
// bool writable), (byte[], int index, int count) window and its bool/publicly
// Visible forms. All array-seeded ctors are fixed-size (non-expandable) and
// non-exposable unless publiclyVisible=true.
void icall_stream_memory_ctor_data(Il2CppObject* self, Il2CppArray* data);
void icall_stream_memory_ctor_capacity(Il2CppObject* self, int32_t capacity);
void icall_stream_memory_ctor_data_writable(Il2CppObject* self, Il2CppArray* data,
                                            int32_t writable);
void icall_stream_memory_ctor_window(Il2CppObject* self, Il2CppArray* data,
                                     int32_t index, int32_t count);
void icall_stream_memory_ctor_window_writable(Il2CppObject* self, Il2CppArray* data,
                                              int32_t index, int32_t count, int32_t writable);
void icall_stream_memory_ctor_window_writable_public(Il2CppObject* self, Il2CppArray* data,
                                                     int32_t index, int32_t count,
                                                     int32_t writable, int32_t publiclyVisible);

// StreamReader(Stream stream): wraps an EXISTING stream object -- the reader
// SHARES its backend state (refCounted; net48 ownership: closing the reader
// closes the shared file). Null stream -> ArgumentNullException; a
// non-FileStream/MemoryStream receiver -> ArgumentException. Null receiver ->
// NullReferenceException.
void icall_stream_reader_ctor(Il2CppObject* self, Il2CppObject* stream);

// P2 IO-symmetry (2026-09-19): StreamReader(string path) -- opens the file
// read-only ("rb") and runs the same 3-byte BOM detection as the (Stream) ctor.
void icall_stream_reader_path_ctor(Il2CppObject* self, Il2CppObject* path);

// impl-io2: the StreamReader(Stream stream, Encoding encoding[, bool
// detectEncodingFromByteOrderMarks[, int bufferSize[, bool leaveOpen]]]) ctor
// family (Reference Source streamreader.cs:141-174). The runtime selects the
// text encoding from the managed Encoding object's code page (UTF-8/UTF-16LE/
// UTF-16BE; ASCII maps to the UTF-8 reader) and runs the BOM detection when
// detectEncodingFromByteOrderMarks is set. Null stream/encoding ->
// ArgumentNullException; bufferSize <= 0 -> ArgumentOutOfRangeException; a
// non-wrappable stream -> ArgumentException; leaveOpen is dropped (the runtime
// always shares the wrapped state).
void icall_stream_reader_encoding_ctor(Il2CppObject* self, Il2CppObject* stream,
                                       Il2CppObject* encoding,
                                       bool detectEncodingFromByteOrderMarks,
                                       int32_t bufferSize, bool leaveOpen);

// StreamReader(string path, Encoding encoding[, bool[, int[, bool]]]): the
// same explicit-encoding selection over a freshly opened read-only file
// ("rb"). Errors as icall_stream_reader_encoding_ctor (a missing file ->
// FileNotFoundException).
void icall_stream_reader_path_encoding_ctor(Il2CppObject* self, Il2CppObject* path,
                                            Il2CppObject* encoding,
                                            bool detectEncodingFromByteOrderMarks,
                                            int32_t bufferSize, bool leaveOpen);

// StreamWriter(Stream stream): wraps an EXISTING stream object -- the writer
// SHARES its backend state (refCounted; net48 ownership: closing the writer
// closes the shared file). Errors as icall_stream_reader_ctor.
void icall_stream_writer_ctor(Il2CppObject* self, Il2CppObject* stream);

// binrw3/StreamIO: StreamWriter(Stream stream, Encoding encoding) -- wrap an
// EXISTING stream and select the text encoder from the managed encoding object
// (the same page/emitBom mapping as the path encoding ctor). The wrapped
// stream's backend state is shared (refCounted close). Errors as
// icall_stream_reader_ctor.
void icall_stream_writer_encoding_ctor(Il2CppObject* self, Il2CppObject* stream,
                                       Il2CppObject* encoding);

// StreamWriter(Stream stream, Encoding encoding, int bufferSize, bool leaveOpen):
// identical byte output; net48 validates bufferSize > 0
// (ArgumentOutOfRangeException otherwise) and leaveOpen only suppresses the
// close-on-dispose ownership transfer (this runtime always shares the state).
void icall_stream_writer_encoding_ctor4(Il2CppObject* self, Il2CppObject* stream,
                                        Il2CppObject* encoding, int32_t bufferSize,
                                        bool leaveOpen);

// StreamWriter(string path): opens 'path' with FileMode.Create + FileAccess.Write
// (runtime "wb" mode 1 -- create/truncate) and stores the handle on the writer
// object. Null path -> ArgumentNullException; unopenable target ->
// FileNotFoundException. Null receiver -> NullReferenceException. net48: the
// single-arg string-path writer ctor (streamops e2e `new StreamWriter(file)`).
void icall_stream_writer_path_ctor(Il2CppObject* self, Il2CppObject* path);

// P2(5) IO-symmetry (2026-09-19): StreamWriter(string path, bool append) --
// append=false is FileMode.Create (truncate), append=true is FileMode.Append;
// the text encoder is UTF-8 (no preamble).
void icall_stream_writer_path_append_ctor(Il2CppObject* self, Il2CppObject* path,
                                          int32_t append);

// StreamWriter(string path, bool append, Encoding encoding): the same open
// modes plus the text encoder selected by the managed encoding object's
// runtime class (UTF-8 / UTF-16LE / ASCII). A UTF-16 buffer preamble is
// written before the first text write when the target starts empty -- the
// net48 StreamWriter preamble rule.
void icall_stream_writer_path_encoding_ctor(Il2CppObject* self, Il2CppObject* path,
                                            int32_t append, Il2CppObject* encoding);

// StreamWriter(string path, bool append, Encoding encoding, int bufferSize):
// identical byte output; net48 validates bufferSize > 0
// (ArgumentOutOfRangeException otherwise) and otherwise the size only affects
// the internal buffer, never the written bytes.
void icall_stream_writer_path_encoding_ctor4(Il2CppObject* self, Il2CppObject* path,
                                             int32_t append, Il2CppObject* encoding,
                                             int32_t bufferSize);

//------------------------------------------------------------------------------
// Object instance members (the receiver is Il2CppObject* self; the backend
// state is resolved through the handle registry). Result conventions mirror
// the handle layer (streamio.h): read/write return byte counts or -1,
// positions/lengths return values or -1, status functions return 0/non-zero,
// booleans return 1/0, string/array returns are nullptr on failure. CLOSED
// receivers throw ObjectDisposedException (invalid-operation) instead of the
// M3 silent return -- the F4 net48-parity contract, with the documented
// silent exceptions (CanRead/CanWrite/CanSeek, Close, MemoryStream/
// BinaryWriter Flush, MemoryStream.ToArray). Null receiver -> NRE first.
//------------------------------------------------------------------------------

// Stream.Read(byte[] buffer, int offset, int count): reads up to 'count'
// bytes into the array at 'offset'. Returns bytes read (0 at end-of-stream;
// -1 for a read-capability violation). Null buffer -> ArgumentNullException;
// an invalid (offset, count) range -> ArgumentOutOfRangeException; a read on
// a write-only stream -> NotSupportedException; a read on a CLOSED stream ->
// ObjectDisposedException (invalid-operation, net48). Null receiver ->
// NullReferenceException.
int32_t icall_stream_read_bytes(Il2CppObject* self, Il2CppArray* buffer,
                                int32_t offset, int32_t count);

// Stream.Write(byte[] buffer, int offset, int count): writes 'count' bytes
// from the array at 'offset'. Null buffer / invalid range / write on a
// read-only stream as icall_stream_read_bytes (NotSupportedException).
void icall_stream_write_bytes(Il2CppObject* self, Il2CppArray* buffer,
                              int32_t offset, int32_t count);

// Stream.Flush(): pushes buffered file data to the OS (a no-op for memory
// streams). 0 on success. CLOSED receiver: MemoryStream.Flush and
// BinaryWriter.Flush are NO-OPS returning 0 (net48 oracle ok); StreamWriter.
// Flush and FileStream.Flush THROW ObjectDisposedException (net48 oracle EX).
int32_t icall_stream_flush(Il2CppObject* self);

// Stream.Close(): closes the underlying file/buffer and releases the handle
// (the object's handle becomes -1). IDEMPOTENT: a second Close is a no-op
// returning 0. On a shared (wrapped) state it closes the file once and frees
// the state when the last handle closes. 0 on success.
int32_t icall_stream_close(Il2CppObject* self);

// Stream.Position / Stream.Length: the current byte offset / stream size in
// bytes; -1 on a backend error. A CLOSED receiver throws
// ObjectDisposedException (net48); set_Position with a NEGATIVE value throws
// ArgumentOutOfRangeException (net48 -- argument validation, checked before
// the closed-receiver throw).
int64_t icall_stream_get_position(Il2CppObject* self);
int32_t icall_stream_set_position(Il2CppObject* self, int64_t position);
int64_t icall_stream_get_length(Il2CppObject* self);

// Stream.CanRead / Stream.CanWrite: 1/0 (0 on a closed receiver).
int32_t icall_stream_get_can_read(Il2CppObject* self);
int32_t icall_stream_get_can_write(Il2CppObject* self);

// Stream.CanSeek: 1 for memory streams and every file-stream mode (net48
// probe: an append-mode FileStream still reports CanSeek=true -- only write
// placement differs), 0 for closed receivers.
int32_t icall_stream_get_can_seek(Il2CppObject* self);

// Stream.Seek(long offset, SeekOrigin origin): moves to 'offset' relative to
// 'origin' (0=Begin, 1=Current, 2=End) and returns the NEW position.
// An invalid origin -> ArgumentException; a seek before the beginning of the
// stream -> IOException (net48); a non-seekable stream ->
// NotSupportedException; a CLOSED receiver -> ObjectDisposedException (net48).
// Null receiver -> NullReferenceException.
int64_t icall_stream_seek(Il2CppObject* self, int64_t offset, int32_t origin);

// Stream.SetLength(long value): truncates or extends the stream to 'value'
// bytes (extensions are zero-filled; a position past the new end clamps
// back). A NEGATIVE value -> ArgumentOutOfRangeException (argument
// validation); a non-seekable stream -> NotSupportedException; a CLOSED
// receiver -> ObjectDisposedException (net48). Null receiver ->
// NullReferenceException.
void icall_stream_set_length(Il2CppObject* self, int64_t value);

// Stream.ReadByte(): the next byte as an int (0..255), or -1 at end-of-stream
// (clean EOF, NOT an exception -- net48). A read on a write-only stream ->
// NotSupportedException; a read on a CLOSED stream -> ObjectDisposedException
// (net48). Null receiver -> NullReferenceException.
int32_t icall_stream_read_byte(Il2CppObject* self);

// TextReader.Read() (net48): consume the next UTF-16 unit of the reader's
// selected encoding (UTF-8 scalars decoded per Utf8ToCs; UTF-16 encodings are
// exact 2-byte units; astral scalars split across two calls via the reader
// stash). Returns -1 at end-of-stream (clean EOF, net48). A read on a
// write-only stream -> NotSupportedException; a read on a CLOSED stream ->
// ObjectDisposedException (net48). Null receiver -> NullReferenceException.
int32_t icall_stream_read_char(Il2CppObject* self);

// StreamReader.Peek() (net48): the next UTF-16 unit WITHOUT consuming it
// (repeated peeks repeat the unit; -1 at end-of-stream). The reader's pending
// pushback ring (BOM/CRLF lookahead) replays through the peek. A read on a
// write-only stream -> NotSupportedException; a CLOSED reader ->
// ObjectDisposedException (net48 oracle sr_peek_after_close=EX).
int32_t icall_stream_peek(Il2CppObject* self);

// StreamReader.EndOfStream (net48): true iff the reader is past the last
// data unit. null receiver -> NullReferenceException; un-ctor'd -> false.
int32_t icall_stream_get_end_of_stream(Il2CppObject* self);

// MemoryStream.Capacity (net48): the memory backend's buffer allocation size
// (int32). A CLOSED receiver throws ObjectDisposedException (net48 oracle
// ms_capacity_after_close=EX); a non-memory receiver reports 0. Null receiver
// -> NullReferenceException.
int32_t icall_stream_memory_get_capacity(Il2CppObject* self);

// MemoryStream.Capacity setter (net48): resize the internal buffer. A value
// below Length -> ArgumentOutOfRangeException; a non-expandable (array-seeded /
// window) stream -> NotSupportedException; a negative value ->
// ArgumentOutOfRangeException. A closed receiver -> ObjectDisposedException.
void icall_stream_memory_set_capacity(Il2CppObject* self, int32_t value);

// MemoryStream.GetBuffer(): the underlying buffer as a managed byte[]. Only
// legal when the stream was created with publiclyVisible=true (the bufferless
// ctors are exposable); otherwise UnauthorizedAccessException. An adopted
// (array-seeded) stream returns the WHOLE caller array (net48). A closed
// receiver -> ObjectDisposedException.
Il2CppArray* icall_stream_memory_get_buffer(Il2CppObject* self);

// Stream.CopyTo(Stream destination[, int bufferSize]): copy from the current
// position to the end. bufferSize <= 0 -> ArgumentOutOfRangeException; null
// destination -> ArgumentNullException; a non-writable destination ->
// NotSupportedException. A closed receiver -> ObjectDisposedException.
void icall_stream_copy_to(Il2CppObject* self, Il2CppObject* destination, int32_t bufferSize);

// Stream.WriteByte(byte value): writes the single byte at the current
// position (extending the stream when past the end). A write on a read-only
// stream -> NotSupportedException; a write on a CLOSED stream ->
// ObjectDisposedException (net48). Null receiver -> NullReferenceException.
void icall_stream_write_byte(Il2CppObject* self, int32_t value);

// StreamReader.ReadLine(): the next line as a managed string with the
// terminator stripped (CRLF / LF; UTF-8 decoded). nullptr at end-of-stream;
// an empty line returns an empty string; a CLOSED reader ->
// ObjectDisposedException (net48).
Il2CppObject* icall_stream_read_line(Il2CppObject* self);

// StreamReader.ReadToEnd(): the remainder from the current position to EOF as
// one UTF-8 managed string ("" at end-of-stream, NOT null -- net48). nullptr
// for a read-capability violation; a CLOSED reader ->
// ObjectDisposedException (net48).
Il2CppObject* icall_stream_read_to_end(Il2CppObject* self);

// StreamWriter.WriteLine(string): writes the line as UTF-8 followed by CRLF.
// 0 on success, non-zero on failure (capability violation / short write); a
// CLOSED writer -> ObjectDisposedException (net48).
int32_t icall_stream_write_line(Il2CppObject* self, Il2CppObject* line);

// TextWriter/StreamWriter.Write(string): writes the text as UTF-8 WITHOUT
// the line terminator (net48 TextWriter.Write). A null string emits nothing.
// 0 on success; a CLOSED writer -> ObjectDisposedException (net48).
int32_t icall_stream_write_text(Il2CppObject* self, Il2CppObject* text);

//------------------------------------------------------------------------------
// TextWriter/StreamWriter value surface (net48 TextWriter.Write/WriteLine).
//
// Each value overload renders the value's net48 ToString text (the same
// formatter the Console/StringWriter surface uses) and writes it through the
// writer's selected encoding; the WriteLine forms append the CRLF terminator.
// The char[] / char[]-range forms build a managed string from the UTF-16
// array slice; the composite forms expand through String.Format (the single
// composite-format authority) before the write.
//
// Result conventions mirror icall_stream_write_{line,text}: 0 on success,
// -1 for a closed receiver (ObjectDisposedException, net48). Null receiver ->
// NullReferenceException.
//------------------------------------------------------------------------------
int32_t icall_stream_write_line_default(Il2CppObject* self);
int32_t icall_stream_write_line_c(Il2CppObject* self, int32_t value);
int32_t icall_stream_write_line_cs(Il2CppObject* self, Il2CppArray* chars);
int32_t icall_stream_write_line_cs_range(Il2CppObject* self, Il2CppArray* chars,
                                         int32_t index, int32_t count);
int32_t icall_stream_write_line_b(Il2CppObject* self, int32_t value);
int32_t icall_stream_write_line_i(Il2CppObject* self, int32_t value);
int32_t icall_stream_write_line_u4(Il2CppObject* self, uint32_t value);
int32_t icall_stream_write_line_l(Il2CppObject* self, int64_t value);
int32_t icall_stream_write_line_u8(Il2CppObject* self, uint64_t value);
int32_t icall_stream_write_line_d(Il2CppObject* self, double value);
int32_t icall_stream_write_line_f(Il2CppObject* self, double value);
int32_t icall_stream_write_line_dec(Il2CppObject* self, const Il2CppDecimal* value);
int32_t icall_stream_write_line_o(Il2CppObject* self, Il2CppObject* value);
int32_t icall_stream_write_line_fmt1(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0);
int32_t icall_stream_write_line_fmt2(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1);
int32_t icall_stream_write_line_fmt3(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1, Il2CppObject* arg2);
int32_t icall_stream_write_line_fmt_array(Il2CppObject* self, Il2CppObject* format, Il2CppArray* args);

int32_t icall_stream_write_value_c(Il2CppObject* self, int32_t value);
int32_t icall_stream_write_value_cs(Il2CppObject* self, Il2CppArray* chars);
int32_t icall_stream_write_value_cs_range(Il2CppObject* self, Il2CppArray* chars,
                                          int32_t index, int32_t count);
int32_t icall_stream_write_value_b(Il2CppObject* self, int32_t value);
int32_t icall_stream_write_value_i(Il2CppObject* self, int32_t value);
int32_t icall_stream_write_value_u4(Il2CppObject* self, uint32_t value);
int32_t icall_stream_write_value_l(Il2CppObject* self, int64_t value);
int32_t icall_stream_write_value_u8(Il2CppObject* self, uint64_t value);
int32_t icall_stream_write_value_d(Il2CppObject* self, double value);
int32_t icall_stream_write_value_f(Il2CppObject* self, double value);
int32_t icall_stream_write_value_dec(Il2CppObject* self, const Il2CppDecimal* value);
int32_t icall_stream_write_value_o(Il2CppObject* self, Il2CppObject* value);
int32_t icall_stream_write_value_fmt1(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0);
int32_t icall_stream_write_value_fmt2(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1);
int32_t icall_stream_write_value_fmt3(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1, Il2CppObject* arg2);
int32_t icall_stream_write_value_fmt_array(Il2CppObject* self, Il2CppObject* format, Il2CppArray* args);

// MemoryStream.ToArray(): a managed byte[] COPY of the stream content (bytes
// written so far, regardless of the current position). WORKS on a closed
// stream -- the data is retained (net48 oracle 0xDEAD / 0x07000000); nullptr
// for a non-memory receiver.
Il2CppArray* icall_stream_memory_to_array(Il2CppObject* self);

//------------------------------------------------------------------------------
// Timeout surface (System.IO.Stream). FileStream and MemoryStream never
// support timeouts: CanTimeout is always false, and the ReadTimeout /
// WriteTimeout accessors (get AND set) throw InvalidOperationException
// ("Timeouts are not supported on this stream.") -- net48 behavior. A null
// receiver -> NullReferenceException (before the throw).
//------------------------------------------------------------------------------
int32_t icall_stream_get_can_timeout(Il2CppObject* self);
int32_t icall_stream_get_read_timeout(Il2CppObject* self);
int32_t icall_stream_set_read_timeout(Il2CppObject* self, int32_t value);
int32_t icall_stream_get_write_timeout(Il2CppObject* self);
int32_t icall_stream_set_write_timeout(Il2CppObject* self, int32_t value);

//------------------------------------------------------------------------------
// FileStream-only surface (the Stream base members -- Flush/Close/Position/
// Length/CanRead/CanWrite/CanSeek/Seek/SetLength/ReadByte/Read/Write/WriteByte
// -- are declared above in the shared Stream section).
//------------------------------------------------------------------------------

// FileStream.BeginRead(byte[], int, int, AsyncCallback, object): begins an
// asynchronous read. The minimal async surface completes synchronously and
// returns a COMPLETED Task (`ok=True` probe oracle). CancellationToken is
// dropped (net48 probes never cancel). Returns a Task object (a completed
// Task<IAsyncResult>-compatible carrier in the minimal model). Null receiver ->
// NullReferenceException; an unopenable stream throws IOException (net48).
Il2CppObject* icall_stream_filestream_begin_read(Il2CppObject* self,
    Il2CppArray* buffer, int32_t offset, int32_t count,
    Il2CppObject* callback, Il2CppObject* state);

// FileStream.EndRead(IAsyncResult): ends an asynchronous read. In the minimal
// model reads are synchronous completions; the Task result IS the bytes-read
// count (an int32 boxed on the Task<T> carrier). A cancelled/faulted task
// throws. Null asyncResult -> ArgumentNullException.
int32_t icall_stream_filestream_end_read(Il2CppObject* self,
                                         Il2CppObject* asyncResult);

// FileStream.BeginWrite(byte[], int, int, AsyncCallback, object): begins an
// asynchronous write; returns a completed Task (see begin_read).
Il2CppObject* icall_stream_filestream_begin_write(Il2CppObject* self,
    Il2CppArray* buffer, int32_t offset, int32_t count,
    Il2CppObject* callback, Il2CppObject* state);

// FileStream.EndWrite(IAsyncResult): ends an asynchronous write (void -- net48
// EndWrite returns nothing on success). Throws on a faulted task.
void icall_stream_filestream_end_write(Il2CppObject* self,
                                       Il2CppObject* asyncResult);

// FileStream.get_Handle(): the OS handle (the registry index as an IntPtr;
// deprecated in net48 but still part of the public surface). Returns IntPtr.Zero
// on a closed/null stream. Null receiver -> NullReferenceException.
intptr_t icall_stream_filestream_get_handle(Il2CppObject* self);

// FileStream.get_IsAsync(): true when FileOptions.Asynchronous was passed at
// construction (the runtime mirrors it from the StreamState flag).
int32_t icall_stream_filestream_get_is_async(Il2CppObject* self);

// FileStream.get_Name(): the path passed at construction (net48 returns the
// path verbatim). Null on a never-ctor'd stream. Null receiver ->
// NullReferenceException.
Il2CppObject* icall_stream_filestream_get_name(Il2CppObject* self);

// FileStream.Lock(long position, long length): net48's advisory file lock. In
// the minimal model it's a state no-op (returns void); the probe only asserts
// no exception. Throws ObjectDisposedException on a closed stream.
void icall_stream_filestream_lock(Il2CppObject* self, int64_t position,
                                  int64_t length);

// FileStream.Unlock(long position, long length): the unlock counterpart (state
// no-op in the minimal model). Throws ObjectDisposedException on a closed
// stream.
void icall_stream_filestream_unlock(Il2CppObject* self, int64_t position,
                                    int64_t length);

// FileStream.FlushAsync(CancellationToken): returns a completed Task (net48's
// body flushes synchronously under the minimal model). CancellationToken is
// dropped. Null receiver -> NullReferenceException.
Il2CppObject* icall_stream_filestream_flush_async(Il2CppObject* self);

// FileStream.ReadAsync(byte[], int, int, CancellationToken): returns a
// completed Task<int> carrying the bytes read. CancellationToken dropped.
Il2CppObject* icall_stream_filestream_read_async(Il2CppObject* self,
    Il2CppArray* buffer, int32_t offset, int32_t count,
    Il2CppObject* cancellationToken);

// FileStream.WriteAsync(byte[], int, int, CancellationToken): returns a
// completed Task (net48's body writes synchronously). CancellationToken dropped.
Il2CppObject* icall_stream_filestream_write_async(Il2CppObject* self,
    Il2CppArray* buffer, int32_t offset, int32_t count,
    Il2CppObject* cancellationToken);

// FileStream.CopyToAsync(Stream): returns a completed Task; net48's body
// delegates to CopyTo. Dropped bufferSize default is the net48 4096.
Il2CppObject* icall_stream_filestream_copy_to_async(Il2CppObject* self,
    Il2CppObject* destination);

// FileStream.get_SafeFileHandle(): a SafeFileHandle object wrapping the handle
// registry index (ref-counted side table). A closed/null stream returns a
// SafeHandle whose DangerousIsClosed is true. Null receiver ->
// NullReferenceException.
Il2CppObject* icall_stream_filestream_get_safe_file_handle(Il2CppObject* self);

//------------------------------------------------------------------------------
// System.IO.BinaryReader / BinaryWriter OBJECT surface (binrw-b23).
//
// The managed BinaryReader/BinaryWriter are STREAM WRAPPERS (net48 ownership:
// they share the wrapped stream's backend state -- see the StreamReader/Writer
// wrapper ctors above -- and read/write the C56 binary protocol through it):
//   * fixed-width values little-endian; bool exactly 1 byte; floats IEEE-754
//     bit patterns (the BinaryWriter.Write protocol)
//   * strings are a 7-bit-encoded UTF-8 BYTE length prefix + UTF-8 content
//     (net48 Encoding.UTF8: surrogate pairs 4-byte, lone surrogates U+FFFD)
//
// The reads/writes operate at the wrapped stream's CURRENT position, advancing
// it and extending the stream length -- the underlying MemoryStream/FileStream
// position stays in sync (net48 semantics). Failure conventions follow the
// stream layer (M3): a read that cannot satisfy its full width returns the
// zero value / null (no managed exception; a partial read advances the stream
// position by whatever was available -- net48 throws EndOfStreamException, a
// documented divergence the probe never exercises), a write on a closed
// receiver is a silent no-op, a write on a non-writable stream throws
// NotSupportedException. Closing the wrapper closes the shared stream once
// (refCounted -- the StreamReader/Writer ownership rule).
//------------------------------------------------------------------------------

// BinaryReader(Stream stream) / BinaryWriter(Stream stream): wrap an EXISTING
// stream object -- SHARES its backend state (refCounted close). Errors as
// icall_stream_reader_ctor (null stream -> ArgumentNullException,
// non-FileStream/MemoryStream -> ArgumentException). Null receiver ->
// NullReferenceException.
void icall_binary_reader_ctor(Il2CppObject* self, Il2CppObject* stream);
void icall_binary_writer_ctor(Il2CppObject* self, Il2CppObject* stream);

// BinaryReader.BaseStream / BinaryWriter.BaseStream (net48): the wrapped
// stream object passed to the ctor (slot 2 of Il2CppStreamObject, a GC ref).
// Returns null for a never-ctor'd / non-binary receiver. Null receiver ->
// NullReferenceException.
Il2CppObject* icall_binary_get_base_stream(Il2CppObject* self);

// StreamReader.BaseStream / StreamWriter.BaseStream (net48): the wrapped
// stream object passed to the ctors (also slot 2 of Il2CppStreamObject). The
// stream/encoding ctors record it; a never-ctor'd / path-based receiver
// returns null. Null receiver -> NullReferenceException.
Il2CppObject* icall_stream_get_base_stream(Il2CppObject* self);

// BinaryWriter.Write(...): append the fixed-width little-endian encoding /
// the 7-bit-length-prefixed string to the wrapped stream at its current
// position. A null string writes the empty string (a single 0x00 length
// byte). A closed receiver is a silent no-op; a write on a non-writable
// stream throws NotSupportedException.
void icall_binary_write_int32(Il2CppObject* self, int32_t value);
void icall_binary_write_int64(Il2CppObject* self, int64_t value);
void icall_binary_write_uint32(Il2CppObject* self, uint32_t value);
void icall_binary_write_double(Il2CppObject* self, double value);
void icall_binary_write_single(Il2CppObject* self, float value);
void icall_binary_write_bool(Il2CppObject* self, int32_t value);
void icall_binary_write_string(Il2CppObject* self, Il2CppObject* value);

// BinaryWriter fixed narrow/ulong widths (parity-T4a): the value's low 1/2/8
// bytes little-endian. Narrow values ride int32 carriers (M2 slot model);
// ulong rides uint64. Same closed/no-op + non-writable-throws contract.
void icall_binary_write_byte(Il2CppObject* self, int32_t value);
void icall_binary_write_sbyte(Il2CppObject* self, int32_t value);
void icall_binary_write_int16(Il2CppObject* self, int32_t value);
void icall_binary_write_uint16(Il2CppObject* self, int32_t value);
void icall_binary_write_uint64(Il2CppObject* self, uint64_t value);

// BinaryWriter decimal / array / char widths (parity-T4b): decimal emits
// decimal.GetBits() order (lo, mid, hi, flags -- 16 bytes LE); byte[] writes
// RAW bytes (no length prefix); char/char[] encode UTF-8 (pairing resolved
// within the written range). Decimal arrives as a raw value-slot pointer
// (the decimal-domain Guid precedent). Null array/decimal slots throw
// ArgumentNullException; bad index/count throws ArgumentOutOfRangeException.
void icall_binary_write_decimal(Il2CppObject* self, const Il2CppDecimal* value);
void icall_binary_write_bytes_full(Il2CppObject* self, Il2CppArray* buffer);
void icall_binary_write_bytes(Il2CppObject* self, Il2CppArray* buffer,
                              int32_t index, int32_t count);
void icall_binary_write_char(Il2CppObject* self, int32_t value);
void icall_binary_write_chars_full(Il2CppObject* self, Il2CppArray* chars);
void icall_binary_write_chars(Il2CppObject* self, Il2CppArray* chars,
                              int32_t index, int32_t count);

// BinaryReader.ReadInt32/... : decode the next value from the wrapped stream
// at its current position. Truncated / malformed (string length > remaining,
// or a 7-bit length prefix longer than 5 bytes): the zero value / null.
int32_t      icall_binary_read_int32(Il2CppObject* self);
int64_t      icall_binary_read_int64(Il2CppObject* self);
uint32_t     icall_binary_read_uint32(Il2CppObject* self);
double       icall_binary_read_double(Il2CppObject* self);
float        icall_binary_read_single(Il2CppObject* self);
int32_t      icall_binary_read_bool(Il2CppObject* self);
Il2CppObject* icall_binary_read_string(Il2CppObject* self);

// BinaryReader.ReadByte: the RAW next byte (0..255 -- net48). Separate from
// icall_binary_read_bool on purpose: the bool icall NORMALIZES to 0/1 (right
// for ReadBoolean, wrong for ReadByte). Truncated: 0 (the M3 zero-value
// convention -- see the EndOfStreamException divergence note above).
int32_t      icall_binary_read_byte(Il2CppObject* self);

// BinaryReader fixed narrow/ulong widths (parity-T4a): sbyte/int16
// sign-extend into the int32 carrier, ushort zero-extends, ulong rides
// uint64. Truncated: 0.
int32_t      icall_binary_read_sbyte(Il2CppObject* self);
int32_t      icall_binary_read_int16(Il2CppObject* self);
int32_t      icall_binary_read_uint16(Il2CppObject* self);
uint64_t     icall_binary_read_uint64(Il2CppObject* self);

// BinaryReader decimal / char widths (parity-T4b): decimal inverts the
// writer (16 bytes -> value slot; truncated -> the zero decimal); ReadChar
// decodes one UTF-8 scalar (astral scalars split across two calls via the
// StreamState stash, net48 Decoder statefulness; malformed -> U+FFFD with
// Utf8ToCs consumption; EOF -> 0). Char rides an int32 carrier.
void         icall_binary_read_decimal(Il2CppObject* self, Il2CppDecimal* out);
int32_t      icall_binary_read_char(Il2CppObject* self);

// BinaryReader.Read / PeekChar / ReadBytes / ReadChars (轮203).
//   int Read() -- one decoded UTF-8 character as an int; EOF -> -1.
//   int PeekChar() -- read one char then restore the position; a non-seekable
//     stream -> -1 (net48).
//   int Read(byte[] buffer, int index, int count) -- up to count bytes into the
//     window; returns the number read (short at EOF). net48 validation:
//     null buffer -> ArgumentNullException, negative index/count ->
//     ArgumentOutOfRangeException, window beyond the array -> ArgumentException.
//   byte[] ReadBytes(int count) -- a NEW trimmed byte[] with the bytes read;
//     count < 0 -> ArgumentOutOfRangeException, count == 0 -> empty.
//   int Read(char[] buffer, int index, int count) -- decode into the window
//     until full or EOF; returns the number of chars written.
//   char[] ReadChars(int count) -- a NEW trimmed char[] with the decoded chars;
//     count < 0 -> ArgumentOutOfRangeException, count == 0 -> empty.
int32_t      icall_binary_read(Il2CppObject* self);
int32_t      icall_binary_peek_char(Il2CppObject* self);
int32_t      icall_binary_read_bytes_window(Il2CppObject* self, Il2CppArray* buffer,
                                            int32_t index, int32_t count);
Il2CppObject* icall_binary_read_bytes(Il2CppObject* self, int32_t count);
int32_t      icall_binary_read_chars_window(Il2CppObject* self, Il2CppArray* buffer,
                                             int32_t index, int32_t count);
Il2CppObject* icall_binary_read_chars(Il2CppObject* self, int32_t count);

// File factory surface (轮 106): System.IO.File's static members whose net48
// bodies are pure forwards to a FileStream / StreamReader / StreamWriter ctor
// (file.cs:29-132,643-646). Each factory ALLOCATES the object itself -- the
// transpiler's static call has no newobj of its own -- and then runs the same
// ctor path a transpiled `new` would, so the throw-chain contract
// (ArgumentNullException / ArgumentException / FileNotFoundException) is
// inherited rather than duplicated.
//   CreateText / AppendText / OpenText / OpenRead / OpenWrite / Create /
//   Open(mode) / Open(mode, access) / Create(path, bufferSize)
// The dropped arguments (FileShare / FileOptions / FileSecurity) do not change
// the bytes or the open mode on this runtime (same simplification as the
// FileStream ctor family).
Il2CppObject* icall_file_create_text(Il2CppObject* path);
Il2CppObject* icall_file_append_text(Il2CppObject* path);
Il2CppObject* icall_file_open_text(Il2CppObject* path);
Il2CppObject* icall_file_open_read(Il2CppObject* path);
Il2CppObject* icall_file_open_write(Il2CppObject* path);
Il2CppObject* icall_file_create(Il2CppObject* path);
Il2CppObject* icall_file_open(Il2CppObject* path, int32_t fileMode);
Il2CppObject* icall_file_open_access(Il2CppObject* path, int32_t fileMode,
                                     int32_t fileAccess);
Il2CppObject* icall_file_create_buffered(Il2CppObject* path, int32_t bufferSize);

}} // namespace il2cpp::runtime
