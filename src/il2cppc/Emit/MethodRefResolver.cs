using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Il2Cpp.Transpiler.Model;
using Il2Cpp.Transpiler.Opt;

namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// =============================================================================
// MethodMap directory conventions (MethodRefResolver wiring manual -- README section)
// =============================================================================
//
// MethodRefResolver is a partial class split by BCL domain across the
// src/il2cppc/Emit/MethodMap.<Domain>.cs files. Each file has exactly one
// registration entry point TryMap<Domain> with a fully uniform signature:
//
//   private static ResolvedMethod? TryMap<Domain>(
//       string owner, string name, byte[] ps, int count, byte[]? genArgs,
//       string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
//
//   owner             declaring type full name ("System.Math"); multi-owner
//                     domains (IO/ValueType/...) switch on owner first, then name
//   name              member name ("Abs")
//   ps                per-parameter raw type bytes decoded by RawSignature
//                     (0x08=i4, 0x09=u4, 0x0A=i8, 0x0B=u8, 0x0C=f4, 0x0D=f8,
//                     0x0E=string, 0x02=bool, 0x03=char, 0x1C=object, 0x1D=array,
//                     0x12=class, 0x11=valuetype)
//   count             parameter count (= ps.Length; reserved for call sites that
//                     dispatch on count)
//   genArgs           MethodSpec generic instantiation arguments (Array.Sort<T>
//                     etc.; null for ordinary calls)
//   receiverType      fold-tracked managed type of the receiver (callvirt folding)
//   receiverIsAddress the receiver is an ldloca address (value-type BCL method)
//   arg0Type/arg1Type fold-tracked managed types of the first/second stack values
//
// Registration: inside the "BCL domain dispatch" #region of the main file
// BclResolveCore, exactly ONE case line per domain (multi-owner domains may
// stack multiple case labels). A miss (null return) falls through to the
// generated-name path; known-but-unwireable members must throw
// NotSupportedException (LOUD).
//
// Wiring agent procedure (new domain mapping):
//   1. Create src/il2cppc/Emit/MethodMap.<Domain>.cs (copy the template from
//      any existing file): namespace Il2Cpp.Transpiler.Emit; + partial class +
//      TryMap<Domain> (uniform signature). Fill the body with switch(name)
//      (switch(owner) first for multi-owner), building ResolvedMethod with the
//      I(...) helper (defined in the main file).
//   2. In MethodRefResolver.cs append one line before `default:` at the end of
//      the "BCL domain dispatch" #region: case "X.Y": return TryMap<Domain>(
//      owner, name, ps, count, genArgs, receiverType, receiverIsAddress,
//      arg0Type, arg1Type);
//      (multi-owner: stacked case labels; format domains must precede
//      value-semantics domains: use the ?? fallback, see the Int32 group)
//   3. Build + unit-test (dotnet build src/il2cppc && dotnet test tests/unit).
//
// Conflict avoidance: each wiring agent writes only its own
// MethodMap.<Domain>.cs plus one line at the end of the region; never overlaps
// another agent's files. Dispatch uses compile-time switch (no reflection, no
// dictionary, no string lookup).
//
// -- 34-domain parallel wiring skeleton (generated 2026-08-03) ---------------
// The main-file dispatch region already reserves case lines for the following
// 34 domains (each case calls TryMap<Domain>), backed by 34
// MethodMap.<Domain>.cs skeleton files (bodies contain only `return null;`,
// no real mappings):
//
//   Regex ' List ' Dictionary ' Stopwatch ' Interlocked ' IntPtr ' UIntPtr '
//   CultureInfo (already has real mappings, no wiring needed) ' Queue ' Stack '
//   StreamIO ' BinaryIO ' Encoding ' Guid ' Version ' Uri ' Enum ' Attribute '
//   Type ' ArraySort ' Buffer ' BitConverter ' Base64 ' MathExtra ' TimeExt2 '
//   StringExt3 ' NumberFormat ' Debug ' StackQueue ' DateTimeExtra '
//   ConvertExtra ' RandomExtra ' EnvironmentExtra ' Monitor
//
// Wiring agent procedure (edit only your own file, zero conflicts):
//   1. Open src/il2cppc/Emit/MethodMap.<Domain>.cs (the skeleton already
//      exists; no need to create it).
//   2. In the TryMap<Domain> body, fill switch(name) following the existing
//      MethodMap.Math.cs style (switch(owner) first for multi-owner domains),
//      building ResolvedMethod with the I(...) helper from the main-file
//      Helpers section; ps byte meanings are the RawSignature table above; the
//      `?? fallback` chains are already wired in the skeletons (e.g.
//      Math->MathExtra, Convert->BitConverter->Base64->ConvertExtra,
//      Array->ArraySort, String->StringExt3, DateTime/TimeSpan->TimeExt2->
//      DateTimeExtra, Queue/Stack->StackQueue, Random->RandomExtra,
//      Environment->EnvironmentExtra).
//   3. Return null for unmatched names (fall through to the generated-name
//      path); throw NotSupportedException for known-but-unwireable members
//      (LOUD, see the main-file BclResolve wrapper).
//   4. dotnet build src/il2cppc && dotnet test tests/unit -> once all green the
//      domain is done.
//   5. Do not edit MethodRefResolver.cs (the dispatch case lines already
//      exist), do not git commit, do not touch src/runtime/**.
// =============================================================================
//------------------------------------------------------------------------------

//------------------------------------------------------------------------------
// ResolvedMethod -- the transpiler's answer for one call target.
//
//   CppName    : generated C++ function name (signature-hashed, unique per overload)
//   ParamCount : number of explicit parameters (this excluded for instance methods)
//   ReturnsValue: the method returns a value (vs void)
//   ReturnsRef : the return value is a managed reference (Il2CppObject*)
//   ParamIsRef : per-parameter classification (true = managed reference slot)
//
// The ref classifications drive generated C++ typing: reference slots are
// Il2CppObject* and value slots are int32_t (M2 type set). The emitter uses
// them for the call's argument casting and for temporary-variable typing in
// the body (a temp that holds a call result must be declared as Il2CppObject*
// when the call returns a reference).
//
// M5 BCL wiring (ParamTypeNames): for runtime icall mappings the entries are
// C++ argument-cast codes, applied by the emitter at the call sites:
//   ""            no cast (managed reference slot -- already Il2CppObject*)
//   "i"/"l"/"d"   (int32_t)/(int64_t)/(double)
//   "c"/"b"/"q"   (char16_t)/(bool)/(uint64_t)
//   "deref:i|d"   first arg is a VALUE-TYPE receiver address (ldloca): deref
//                 (*(int32_t*)(..))/(*(double*)(..)) -- value-type BCL methods
//   "unbox:i|d"   first arg is a BOXED value: il2cpp_unbox_int32/double(..)
//   "fcap"        StringBuilder.Capacity: read the runtime struct field
//   "drop"        skip the argument (format strings not yet honored)
//------------------------------------------------------------------------------
public sealed record ResolvedMethod(
    string CppName, int ParamCount, bool IsConsoleWriteLine, bool ReturnsValue,
    bool ReturnsRef, bool[] ParamIsRef, bool IsInstance, bool IsPInvoke = false,
    string[]? ParamTypeNames = null, bool SetLastError = false,
    // M5 BCL wiring: the C++ result kind for value-typed results that are not
    // int32 ("l" int64_t / "d" double; null = int32, refs follow ReturnsRef).
    string? ResultKind = null,
    // M5 BCL wiring: String.Concat(string,string[,..]) -> il2cpp_string_concat_many
    // takes an explicit leading count -- the emitter injects ParamCount.
    bool PrependCountArg = false,
    // M5 BCL wiring: Hashtable() -> icall_hashtable_ctor needs an explicit
    // capacity argument the IL does not push -- the emitter injects 0.
    bool PrependZeroArg = false,
    // M7R3 (hashtable2/hashtablecase cmake build): the injected 0 lands AFTER
    // the arguments instead of before. The Hashtable() 0-arg ctor's runtime
    // signature is icall_hashtable_ctor(Il2CppObject* self, int32_t capacity)
    // -- the receiver (args[0], the newobj temp) must come FIRST, then the
    // injected capacity 0. PrependZeroArg would emit `(0, t0)` (0 in the
    // self slot, the object in the capacity slot -- "cannot initialize a
    // parameter of type int32_t with an lvalue of type Il2CppObject*").
    bool AppendZeroArg = false,
    // M5 BCL wiring: the MANAGED type name of the call result when it is a
    // reference ("System.Text.StringBuilder" for Append/Insert/Remove...).
    // The fold records it in objTypes so later calls on the result
    // (WriteLine(object) of a StringBuilder, ToString chains) resolve.
    string? ReturnTypeName = null,
    // M5 BCL wiring: VALUE-TYPE ctor icalls (DateTime/TimeSpan .ctor) return
    // the initialized value INSTEAD of mutating the receiver in place. The
    // emitter turns the vctor call into `this = fn(args)` (the receiver slot
    // is the assignment target, not an argument).
    bool ResultIsReceiver = false,
    // decimal-domain C44 (decgap): literal C++ arguments appended AFTER the
    // IL argument list (the AppendZeroArg generalization). A runtime icall
    // may declare MORE parameters than the C# overload pushes (decimal.Round
    // 1-arg -> icall_decimal_round(result, d, decimals=0, mode=0)); the
    // resolver injects the missing trailing literals here.
    string[]? AppendLiterals = null,
    // enumdeep (M7R2): an ICALL that takes the enum type's CLASS DESCRIPTOR
    // as its FIRST parameter (il2cpp_enum_to_string(Il2CppClass*, int64_t)).
    // The transpiler cannot build the descriptor expression from the arg
    // list (the enum type is metadata, not an IL argument), so the emitter
    // PREPENDS `&{TypeCppName}_class` (the enum's generated Il2CppClass
    // descriptor -- name-bearing, so FindInfo finds the registered
    // metadata). Only the parameterless enum-value ToString fold uses it.
    string? PrependTypeClass = null,
    // P5 BCL wiring: when non-null, the icall returns a ValueTuple and the
    // array contains the field type codes ("d" double / "f" float / "l" int64
    // / "i" int32). The CodeGenerator allocates a ValueTuple local, passes
    // &tuple.Field addresses as the LAST arguments to the icall, and
    // returns the filled tuple. Used by Math.SinCos / MathF.SinCos /
    // Math.ModF / MathF.ModF.
    string[]? TupleReturnFields = null,
    // P26 (bcldeep/charconv): the MemberReference fallthrough reached the
    // generated-name path for an EXTERNAL BCL OWNER (System.* type not defined
    // in the input assembly) -- the generated C++ function can never exist.
    // The fold must REJECT this LOUDLY at its FINAL resolution (after the
    // receiver-hinted re-resolve): a hint-less first pass is a DEFERRAL (the
    // Encoding/Data/Hash/TimeZone/ValueType mappers re-resolve with the
    // receiver), so the throw lives in StackFold, not inside BclResolve.
    bool IsFictionalBclFallback = false,
    // cultureprobe (provider routing): the 2-arg ToString(string,
    // IFormatProvider) overload of the double/decimal custom formatters.
    // The cast list still carries "drop" for the provider slot (the mapping
    // shape is unit-pinned), but the runtime ABI now takes the provider as a
    // trailing Il2CppObject*: this flag tells the emitter to PASS the dropped
    // argument through instead of skipping it. false everywhere else (the
    // "drop" skip contract is untouched).
    bool ProviderCulture = false,
    // B4 (dtoprobe): per-resolution icall argument order -- slot j takes
    // IL argument ArgOrder[j]; -1 emits the nullptr literal (a slot with
    // no IL source, e.g. the null format before a provider-only
    // argument). Null = the IcallArgOrder table, then identity. The CG7
    // table stays untouched (it keys shared icalls globally; a
    // per-resolution order would collide shapes there).
    int[]? ArgOrder = null,
    // P-D4: the [DllImport] library name ("mylib" / "kernel32" / ...). Only a
    // REAL DllImport carries it -- a mapped QCall that resolves to an icall
    // (MethodMap.Emit.cs `with { IsPInvoke = true }`) leaves it null. The
    // emitter uses it to route the call site: a library absent from the
    // static-link manifest is resolved DYNAMICALLY via il2cpp_pinvoke_resolve
    // (and its extern "C" declaration is suppressed). Null = static direct call.
    string? PinvokeModule = null,
    // GN-17 P0 (pinvokewide): the native C++ RETURN type of a real DllImport,
    // derived from the method signature (mirrors PinvokeReturnTypeCpp:
    // int64_t/double/uint64_t/float/intptr_t/struct). The il2cpp_pinvoke_call
    // wrapper's Ret must equal the native return width -- deriving it from
    // ResultKind narrows int64/double/float/uint64 to int32_t (the P0
    // 4000000001 -> -294967295 regression). Only a REAL DllImport (MethodDef
    // with an Import) carries it; mapped QCalls stay null.
    string? PinvokeRetType = null,
    // RF-REFL: a hint-less resolver arm that is a GENERIC fallback -- the fold
    // must RE-RESOLVE it with the tracked receiver type when one is available,
    // so a more specific arm (e.g. MemberInfo.get_Name on a ConstructorInfo vs
    // an untracked Type VALUE) wins. Without it the first-pass result starts
    // with "il2cpp::" and the fold's re-resolve gate never fires (the b20
    // ConstructorInfo ".ctor" regression). False everywhere else.
    bool ReresolveWithReceiver = false,
    // byref-scalar: the Param-table `out` bits of a real DllImport (net48
    // ParameterInfo.IsOut; `ref` is NOT out). The emitter uses them to
    // zero-initialise an `out` LOCAL at method entry -- net48's .locals-init
    // contract: a fresh out slot reads 0 in the callee, while a slot that
    // already held a value passes THAT value (the stub does NOT re-zero at
    // the call site; probe-pinvoke-byref pins both). Null elsewhere.
    bool[]? ParamOutFlags = null,
    // array params: the Param-table in bits of a real DllImport (net48 copies
    // a struct array IN for default/[In]/[In,Out]; [Out] alone starts from a
    // ZEROED native temp -- measured). Null elsewhere.
    bool[]? ParamInFlags = null,
    // [MarshalAs(UnmanagedType.AsAny)] object parameters of a real DllImport,
    // in SIGNATURE order (decoded from each Param row's FieldMarshal blob,
    // ECMA II.23.4 NATIVE_TYPE_ASANY = 0x28). The call site emits the
    // Il2CppPinvokeAsAnyArg temp-copy bridge for a set bit; the declaration
    // site names `void*`. Null elsewhere.
    bool[]? ParamAsAnyFlags = null,
    // char[] array params of a real DllImport: the import CharSet resolved to
    // UTF-16 (Unicode/Auto). FALSE = Ansi/None: net48 converts char[] to a
    // CP_ACP narrow byte buffer (measured D6 D0 CE C4 for {\u4E2D,\u6587}), so
    // the call site must emit the CP_ACP conversion holder instead of the
    // zero-copy primitive-array bridge. Only the char[] arm reads it.
    bool PInvokeUtf16Chars = false,
    // Per-parameter [MarshalAs(UnmanagedType.LPArray, ArraySubType=...)] element
    // NATIVE_TYPE, in SIGNATURE order; 0 = no array marshal blob (or an
    // explicitly-default element type). MEASURED blobs (net48 v4.0.30319,
    // .opencode/tmp/oracle-boolblob): no attribute -> no blob;
    // ArraySubType=U1 -> 2A 04; I1 -> 2A 03; I4 -> 2A 07; no subtype -> 2A 50;
    // SizeConst=4 -> 2A 50 00 04 00. Consumed by the bool[] arm, which needs
    // the element width to pick between the zero-copy bridge and a conversion
    // holder.
    byte[]? ParamArraySubTypes = null)
{
    // MemberInfo::get_Name on a GetType() result is an identity (the GetType
    // icall already returns the type NAME string); the fold recognizes this
    // marker and pushes the receiver instead of emitting a call.
    public const string IdentityMarker = "::identity::";
    // object.ReferenceEquals(a, b): the fold replaces the call with a
    // C++ pointer-equality comparison (the generated code's reference
    // representation is Il2CppObject*, so == is reference identity).
    public const string RefEqMarker = "::refeq::";
    // CultureInfo::get_InvariantCulture: the runtime has no culture object;
    // the call folds to null (every consumer in the wired surface ignores
    // the culture -- DateTime.ToString(string, IFormatProvider) drops it).
    public const string NullMarker = "::null::";
    // CultureInfo::get_CurrentCulture: the runtime pins en-US (documented
    // culture-fixing divergence); the call folds to the literal string
    // "en-US" (CppName = "::lit::en-US").
    public const string LiteralMarker = "::lit::";
    // Work order #24: Path.Combine(string,string,string) -- the params-array
    // form. The runtime icall takes exactly (string, string)
    // (il2cpp_io.h has no multi-arg combine), so the 3-arg call folds to
    // nested icall_path_combine(icall_path_combine(a,b), c). The resolver
    // cannot express two calls in one ResolvedMethod -- it emits this marker
    // and StackFold expands it into the nested CallExpr tree at fold time
    // (StackFold.cs NestedCombineMarker handling).
    public const string NestedCombineMarker = "::nested_combine::";
    // D-LO2-1 (linqorder2): Enumerable.ThenBy / ThenByDescending -- the
    // CHAINED-SORTER surface. OrderBy(k1).ThenBy(k2) is a FUSED composite
    // sort (net48 EnumerableSorter chain); the eager array runtime has no
    // post-hoc primary-key recovery, so the resolver emits this marker and
    // StackFold rewrites the receiver (a direct il2cpp_linq_order_by_key_i4
    // call) into a single il2cpp_linq_then_by_key[_desc]_i4(src, k1, k2)
    // call (StackFold.cs ThenByCombineMarker handling).
    public const string ThenByCombineMarker = "::thenby_combine::";
    public const string ThenByDescCombineMarker = "::thenby_desc_combine::";
    // COM stage 14 (GetComInterfaceForObject): the managed Type -> IID
    // resolution happens at TRANSPILE time (the runtime Type object cannot be
    // resolved to an IID at compile time), so the resolver cannot pick the IID
    // from the signature bytes -- it emits this marker and StackFold inspects
    // the FOLDED Type argument (a typeof(IUnknown)/typeof(IDispatch) constant
    // StringConstExpr) and emits the icall with the matching IID constant.
    public const string ComGetInterfaceMarker = "::com_get_interface::";
    // impl-p0b G2: the Marshal COM METADATA members (GetStartComSlot /
    // GetEndComSlot / IsTypeVisibleFromCom). Their answers are pure metadata
    // (the type's [InterfaceType] / [ComVisible] attributes + its own method
    // table), which the resolver cannot see from the signature bytes -- it
    // emits these markers and StackFold folds the FOLDED typeof argument into
    // an int constant (StackFold.cs ComStartSlotMarker handling).
    public const string ComStartSlotMarker = "::com_start_slot::";
    public const string ComEndSlotMarker = "::com_end_slot::";
    public const string ComTypeVisibleMarker = "::com_type_visible::";
    // impl-p0b G3: Marshal.GetTypedObjectForIUnknown(IntPtr, Type) -- the
    // managed Type -> IID resolution is transpile-time (the
    // GetComInterfaceForObject precedent), so the resolver emits this marker
    // and StackFold replaces the Type argument with the IID literal (or a
    // nullptr for the typeof(object) form, which performs no QI).
    public const string ComTypedObjectMarker = "::com_typed_object::";
    // impl-p0b G4: Marshal.GetMethodInfoForComSlot(Type, int, ref ComMemberType)
    // -- the slot -> method resolution is pure metadata, so the resolver emits
    // this marker and StackFold supplies the method name / ComMemberType / the
    // range check (the ComStartSlotMarker precedent).
    public const string ComMethodInfoMarker = "::com_method_info::";
}

public static partial class MethodRefResolver
{
    // Supports MethodDefinition (0x06, user method calls), MemberReference
    // (0x0A, incl. System.Console icalls) and MethodSpecification (0x2B,
    // generic instance methods -- Array.Sort<T> etc.) tokens.
    // excmsg: decode a newobj token's CTOR parameter types (MethodSignatureCoder
    // encoding, e.g. "r:System.String,r:System.Exception"). The Argument*
    // exception overloads share parameter BYTES, so the throw site needs the
    // decoded text to pick the right net48 shape. Returns null when the token
    // does not name a readable MemberReference/MethodDefinition signature.
    public static string? CtorParamTypesOf(MetadataReader md, int token)
    {
        try
        {
            var handle = MetadataTokens.Handle(token);
            BlobHandle sig;
            switch (handle.Kind)
            {
                case HandleKind.MemberReference:
                    sig = md.GetMemberReference((MemberReferenceHandle)handle).Signature;
                    break;
                case HandleKind.MethodDefinition:
                    sig = md.GetMethodDefinition((MethodDefinitionHandle)handle).Signature;
                    break;
                default:
                    return null;
            }
            return MethodSignatureCoder.Decode(md, sig).ParamTypes;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static ResolvedMethod Resolve(MetadataReader md, int token, IReadOnlyList<TypeDef> knownTypes)
        => Resolve(md, token, knownTypes, null, false, null);

    // M5 BCL wiring: receiver/argument-type-aware resolution. receiverType =
    // the tracked type of the call's FIRST stack value (newobj/box/GetType
    // temp) -- used when the MemberRef's own declaring type is not a
    // translatable mapping (callvirt Object::ToString on a StringBuilder
    // temp, WriteLine(object) with a known boxed value, MemberInfo::get_Name
    // on a GetType() result). receiverIsAddress: the receiver came from
    // ldloca (value-type BCL method -- the receiver is an ADDRESS, not a
    // boxed object). arg0Type: same tracking for the first explicit argument
    // of static calls.
    public static ResolvedMethod Resolve(MetadataReader md, int token, IReadOnlyList<TypeDef> knownTypes,
        string? receiverType, bool receiverIsAddress, string? arg0Type)
        => Resolve(md, token, knownTypes, receiverType, receiverIsAddress, arg0Type, null);

    // M5 BCL wiring: arg1Type = the tracked managed type of the SECOND stack
    // value (String.Concat(object, object) dispatches the numeric convenience
    // icall on the SECOND argument's box type).
    public static ResolvedMethod Resolve(MetadataReader md, int token, IReadOnlyList<TypeDef> knownTypes,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type,
        string? arg2Type = null)
    {
        var handle = MetadataTokens.Handle(token);

        if (handle.Kind == HandleKind.MethodDefinition)
            return ResolveMethodDefinition(md, (MethodDefinitionHandle)handle);

        // M5 BCL wiring: a generic-instantiation call (Array.Sort<T>(T[]) etc.)
        // carries a MethodSpecification token: the underlying method + the
        // instantiation arguments. The array domain dispatches on the generic
        // argument type (T=string -> sort_strings, T=int32 -> sort).
        // M6: a MethodSpec on a USER generic method (Id<int>) expands by
        // concrete type to the definition's generated name -- the definition
        // body transpiles with T = int32_t and the shared signature encoder
        // maps both VAR and MVAR to "i", so the call-site hash input equals
        // the definition's.
        if (handle.Kind == HandleKind.MethodSpecification)
        {
            var ms = md.GetMethodSpecification((MethodSpecificationHandle)handle);
            var genSig = md.GetBlobReader(ms.Signature);
            var header = genSig.ReadByte();
            if (header != 0x0A)
                throw new NotSupportedException($"generic instantiation signature byte 0x{header:X2} not GENERICINST(0x0A) in M5");
            var argc = genSig.ReadCompressedInteger();
            var genArgs = new byte[argc];
            for (var i = 0; i < argc; i++) genArgs[i] = ReadParamByte(md, ref genSig);
            // D-MAR-1 (Marshal struct family) + P-D2 #3 (GDFFP typeId): the
            // generic-argument FULL NAMES (VALUETYPE structs AND CLASS/GenericInst
            // delegate types -- GenericArgFullNames; null for the others).
            var genArgNames = GenericArgFullNames(md, ms.Signature, genArgs);

            // M6: same-assembly instantiations (Id<int>) -- Roslyn emits the
            // MethodSpec on the MethodDefinition (genlist evidenced; the probe's
            // MemberRef form is the cross-assembly shape).
            if (ms.Method.Kind == HandleKind.MethodDefinition)
            {
                var dm = md.GetMethodDefinition((MethodDefinitionHandle)ms.Method);
                // P-G3 R-C: a generic METHOD on a SHARED definition (SwapRef<T>
                // -- the arity-0 class Swap is in the active share set) collapses
                // EVERY instantiation onto the definition's single shared object
                // body (the definition IS the object template; its byref T
                // params are Il2CppObject**). Bypass the M6 `_string` pass-through
                // variant (which is only emitted for NON-shared pure-passthrough
                // methods like genlist's Id<T>) and the EnsureInt32 default gate
                // so int and string calls bind to the SAME shared symbol.
                if (GenericUsageAnalyzer.SharedGenericDefs?.Contains(md.GetFullName(dm.GetDeclaringType())) == true)
                {
                    var sharedRes = ResolveMethodDefinition(md, (MethodDefinitionHandle)ms.Method);
                    // D5: a SHARED method-level generic method whose signature
                    // returns an MVAR renders the return as the boxed object
                    // slot (Il2CppObject* -- the shared clone's C++ return
                    // type). The raw decode classifies a GenericMethodParameter
                    // return as a value slot; lift it to a reference so the
                    // caller result temp is declared Il2CppObject*.
                    return sharedRes.ReturnsRef || !MethodSignatureReturnsMvar(md, dm.Signature)
                        ? sharedRes
                        : sharedRes with { ReturnsRef = true };
                }
                // P0GEN (generic-method variant routing): the concrete slot
                // variants ({name}_string/_long/_double/_<Struct>) exist ONLY
                // for a definition the pre-emission scan classified as
                // TYPE-AGNOSTIC (GenericUsageAnalyzer.GenericMethodVariants --
                // the SAME map the emission side reads). The old shape appended
                // the suffix UNCONDITIONALLY, so a type-DIRECTED generic method
                // (S<T>(T v) => v.ToString()) resolved to a symbol that was
                // never emitted: transpile OK, then cmake "'<name>_string' was
                // not declared in this scope" -- a phantom symbol, strictly
                // worse than a rejection.
                //
                // When the token is absent the BASE definition symbol is the
                // only correct answer (it is always emitted), so the resolution
                // falls back to it instead of fabricating a suffix.
                //
                // The MVAR SHAPE decides the per-slot typing: only the slots the
                // definition's signature actually declares as the method's own
                // generic parameter become the concrete slot type; everything
                // else keeps its declared type. Forcing every slot to a
                // reference (the old _string arm) made a non-MVAR return
                // `static int Ignore<T>(T v) => 42` resolve as ReturnsRef and
                // the caller emitted `reinterpret_cast<Il2CppObject*>(int32_t)`.
                //
                // TRI-STATE contract with the pre-scan:
                //   map null / scanned from ANOTHER assembly -> the scan does not
                //                       cover this module (synthetic-PE unit
                //                       tests, a nested Generate). Keep the
                //                       historical unconditional routing; the
                //                       shape is unknown so the legacy "MVAR
                //                       everywhere" defaults apply.
                //   map for THIS assembly -> authoritative: an entry with
                //                       EmitsVariants means the variants exist
                //                       (with its shape); an entry WITHOUT it, or
                //                       no entry at all, means they do not (base
                //                       symbol).
                var variantMap = GenericUsageAnalyzer.GenericMethodVariants;
                var variantMapApplies = variantMap != null
                    && GenericUsageAnalyzer.GenericMethodVariantsAssembly is { } scannedMvid
                    && md.GetGuid(md.GetModuleDefinition().Mvid) == scannedMvid;
                GenericUsageAnalyzer.GenericMethodVariantShape? variantShape = null;
                var variantsKnown = false;
                var hasVariant = true;
                if (genArgs.Length == 1 && variantMapApplies)
                {
                    variantsKnown = true;
                    // The key is the definition's generated C++ name -- the SAME
                    // string the emission side passes to EmitVariant, so the two
                    // sides cannot drift (and no metadata token aliasing).
                    // EmitsVariants is the verdict itself: a scanned
                    // type-DIRECTED definition has an entry too (so "absent"
                    // keeps meaning "never scanned"), but emits no variant.
                    hasVariant = variantMap!.TryGetValue(
                            ResolveMethodDefinition(md, (MethodDefinitionHandle)ms.Method).CppName, out var vs)
                        && vs.EmitsVariants;
                    if (hasVariant) variantShape = vs;
                }
                // The definition's MVAR return flag: an absent shape (scan not
                // run) keeps the legacy "the return is the generic parameter"
                // assumption.
                bool ReturnIsMvar() => variantShape?.ReturnMvar ?? true;
                // Per-slot reference classification of a variant: an MVAR slot
                // becomes the requested slot type (reference only for the string
                // variant); a NON-MVAR slot keeps the definition's own
                // classification. Without a shape, every slot is an MVAR slot
                // (the legacy arm).
                bool[] VariantParamRefs(ResolvedMethod d, bool mvarIsRef) =>
                    variantShape is { } sh
                        ? sh.ParamMvar.Select((mv, i) => mv ? mvarIsRef : i < d.ParamIsRef.Length && d.ParamIsRef[i]).ToArray()
                        : d.ParamIsRef.Select(_ => mvarIsRef).ToArray();
                if (genArgs.Length == 1 && genArgs[0] == 0x0E)
                {
                    var def = ResolveMethodDefinition(md, (MethodDefinitionHandle)ms.Method);
                    if (variantsKnown && !hasVariant) return def;
                    var returnsRef = ReturnIsMvar();
                    return def with
                    {
                        CppName = def.CppName + "_string",
                        ReturnsRef = returnsRef,
                        ParamIsRef = VariantParamRefs(def, mvarIsRef: true),
                        ReturnTypeName = returnsRef ? "System.String" : def.ReturnTypeName,
                    };
                }
                // GN-N4 stage-1 (GN-5 by-value MVAR, 1.5): a single LONG
                // (0x0A) / DOUBLE (0x0D) by-value generic argument routes to
                // the emitted int64_t/double slot variant of the definition
                // ({defCppName}_long / {defCppName}_double). The caller result
                // temp gets the width ResultKind ("l"/"d") ONLY when the
                // definition's RETURN is the MVAR; a concrete-width return keeps
                // its signature-derived kind (StackFold.UserCallResultKind).
                if (genArgs.Length == 1 && genArgs[0] == 0x0A)
                {
                    var def = ResolveMethodDefinition(md, (MethodDefinitionHandle)ms.Method);
                    if (variantsKnown && !hasVariant) return def;
                    return def with
                    {
                        CppName = def.CppName + "_long",
                        ParamIsRef = VariantParamRefs(def, mvarIsRef: false),
                        ResultKind = ReturnIsMvar() ? "l" : def.ResultKind,
                    };
                }
                if (genArgs.Length == 1 && genArgs[0] == 0x0D)
                {
                    var def = ResolveMethodDefinition(md, (MethodDefinitionHandle)ms.Method);
                    if (variantsKnown && !hasVariant) return def;
                    return def with
                    {
                        CppName = def.CppName + "_double",
                        ParamIsRef = VariantParamRefs(def, mvarIsRef: false),
                        ResultKind = ReturnIsMvar() ? "d" : def.ResultKind,
                    };
                }
                // GN-N4 stage-2 (Id<Pt> by-value MVAR): a single USER VALUE
                // TYPE (0x11 VALUETYPE) generic argument routes to the emitted
                // concrete-struct variant ({defCppName}_{structCppName}). The
                // result temp is the struct C++ type (ResultKind "us:{CppName}"
                // -- the same slot kind the P25b struct box/unbox uses) only
                // when the RETURN is the MVAR. The decoded genArgNames[0]
                // (GenericArgFullNames) carries the struct's FULL name; the C++
                // name comes from the types collection (TypeEmitter.TypeCppName
                // -- matches the emission key). No scan entry / unknown shape
                // binds the base definition symbol (never a fabricated name).
                if (genArgs.Length == 1 && genArgs[0] == 0x11
                    && genArgNames is { Length: >= 1 } && genArgNames[0] is { } structFullName)
                {
                    var structDef = knownTypes.FirstOrDefault(t => t.MatchesFullName(structFullName));
                    if (structDef != null && structDef.IsValueType)
                    {
                        var def = ResolveMethodDefinition(md, (MethodDefinitionHandle)ms.Method);
                        if (variantsKnown && !hasVariant) return def;
                        var scpp = TypeEmitter.TypeCppName(structDef);
                        return def with
                        {
                            CppName = def.CppName + "_" + scpp,
                            ParamIsRef = VariantParamRefs(def, mvarIsRef: false),
                            ResultKind = ReturnIsMvar() ? "us:" + scpp : def.ResultKind,
                        };
                    }
                }
                // R-NEWT: Activator.CreateInstance<T>() -- single MVAR generic
                // argument (genArgs[0] == 0x1E). There are NO explicit parameters
                // (count == 0); the type argument is a METHOD-SPEC generic argument,
                // not an IL parameter slot. The runtime icall takes a type-name
                // string; substitute the MVAR's concrete clone suffix at the call
                // site via CodeGenerator.EmitIcallCallArgs cast "mvar" (reads
                // InstantiationSuffixHint -> SuffixToManagedTypeName). Without a
                // clone context (definition body, no closed instantiation), the
                // MVAR stays a placeholder and folds to M3 default "int"
                // (System.Int32) -- the correct default fallback.
                if (genArgs.Length == 1 && genArgs[0] == 0x1E
                    && md.GetFullName(dm.GetDeclaringType()) == "System.Activator"
                    && md.GetString(dm.Name) == "CreateInstance")
                {
                    var def = ResolveMethodDefinition(md, (MethodDefinitionHandle)ms.Method);
                    return def with
                    {
                        CppName = def.CppName,
                        ParamTypeNames = new[] { "mvar" },
                        ReturnsRef = false,
                        ParamIsRef = Array.Empty<bool>(),
                        ReturnTypeName = null,
                        ResultKind = null,
                    };
                }
                EnsureInt32DefaultInstantiation(md.GetFullName(dm.GetDeclaringType()), md.GetString(dm.Name), genArgs);
                return ResolveMethodDefinition(md, (MethodDefinitionHandle)ms.Method);
            }

            var mr = md.GetMemberReference((MemberReferenceHandle)ms.Method);
            var owner = ResolveOwnerFullName(md, mr.Parent);
            var name = md.GetString(mr.Name);
            // tuple1 (ValueTuple): the STATIC factory
            // System.ValueTuple.Create<T1..TN>(...) -- the elements are the
            // METHOD's generic arguments, so the closed instance name comes
            // from the MethodSpec blob (the same table the local decode uses).
            // It returns the tuple BY VALUE through the generated _New helper
            // (the _ctor helper takes the receiver ADDRESS -- binding the first
            // element to `self` was the old, broken route; see
            // ValueTupleSupport.EmitNew).
            if (name == "Create" && genArgs.Length > 0
                && (ValueTupleSupport.IsValueTupleName(owner)
                    || owner == "System.ValueTuple"))
            {
                var created = ValueTupleSupport.ClosedNameFromArgBytes(md, ms.Signature, genArgs.Length);
                if (created != null)
                {
                    ValueTupleSupport.Require(created);
                    return new ResolvedMethod(ValueTupleSupport.StructName(created) + "_New", genArgs.Length,
                        false, true, false, Enumerable.Repeat(false, genArgs.Length).ToArray(), false,
                        ResultKind: "vt:" + created);
                }
            }
            // tuple1 (Tuple): the STATIC factory System.Tuple.Create<T1..TN>(...)
            // -- the elements are the METHOD's generic arguments; the closed
            // Tuple`N instance name comes from the MethodSpec blob with the
            // System.Tuple` prefix. The generated Tuple`N struct has the SAME
            // layout/semantics as ValueTuple`N (the C# tuple syntax), so the
            // _New helper serves both.
            if (name == "Create" && genArgs.Length > 0 && owner == "System.Tuple")
            {
                var created = ValueTupleSupport.ClosedNameFromArgBytes(md, ms.Signature, genArgs.Length,
                    ValueTupleSupport.TupleDefPrefix);
                if (created != null)
                {
                    ValueTupleSupport.Require(created);
                    return new ResolvedMethod(ValueTupleSupport.StructName(created) + "_New", genArgs.Length,
                        false, true, false, Enumerable.Repeat(false, genArgs.Length).ToArray(), false,
                        ResultKind: "vt:" + created);
                }
            }
            // r77 fix: System.Tuple`N.get_Rest/get_Item* return Il2CppObject* (not int32_t)
            if (owner.StartsWith("System.Tuple`", StringComparison.Ordinal) &&
                (name == "get_Rest" || name.StartsWith("get_Item", StringComparison.Ordinal)))
            {
                return new ResolvedMethod(Sanitize(owner) + "_" + name, 0, true, false, false, Array.Empty<bool>(), false, false, null, false, null, false, false, false, null, false, null, null, null, false);
            }
            // P-D2 #2: GetFunctionPointerForDelegate<T>(T) routes through the
            // per-signature GfpS dispatcher (il2cpp_delegate_gfp_<hash> --
            // static single-cast delegates keep returning the raw methodPtr,
            // instance-bound delegates get a permanent strong-rooted slot thunk).
            // The delegate Invoke signature is resolved from the TRACKED
            // argument type (arg0Type -- StackFold objTypes); a signature that
            // cannot be resolved (e.g. a BCL generic delegate absent from the
            // input assembly metadata) falls through to the existing
            // icall_delegate_get_fn_ptr mapping below (static only, instance
            // stays LOUD at runtime -- the conservative baseline).
            if (owner == "System.Runtime.InteropServices.Marshal" && name == "GetFunctionPointerForDelegate")
            {
                var gfp = BuildDelegateGfpDispatch(md, arg0Type);
                if (gfp != null) return gfp;
            }
            // D-LINQC-1: thread the receiver/arg-type hints into the MethodSpec
            // BCL resolution. Before this, the generic operators (Enumerable.
            // Count<int32> etc.) resolved with receiverType/arg0Type == null, so
            // TryMapLinq could not see a ToList() result's tracked List`1 type
            // and always emitted the array cast -- a List receiver was mis-cast
            // to Il2CppArray* (a wrong count at runtime).
            var bcl = BclResolve(md, owner, name, mr.Signature, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type,
                genArgNames: genArgNames,
                // D-LIST-125: the MethodSpec path must carry the receiver's
                // instantiation name -- a generic method on a generic type
                // (List<T>.ConvertAll<TOut>) reaches here WITHOUT instName, so
                // TryMapList saw instTag == null and deferred (the hint-less
                // first pass), then fell to the "no BCL mapping" throw. The
                // MemberRef path (bcl2 below) already passes cppPrefix.
                instName: mr.Parent.Kind == HandleKind.TypeSpecification
                    ? GenericInstantiationName(md, (TypeSpecificationHandle)mr.Parent)
                    : null,
                arg2Type: arg2Type);
            if (bcl != null) return bcl;
            // M6: a MethodSpec on a USER-type member (MemberRef form) expands
            // only when the definition lives in this assembly (the generated
            // name must match the emitted function). Its static/instance
            // shape comes from the definition -- the name heuristic would
            // misclassify the static Id as instance (StackFold pops this).
            if (mr.Parent.Kind == HandleKind.TypeDefinition
                && FindMethodIsStatic(md, (TypeDefinitionHandle)mr.Parent, name) is bool defIsStatic)
            {
                EnsureInt32DefaultInstantiation(owner, name, genArgs);
                return ResolveMemberReference(md, (MemberReferenceHandle)ms.Method, knownTypes,
                    receiverType, receiverIsAddress, arg0Type, arg1Type, defIsStatic);
            }
            // impl-p0b G3: the GENERIC Marshal COM members (net48 declares
            // CreateAggregatedObject<T>(IntPtr, T)) reach this MethodSpec path,
            // which has no generic BCL arm -- route them back through the
            // Marshal domain table. The ps bytes come from the MethodSpec
            // signature; a VAR/MVAR parameter (0x13/0x1E) is the generic
            // argument slot and is accepted by the arm.
            if (owner == "System.Runtime.InteropServices.Marshal")
            {
                var (comCount, _, comPs) = RawSignature(md, mr.Signature);
                var comResolved = TryMapMarshal(owner, name, comPs, comCount, genArgs,
                    receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames);
                if (comResolved != null) return comResolved;
            }
            throw new NotSupportedException($"generic instantiation of {owner}.{name} has no BCL mapping in M5");
        }

        return ResolveMemberReference(md, (MemberReferenceHandle)handle, knownTypes,
            receiverType, receiverIsAddress, arg0Type, arg1Type);
    }

    //--------------------------------------------------------------------------
    // MethodDefinition -> the definition's generated name (M1/M4). Generic
    // method definitions (Id<T>) decode their MVAR signature to the "i"
    // encoding -- the SAME hash input a MethodSpec call site produces
    // (MethodSignatureCoder maps 0x13/0x1E both to "i"), so a concrete
    // instantiation binds to the emitted function.
    //--------------------------------------------------------------------------
    //--------------------------------------------------------------------------
    // Generated C++ function name for user methods (shared with the M6 tail-call
    // optimization): a single encoding
    //   {Sanitize(owner)}_{Sanitize(name)}_{SigHash(owner.name(paramTypes))}
    // Three sites must agree -- the method-body emission (CodeGenerator.MethodCppName),
    // the call-site resolution (ResolveMethodDefinition/MemberReference user path),
    // and the tail-call self-recursion detection (StackFold.ApplyTailCallLoop
    // compares ctx.MethodCppName against Resolved.CppName).
    //--------------------------------------------------------------------------
    public static string UserMethodCppName(string ownerFullName, string name, string paramTypes)
        => $"{Sanitize(ownerFullName)}_{Sanitize(name)}_{SigHash.Hash(ownerFullName + "." + name + "(" + paramTypes + ")")}";

    // D5: whether a method signature's RETURN element is a METHOD-level generic
    // parameter (0x1E MVAR). A SHARED method-level generic method renders an
    // MVAR return as the boxed object slot; the caller result must be a
    // reference (the shared clone's C++ return type is Il2CppObject*).
    private static bool MethodSignatureReturnsMvar(MetadataReader md, BlobHandle sigHandle)
    {
        var sig = md.GetBlobReader(sigHandle);
        var hdr = sig.ReadSignatureHeader();
        if (hdr.IsGeneric) sig.ReadCompressedInteger();
        sig.ReadCompressedInteger(); // param count
        return MethodSignatureCoder.SkipCustomModifiers(ref sig, sig.ReadByte()) == 0x1E;
    }

    private static ResolvedMethod ResolveMethodDefinition(MetadataReader md, MethodDefinitionHandle handle)
    {
        var m = md.GetMethodDefinition(handle);
        var name = md.GetString(m.Name);
        var ownerFullName = md.GetFullName(m.GetDeclaringType());
        var (paramCount, returnType, paramTypes, returnTypeName) = MethodSignatureCoder.Decode(md, m.Signature);
        var isInstance = (m.Attributes & System.Reflection.MethodAttributes.Static) == 0;
        // M4 Task 1: P/Invoke -- the C++ name is the native entry symbol
        // (extern "C" declaration emitted by the transpiler).
        var import = m.GetImport();
        if (!import.Module.IsNil)
        {
            var entry = md.GetString(import.Name);
            // P-D4 P1: an ordinal entry point (net48 EntryPoint="#N") cannot
            // be expressed -- '#' is not a valid C++ identifier (the old
            // emission produced uncompilable generated code) and plat_dl_sym
            // resolves by NAME only. Reject LOUDLY at resolution (the decl
            // emitter guards the declared-but-never-called path); full ordinal
            // support is deferred to P3.
            if (entry.StartsWith("#", StringComparison.Ordinal))
                throw new NotSupportedException(
                    $"P/Invoke EntryPoint='{entry}' (ordinal entry) is not supported: '#' is not a valid native symbol name in this transpiler (P-D4)");
            // QCall short-circuit fix: same-assembly QCall callees never
            // reach the MethodMap tables (MemberReference path only), so a
            // mapped QCall (e.g. Environment.GetProcessorCount) would emit a
            // naked undefined extern. Consult the map first; unmapped QCalls
            // keep the legacy naked-decl path below.
            var importModuleName = md.GetString(md.GetModuleReference(import.Module).Name);
            if (importModuleName.Equals("QCall", StringComparison.Ordinal))
            {
                var qmap = BclResolve(md, ownerFullName, name, m.Signature, null, null, false, null, null);
                if (qmap != null) return qmap;
            }
            var setLastError = ((int)import.Attributes & 0x40) != 0; // MethodImportAttributes.SetLastError
            // wf2 (winforms1): CharSet decoding -- MethodImportAttributes
            // CharSet mask = 0x06: 0x00 None, 0x02 Ansi, 0x04 Unicode,
            // 0x06 Auto. On Windows Auto resolves to the W (Unicode) entry.
            // A CharSet.Unicode P/Invoke must marshal string args as UTF-16
            // (char16_t*) -- the Win32 W-API reads UTF-16; passing the UTF-8
            // marshalled buffer misreads it (class-name corruption). The
            // "u16:System.String" encoding drives StackFold's utf16 alloc/free
            // and PinvokeParamList's const char16_t*.
            //
            // stransi: everything else (Ansi 0x02 AND None 0x00 -- net48
            // treats CharSet.None as Ansi on Windows) marshals string args as
            // SYSTEM ANSI code page (CP_ACP) byte strings, MEASURED on net48
            // v4.0.30319 with CP_ACP=936: U+4E2D -> [D6 D0], U+1F600 -> [3F
            // 3F]. This is a THIRD encoding ("a:System.String") rather than a
            // change to "r:System.String", because the latter also denotes the
            // plain managed-string encoding outside the P/Invoke arm (BCL
            // icalls, reflection, Environment).
            var charSet = (int)import.Attributes & 0x06;
            var utf16Strings = charSet is 0x04 or 0x06; // CharSetUnicode / CharSetAuto
            // Parameter-level [MarshalAs(UnmanagedType.*)] on a `string` param
            // OVERRIDES the import CharSet (measured net48 v4.0.30319:
            // CharSet.Unicode + LPStr -> CP_ACP bytes, CharSet.Ansi + LPWStr ->
            // UTF-16; docs/audit/b5-gaps.md section 35). Entry 0 means "no
            // blob" -> fall back to the import CharSet above.
            var paramNativeTypes = MetadataLoader.ReadParamNativeTypes(md, handle, paramCount);
            // byref-scalar: the Param-table `out` bits, in SIGNATURE order
            // (the emitter zero-initialises an out LOCAL at method entry --
            // net48 .locals-init; ref is not out, so a ref slot keeps its
            // definite-assignment value). Same face MetadataLoader decodes
            // for ParameterInfo.IsOut.
            bool[]? paramOutFlags = null;
            // array params: the Param-table `in` bits in SIGNATURE order. net48
            // struct-array marshalling copies in for default/[In]/[In,Out] and
            // copies back only for [Out]/[In,Out] (measured: probe-pinvoke-
            // array; default does NOT copy back). Primitive arrays ignore both
            // bits (pinned), so this only feeds the struct-array bridge.
            bool[]? paramInFlags = null;
            var outRows = new List<(int Seq, bool In, bool Out)>();
            foreach (var ph in m.GetParameters())
            {
                var pi = md.GetParameter(ph);
                outRows.Add((pi.SequenceNumber, ((int)pi.Attributes & 0x1) != 0, ((int)pi.Attributes & 0x2) != 0));
            }
            if (outRows.Count > 0)
            {
                // ECMA-335 II.22.26: SequenceNumber 0 is the RETURN VALUE row
                // (emitted by any `[return: MarshalAs(...)]`), and the argument
                // rows are 1..paramCount. Projecting by POSITION (the old
                // Take(paramCount) over a Seq-sorted list) shifted every bit by
                // one as soon as a return row existed -- e.g. an Ansi `out char`
                // inherited the return row's Out=false and generated the `ref`
                // copy-in path instead of the zeroing `out` path. Index by
                // SequenceNumber - 1 so the projection is shift-proof.
                var outArr = new bool[paramCount];
                var inArr = new bool[paramCount];
                var seenOut = new bool[paramCount];
                foreach (var row in outRows)
                {
                    if (row.Seq < 1 || row.Seq > paramCount) continue;
                    outArr[row.Seq - 1] = row.Out;
                    inArr[row.Seq - 1] = row.In;
                    seenOut[row.Seq - 1] = true;
                }
                // A parameter with NO Param row simply has no [In]/[Out]
                // attribute, so retaining the default false for it is correct;
                // only an entirely row-less method keeps the historical null.
                if (seenOut.Any(x => x))
                {
                    paramOutFlags = outArr;
                    paramInFlags = inArr;
                }
            }
            // ParamTypeNames = the RAW MethodSignatureCoder encodings (NOT
            // emitter cast codes): they drive the fold's P/Invoke string-arg
            // detection ("r:System.String" -> StringArgIndices -> cstr temps,
            // StackFold) and the emitter's "r:System.String" passthrough case
            // (EmitIcallCallArgs -- the pre-marshalled char* temp matches the
            // native const char* parameter). Int32 etc. encode to "i"/"l"/"d"
            // which the emitter's cast table maps to identity casts.
            // WF-M2 (2026-08-07): a VALUETYPE struct param encodes to
            // "V:<FullName>" (BYREF -> "B:V:<FullName>"). The registered
            // structs (il2cpp_pinvoke_struct.h) are translated to their
            // STABLE cast codes ("rect"/"point"/"msg" -- wfm2 report P4) so
            // EmitIcallCallArgs can dispatch on a small switch; the emitter
            // cases themselves are CG-FIX work (P3). Anything else keeps its
            // raw encoding (the emitter LOUD-rejects unknown cast codes, never
            // silently emitting).
            // Struct returns: the SAME shared decoder the extern "C"
            // declaration / dynamic-manifest signature use names the native
            // carrier. Without it a struct return fell to the int32_t default
            // on BOTH the static-direct wrapper (PinvokeRetType null) and the
            // result temp (ResultKind null), and the call site then projected
            // a field out of an int32_t. An ENUM return stays the int32
            // backing (its generated struct is 16 bytes and would flip the
            // ABI to a hidden sret pointer).
            var pinvokeStructRet = CodeGenerator.PinvokeReturnStructNameOfSignature(md, m.Signature);
            return new ResolvedMethod(entry, paramCount, false,
                returnType != SignatureTypeCode.Void, IsRefType(returnType), ParamRefFlags(paramTypes), false,
                IsPInvoke: true, ParamTypeNames: CodeGenerator.SplitTopLevel(paramTypes).Select((p, pIdx) =>
                    p == "r:System.String" ? PInvokeStringEncoding(paramNativeTypes, pIdx, utf16Strings, name)
                    // byref char: the CHAR SET picks the native cell (MEASURED:
                    // Ansi = 1-byte CP_ACP cell, Unicode/Auto = 2-byte UTF-16
                    // with NO conversion). The `out` bit is a SECOND axis on
                    // the Ansi side only: net48 zeroes its [Out] temp, while
                    // `ref` seeds it from the managed slot; Unicode `out`
                    // KEEPS the slot's prior value (measured), which the
                    // generic narrow_ref copy-in already reproduces. Three
                    // keys, dispatched by the call-site holder:
                    //   B:c        -> narrow_ref<uint16_t>   (Unicode, ref/out)
                    //   B:cansi    -> char_ansi_ref          (Ansi ref, copy-in)
                    //   B:cansiout -> char_ansi_out          (Ansi out, ZERO cell)
                    // refstr: a `ref string` / `out string` parameter is a
                    // POINTER TO the string pointer (MEASURED on net48; see
                    // b5-gaps section 40). The holder decodes the callee's
                    // value back into the managed slot, so the call site must
                    // know WHICH cell type to build. The import CharSet picks it:
                    //   B:rs    -> ansi CP_ACP bytes (char**)
                    //   B:rsu16 -> UTF-16 units      (char16_t**)
                    : p == "B:r:System.String" ? (utf16Strings ? "B:rsu16" : "B:rs")
                    : p == "B:c" ? (utf16Strings ? "B:c"
                        : paramOutFlags != null && pIdx < paramOutFlags.Length && paramOutFlags[pIdx]
                            ? "B:cansiout" : "B:cansi")
                    : PInvokeCastCode(p)).ToArray(),
                SetLastError: setLastError,
                // M4.5/P-D1 (result-width mirrors, GN-17 P0): the result kind
                // must mirror PinvokeReturnTypeCpp / StackFold.UserCallResultKind
                // for EVERY native width -- int64/uint64 -> "l" (int64_t),
                // float/double -> "d" (double), native intptr -> "ptr", and
                // fnptr -> "p" (void*). The old "IntPtr/UIntPtr only" mapping
                // left int64/double/float/uint64 returns null, so BOTH the
                // result temp AND the GN-17 il2cpp_pinvoke_call<Ret> wrapper
                // collapsed them to int32_t (pinvokewide 4000000001 -> a
                // -294967295 truncation after the 5eacaad3 wrapper wrap).
                // A same-assembly struct return carries "us:{CppName}" (the
                // P25b struct-slot convention), so a compiler temp holding the
                // result is declared as the generated struct instead of
                // int32_t (the int64 field then survives whole).
                ResultKind: pinvokeStructRet is { } structCpp && structCpp != "int32_t"
                    ? "us:" + structCpp
                    : returnType switch
                    {
                        SignatureTypeCode.IntPtr or SignatureTypeCode.UIntPtr => "ptr",
                        SignatureTypeCode.Int64 or SignatureTypeCode.UInt64 => "l",
                        SignatureTypeCode.Single or SignatureTypeCode.Double => "d",
                        SignatureTypeCode.FunctionPointer => "p",
                        // ptr-pinvoke: an unsafe pointer return rides the same
                        // void* result slot (int*/oid* -> full x64 width).
                        SignatureTypeCode.Pointer => "ptr",
                        _ => null,
                    },
                // GN-17 P0 (pinvokewide): the native C++ return type, so
                // il2cpp_pinvoke_call<Ret> carries the FULL native width
                // (deriving Ret from ResultKind narrows int64/double/float/
                // uint64 to int32_t -- the P0 regression). Mirrors
                // PinvokeReturnTypeCpp; a same-assembly struct return names
                // the generated struct here (the old null fell through to the
                // wrapper's int32_t default -- the static-direct defect), and
                // an enum return names "int32_t" explicitly.
                PinvokeRetType: pinvokeStructRet ?? PinvokeRetCpp(returnType),
                // P-D4: carry the [DllImport] library name so the call site
                // can route static vs dynamic (see the record field).
                PinvokeModule: importModuleName,
                // byref-scalar: the per-parameter out bits (see the record
                // field -- the emitter's out-local zero-init reads them).
                ParamOutFlags: paramOutFlags,
                ParamInFlags: paramInFlags,
                // [MarshalAs(UnmanagedType.AsAny)] object parameters (see the
                // record field). One bit per SIGNATURE slot.
                ParamAsAnyFlags: CodeGenerator.ReadParamAsAnyFlagsOf(md, m.Signature, paramCount),
                // char[] + CharSet.Ansi: the import CharSet picks between the
                // zero-copy UTF-16 bridge and the CP_ACP conversion holder.
                PInvokeUtf16Chars: utf16Strings,
                // [MarshalAs(UnmanagedType.LPArray, ArraySubType=...)] element
                // native types (see the record field). Looked up through THIS
                // MethodDef handle, not by signature: two overloads that differ
                // ONLY in their marshal attributes (e.g. `bool[]` vs
                // `[MarshalAs(LPArray, ArraySubType=U1)] bool[]`) share one
                // signature blob, so a signature search always returned the
                // first-declared one and silently gave every overload the
                // 4-byte default (measured while building pinvoke-boolarray).
                ParamArraySubTypes: MetadataLoader.ReadParamArraySubTypes(md, handle, paramCount));
        }
        // tuple1 (ValueTuple): a method DEFINITION returning a tuple (the
        // same-assembly call shape) must carry the struct result kind, exactly
        // like the MemberRef path above.
        var vtRetDef = ValueTupleSupport.ReturnTupleName(md, m.Signature);
        if (vtRetDef != null) ValueTupleSupport.Require(vtRetDef);
        return new ResolvedMethod(
            UserMethodCppName(ownerFullName, name, paramTypes),
            paramCount, false, returnType != SignatureTypeCode.Void,
            vtRetDef == null && IsRefType(returnType), ParamRefFlags(paramTypes), isInstance,
            // batch 177: a USER method returning IntPtr/UIntPtr must carry
            // "ptr" like the P/Invoke path (the caller temp is then declared
            // intptr_t -- a null ResultKind falls to the default int32_t and
            // truncates the 64-bit handle on x64).
            ResultKind: vtRetDef != null ? "vt:" + vtRetDef
                : returnType is SignatureTypeCode.IntPtr or SignatureTypeCode.UIntPtr ? "ptr" : null,
            // P25c (enprobe): a USER GetEnumerator returning the generic
            // iterator interface must carry the receiver hint -- the caller
            // stores the result into a local and the foreach MOVENEXT then
            // resolves through the NON-GENERIC System.Collections.IEnumerator
            // owner with that local as receiver. Without the ReturnTypeName the
            // receiver stays untracked, the receiver-hint re-resolve never
            // fires, and MoveNext falls to the generated-name path (undefined
            // symbol). The definition name (generics stripped) is what the
            // IEnumerator owner arm matches against.
            // floatfix: a USER method returning a GENERIC INSTANTIATION
            // (List<float> etc.) must ALSO carry the bare managed name so the
            // call result temp is objTypes-tracked -- the static-call source
            // hint (arg1Type for arity 2, the post-pop re-resolve for arity
            // >= 3) reads it and the List gate prefix-matches
            // "System.Collections.Generic.List`1". Without it a
            // MakeList().Aggregate(...) hid the List receiver and fell to the
            // array family with the List object cast to Il2CppArray* (the
            // items pointer read as a length).
            ReturnTypeName: IteratorInterfaceDefName(returnTypeName)
                ?? (returnType == SignatureTypeCode.GenericTypeInstance
                    ? (returnTypeName != null && returnTypeName.StartsWith("r:", StringComparison.Ordinal)
                        ? returnTypeName[2..]
                        : returnTypeName)
                    : null));
    }

    // G1 (C1): a multidim ARRAY accessor MemberRef -- the multidim indexer
    // reads/writes route to a rank-fixed runtime icall. Owner shape is the
    // "[<elemSuffix><rank>]" token (e.g. "[int2]" for int[,], "[int3]" for
    // int[,,]); element/rank are decoded from the token. Runtime surface
    // (runtime multidim support, GN-3 commit (2)):
    //   il2cpp::il2cpp_array_get_i4_<rank>d(Il2CppArray*, i, j, ...) -> elem
    //   il2cpp::il2cpp_array_set_i4_<rank>d(Il2CppArray*, i, j, ..., v) -> void
    // The receiver cast is "a" (get_Length precedent); the index args are
    // int32; Set's value arg is the last.
    // b5-gaps 13: the VALUE-ELEMENT families join the surface -- the owner
    // token's element decodes either to a known suffix or to a full type name
    // (the ReadM3MultidimArg 0x11 shape "[<fullname><rank>]", e.g.
    // "[System.DateTime2]"); the full name classifies through the same
    // conventions StackFold's allocation channel uses (dt/ts/dec/guid/dto +
    // the enum's UNDERLYING primitive). The typed accessors live in
    // il2cpp_array_md_vt.h (array.cpp); the narrow cells keep the int32
    // carrier on both sides, i8/f4/f8 keep their native width, and the
    // 8/16-byte value families return/take the runtime value structs.
    private static ResolvedMethod? TryMapMultidimAccessor(MetadataReader md, string owner, string name, int pc)
    {
        if (owner.Length < 3 || owner[0] != '[' || owner[^1] != ']') return null;
        var inner = owner[1..^1];
        // The element suffix is the longest known M3 suffix at the head; the
        // rest is the rank.
        string? elem = null; int rank = 0;
        foreach (var (s, w) in MdAccessorSuffixes)
        {
            if (inner.StartsWith(s, StringComparison.Ordinal) && s.Length > (elem?.Length ?? 0))
            {
                elem = s;
                rank = int.TryParse(inner[s.Length..], out var r) && r >= 1 ? r : 0;
            }
        }
        if (elem == null)
        {
            // b5-gaps 13: a VALUE element names its full type before the rank
            // digits ("[System.DateTime2]", "[Cases.E42]"). The glue is
            // AMBIGUOUS (a type name may itself end in a digit: "Cases.E4"
            // rank 2 == "Cases.E42"), so every split is tried -- the rank
            // digits are 1..2 wide (IL2CPP_MAX_ARRAY_RANK = 8) and the first
            // split that classifies to a value family wins. An
            // unclassifiable element (a user struct) keeps the null fallback
            // (the generated-name path / cmake LOUD -- the registered
            // residual).
            for (var digits = 1; digits <= 2 && digits < inner.Length; digits++)
            {
                if (!int.TryParse(inner[^digits..], out var r2) || r2 < 1 || r2 > 8) continue;
                if (MultidimValueElemFamily(md, inner[..^digits]) is { } family)
                {
                    elem = family;
                    rank = r2;
                    break;
                }
            }
            if (elem == null) return null;
        }
        if (rank == 0) return null;
        // The accessor FAMILY: the cell-kind suffix the runtime accessors are
        // named for, the Get result kind (null = the int32 carrier), and the
        // Set value cast ("" = the value rides unchanged; "l"/"d" the wide
        // primitives).
        var (cell, getResultKind, valueCast) = elem switch
        {
            "int" => ("i4", null, "i"),
            "bool" or "byte" => ("u1", null, "i"),
            "sbyte" => ("i1", null, "i"),
            "char" or "ushort" => ("u2", null, "i"),
            "short" => ("i2", null, "i"),
            "uint" => ("u4", null, "i"),
            "long" or "ulong" => ("i8", "l", "l"),
            "float" => ("f4", "d", "d"),
            "double" => ("f8", "d", "d"),
            "dt" => ("dt", "dt", ""),
            "ts" => ("ts", "ts", ""),
            // dec/guid: the PLAIN "dec"/"guid" kinds are the out-param icall
            // ABIs (the result slot is an explicit pointer parameter) -- the
            // multidim getters RETURN the value struct, so they use the
            // by-value kinds ("decv" new; "guidv" the impl-linqfix precedent).
            "dec" => ("dec", "decv", ""),
            "guid" => ("guid", "guidv", ""),
            "dto" => ("dto", "dto", ""),
            _ => ((string?)null, null, null),
        };
        if (cell == null) return null;
        // Get: pc == rank (the indices). Set: pc == rank + 1 (indices + value).
        // Casts: slot 0 is the RECEIVER (the multidim array, Il2CppObject* ->
        // "a"); slots 1..pc are the index/value slots (int32 -- the rank-fixed
        // accessor signatures take int32_t indices; the value slot carries
        // valueCast). The array is sized pc+1 so EVERY emitted slot is
        // covered (a shorter array falls back to raw passthrough for the
        // trailing value slot).
        if (name == "Get" && pc == rank)
        {
            var casts = Enumerable.Repeat("i", pc + 1).ToArray();
            casts[0] = "a"; // the receiver
            return I($"il2cpp::il2cpp_array_get_{cell}_{rank}d", pc, true, false, true, casts, getResultKind);
        }
        if (name == "Set" && pc == rank + 1)
        {
            var casts = Enumerable.Repeat("i", pc + 1).ToArray();
            casts[0] = "a"; // the receiver
            casts[pc] = valueCast ?? ""; // the stored value
            return I($"il2cpp::il2cpp_array_set_{cell}_{rank}d", pc, false, false, true, casts);
        }
        // b5-gaps 13: the THIRD multidim accessor -- `Address(i, j)` (the
        // managed array's byref-returning element-address method; csc emits
        // it for `arr[i,j] = new T(...)` -- the in-place ctor writes through
        // the ADDRESS). The result is the raw cell pointer (the same shape
        // the 1-D ldelema yields), carried as "ptr" (intptr_t).
        if (name == "Address" && pc == rank)
        {
            var casts = Enumerable.Repeat("i", pc + 1).ToArray();
            casts[0] = "a"; // the receiver
            return I($"il2cpp::il2cpp_array_md_elem_ptr_{rank}d", pc, true, false, true, casts, "ptr");
        }
        return null;
    }

    // b5-gaps 13: a multidim VALUE element full name -> the runtime accessor
    // family suffix. The same conventions as StackFold's allocation channel:
    // the five BCL value structs (dt/ts/dec/guid/dto) and an enum's
    // UNDERLYING primitive (the raw value__ signature byte; a BCL whitelist
    // enum TypeRef maps to the int32 carrier). A user struct answers null
    // (the LOUD residual).
    private static string? MultidimValueElemFamily(MetadataReader md, string fullName)
    {
        switch (fullName)
        {
            case "System.DateTime": return "dt";
            case "System.TimeSpan": return "ts";
            case "System.Guid": return "guid";
            case "System.Decimal": return "dec";
            case "System.DateTimeOffset": return "dto";
        }
        foreach (var handle in md.TypeDefinitions)
        {
            if (md.GetFullName(handle) != fullName) continue;
            var td = md.GetTypeDefinition(handle);
            var baseName = td.BaseType.Kind switch
            {
                HandleKind.TypeReference => md.GetFullName((TypeReferenceHandle)td.BaseType),
                HandleKind.TypeDefinition => md.GetFullName((TypeDefinitionHandle)td.BaseType),
                _ => null,
            };
            if (baseName != "System.Enum") return null; // a user struct
            foreach (var fieldHandle in td.GetFields())
            {
                var field = md.GetFieldDefinition(fieldHandle);
                if (md.GetString(field.Name) != "value__") continue;
                var sig = md.GetBlobReader(field.Signature);
                if (sig.ReadByte() != 0x06) return "int";
                return sig.ReadByte() switch
                {
                    0x02 => "bool",
                    0x03 => "char",
                    0x04 => "sbyte",
                    0x05 => "byte",
                    0x06 => "short",
                    0x07 => "ushort",
                    0x08 => "int",
                    0x09 => "uint",
                    0x0A => "long",
                    0x0B => "ulong",
                    _ => "int",
                };
            }
            return "int";
        }
        // Not a TypeDef of this assembly: a BCL enum TypeRef (the whitelist)
        // keeps the int32 carrier; anything else has no channel.
        return CodeGenerator.IsKnownBclEnumName(fullName) ? "int" : null;
    }

    // The M3 element suffix/width table for the multidim accessor owner
    // decode (int32-only accessor surface; the element width isn't needed for
    // the i4 accessor names -- the suffix table drives the rank parse).
    private static readonly (string Suffix, int Width)[] MdAccessorSuffixes =
    {
        ("bool", 1), ("char", 2), ("sbyte", 1), ("byte", 1),
        ("short", 2), ("ushort", 2), ("int", 4), ("uint", 4),
        ("long", 8), ("ulong", 8), ("float", 4), ("double", 8),
        ("string", IntPtr.Size), ("object", IntPtr.Size),
    };

    // P25c (yieldprobe/enprobe): a user method (e.g. GetEnumerator) whose
    // return type decodes to the generic iterator interface carries the
    // receiver hint for the foreach MoveNext re-resolve. The encoded name from
    // MethodSignatureCoder is "r:System.Collections.Generic.IEnumerator`1<i>"
    // (generics retained); strip the "r:" prefix and the "<...>" argument list
    // to the plain DEFINITION name ("System.Collections.Generic.IEnumerator`1")
    // -- the name the IEnumerator-owner arm + enum receiver dispatch matches.
    private static string? IteratorInterfaceDefName(string? encodedReturnTypeName)
    {
        if (encodedReturnTypeName == null) return null;
        var bare = encodedReturnTypeName.StartsWith("r:", StringComparison.Ordinal)
            ? encodedReturnTypeName[2..]
            : encodedReturnTypeName;
        var lt = bare.IndexOf('<');
        var def = lt >= 0 ? bare[..lt] : bare;
        return def is "System.Collections.Generic.IEnumerator`1" or "System.Collections.IEnumerator"
            ? def
            : null;
    }

    //--------------------------------------------------------------------------
    // MemberReference -> the generated-name path (M1/M3/M5): BCL table first,
    // then the ctor special cases, then the sanitized owner/name + signature
    // hash. isStaticOverride (M6) pins the static/instance shape from the
    // method DEFINITION (the MemberRef-form MethodSpec expansion). The default
    // shape comes from the signature header's HAS_THIS bit (0x20) -- the CLI
    // authority -- NOT the name (the old get_*/else name heuristic classified
    // instance getters like Delegate::get_Method as static and static
    // operators like op_Equality as instance, work order #44).
    //--------------------------------------------------------------------------
    private static ResolvedMethod ResolveMemberReference(MetadataReader md, MemberReferenceHandle handle,
        IReadOnlyList<TypeDef> knownTypes, string? receiverType, bool receiverIsAddress, string? arg0Type,
        string? arg1Type, bool? isStaticOverride = null)
    {
        var mr2 = md.GetMemberReference(handle);
        var mrName = md.GetString(mr2.Name);
        // varargs call site (ECMA-335 II.23.2.2): a MemberRef whose PARENT is a
        // MethodDefinition describes a CALL-SITE signature for that method (the
        // vararg call-site signature differs from the definition, so the IL
        // cannot use the MethodDef token directly -- e.g. `call vararg void
        // M(..., int32, string)`). The target identity is the definition, so
        // resolve it by MethodDef: the generated C++ name/ABI are the
        // definition's (fixed parameters only), while the fold and the emitter
        // read THIS MemberRef signature for the fixed/vararg split.
        if (mr2.Parent.Kind == HandleKind.MethodDefinition)
            return ResolveMethodDefinition(md, (MethodDefinitionHandle)mr2.Parent);
        var owner2 = ResolveOwnerFullName(md, mr2.Parent);

        var (pc, retType, pt, retTypeName) = MethodSignatureCoder.Decode(md, mr2.Signature);

        // G1 (C1): a multidim ARRAY accessor -- the multidim indexer
        // (`m[0,1]` -> int32_t[0...,0...]::Get(int32,int32)) or element write
        // (`m[1,1,0]=7` -> ::Set). The owner token is the element- AND
        // rank-aware "[<elem><rank>]" shape; the call routes to a rank-fixed
        // runtime multidim accessor (il2cpp_array_get_i4_<rank>d / _set_.
        // The receiver arrives as Il2CppObject* -> "a" cast (the get_Length
        // precedent); the indices are int32, the Set value is last.
        var mdAccessor = TryMapMultidimAccessor(md, owner2, mrName, pc);
        if (mdAccessor != null) return mdAccessor;

        // Tuple Rest/Item chain (8-tuple long chains): get_Rest always yields
        // a Tuple receiver (reference slot); get_ItemK yields the K-th
        // instantiation arg (int -> value, string/object/class -> reference).
        // The signature carries VAR (0x13) so the return kind cannot come
        // from retType -- decode the parent TypeSpec args instead.
        if (owner2.StartsWith("System.Tuple`", StringComparison.Ordinal) &&
            (mrName == "get_Rest" || mrName.StartsWith("get_Item", StringComparison.Ordinal)))
        {
            var isRef = true;
            string? resultKind = null;
            if (mrName.StartsWith("get_Item", StringComparison.Ordinal) &&
                mr2.Parent.Kind == HandleKind.TypeSpecification &&
                int.TryParse(mrName["get_Item".Length..], out var itemK) && itemK >= 1)
            {
                isRef = TupleItemIsReference(md, (TypeSpecificationHandle)mr2.Parent, itemK);
            }
            else if (mrName == "get_Rest" && mr2.Parent.Kind == HandleKind.TypeSpecification)
            {
                // The arity-8 Rest is a nested Tuple`1<...> VALUE (the C# tuple
                // syntax nests the 8th+ elements through TRest) -- return it by
                // value with the nested struct as the result kind so the
                // get_Item1/tostring chain on the result resolves.
                var restName = ValueTupleSupport.RestElementName(md, (TypeSpecificationHandle)mr2.Parent);
                // Only a nested TUPLE Rest (the C# 8th-slot nesting) is a value
                // struct; a primitive TRest (Tuple`8<int x8>) keeps the legacy
                // reference-slot answer (TupleRestChainTests).
                if (restName != null && ValueTupleSupport.IsValueTupleName(restName))
                {
                    ValueTupleSupport.Require(restName);
                    isRef = false;
                    resultKind = "vt:" + restName;
                }
            }
            return new ResolvedMethod($"{Sanitize(cppPrefixForTuple(md, mr2.Parent, owner2))}_{Sanitize(mrName)}",
                0, false, true, isRef, Array.Empty<bool>(), true, ResultKind: resultKind);
        }

        // D-ICMP-1 (icomparedeep): a callvirt whose declaring owner is the
        // mscorlib IComparable / IComparer INTERFACE. The interface has no
        // translated TypeDef (VirtualTarget / il2cpp_interface_dispatch cannot
        // resolve it -- GAPS.md D-ICMP-1), so with a KNOWN receiver concrete
        // type the call lowers to the runtime interface-dispatch entry
        // (il2cpp_icomparable_compare_to / il2cpp_icomparer_compare --
        // arraysort.h). The runtime resolves the receiver's method vtable slot
        // through the registered typeinfo, so the mapping is receiver-agnostic
        // and a first-pass arg0Type hint is as valid as the re-resolved
        // receiverType hint. The receiver hint must name a translated type that
        // actually declares the method -- a stale hint returns null and keeps
        // the generated-name path (loud undefined symbol downstream).
        if (owner2 is "System.IComparable" or "System.Collections.IComparer")
        {
            var ifaceMapped = TryMapComparerInterface(owner2, mrName, pc, knownTypes,
                receiverType ?? arg0Type);
            if (ifaceMapped != null) return ifaceMapped;
        }
        // RF-REFL: the STRUCTURAL comparison interfaces. A TUPLE receiver is
        // intercepted by the fold's tuple member handling (ValueTupleSupport's
        // per-element {T}_CompareTo / _CompareToComparer / _Equals helpers) --
        // the box of a ValueTuple is a passthrough (the tuple VALUE), so the
        // structural element-wise compare must be built at transpile time.
        // For a NON-tuple receiver (System.Tuple and any user structural
        // comparable) the call lowers to the IComparable / object-equality
        // dispatch (arraysort.cpp il2cpp_icomparable_compare_to /
        // il2cpp_object_equals): the receiver's own CompareTo / Equals override
        // IS the structural comparison for those types. The comparer / equality
        // comparer argument rides as a dropped slot (a custom comparer over a
        // non-tuple structural comparable is not honored -- documented).
        if (owner2 is "System.Collections.IStructuralComparable" && mrName == "CompareTo" && pc == 2)
            return I("il2cpp::il2cpp_icomparable_compare_to", pc, true, false, true,
                new[] { "", "", "drop" });
        if (owner2 is "System.Collections.IStructuralEquatable" && mrName == "Equals" && pc == 2)
            return I("il2cpp::runtime::icall_object_equals", pc, true, false, true,
                new[] { "", "", "drop" });

        // M3 generics: the C++ name PREFIX is the instantiation name
        // (Box_1_int), the HASH input is the definition name (Box`1) -- the
        // generated functions live under the instantiated type.
        string cppPrefix = owner2;
        string hashInput = owner2;
        if (mr2.Parent.Kind == HandleKind.TypeSpecification)
        {
            cppPrefix = GenericInstantiationName(md, (TypeSpecificationHandle)mr2.Parent);
            hashInput = owner2; // definition name (from ResolveOwnerFullName)
        }
        // tuple1 (ValueTuple): System.ValueTuple`N has NO TypeDef in the
        // translated assembly (a BCL TypeRef), so every member reference fell
        // to the phantom generated-name fallback (undefined symbol at link).
        // The struct + its member helpers are emitted by ValueTupleSupport, so
        // the resolver maps the three member families to those helpers:
        //   .ctor(args)                 -> struct field stores (emitter-side)
        //   ToString()                  -> {T}_ToString(self)
        //   GetHashCode()               -> {T}_GetHashCode(self)
        //   Equals(ValueTuple`N)        -> {T}_Equals(self, other)
        // Equals(object) stays on the Object path (boxing semantics).
        //
        // The STATIC factory ValueTuple.Create(...) arrives as a MethodSpec on
        // the ValueTuple`N DEFINITION; it is the same field-initialization
        // shape as the instance ctor, so it maps to the same helper.
        if (ValueTupleSupport.IsValueTupleName(owner2) && mrName == "Create" && pc == 0)
        {
            // ValueTuple.Create() -- the arity-0 factory returns the
            // System.ValueTuple 0-tuple by value (net48 h.zero:
            // GetHashCode() == 0). pc == 0 implies the non-generic 0-tuple.
            ValueTupleSupport.Require(ValueTupleSupport.ZeroName);
            return new ResolvedMethod(ValueTupleSupport.NewFn(ValueTupleSupport.ZeroName), 0, false, true, false,
                Array.Empty<bool>(), false, ResultKind: "vt:" + ValueTupleSupport.ZeroName);
        }
        if (ValueTupleSupport.IsValueTupleName(owner2) && mrName == "Create" && pc > 0)
        {
            // The non-MethodSpec shape (a direct call, no generic table) has no
            // element names -- LOUD rather than a guessed struct.
            throw new NotSupportedException(
                "System.ValueTuple.Create requires a generic method instantiation (no element type table at this call site)");
        }
        if (mr2.Parent.Kind == HandleKind.TypeSpecification
            && ValueTupleSupport.IsValueTupleName(cppPrefix))
        {
            ValueTupleSupport.Require(cppPrefix);
            var isTupleInstance = md.GetBlobReader(mr2.Signature).ReadSignatureHeader().IsInstance;
            // A user METHOD returning a tuple carries the struct as its result
            // kind ("vt:<closedName>") so the call-site temp is declared with
            // the struct type (not Il2CppObject*).
            var vtResultKind = "vt:" + cppPrefix;
            switch (mrName)
            {
                case "ToString" when pc == 0:
                    return new ResolvedMethod(ValueTupleSupport.ToStringFn(cppPrefix), 0, false, true, true,
                        new[] { true }, isTupleInstance, ParamTypeNames: new[] { "tupref" });
                case "GetHashCode" when pc == 0:
                    // GetHashCode returns int32 (a VALUE, not a managed
                    // reference) -- ReturnsRef must be false or the result slot
                    // is declared Il2CppObject* and every int32 store fails.
                    return new ResolvedMethod(ValueTupleSupport.GetHashCodeFn(cppPrefix), 0, false, true, false,
                        new[] { true }, isTupleInstance, ParamTypeNames: new[] { "tupref" });
                case "Equals" when pc == 1:
                    // Equals(ValueTuple`N) -> strong-typed structural helper.
                    if (SignatureArgIsSameTuple(md, mr2.Signature, cppPrefix))
                        return new ResolvedMethod(ValueTupleSupport.EqualsFn(cppPrefix), 1, false, true, false,
                            new[] { true, true }, isTupleInstance, ParamTypeNames: new[] { "tupref", "tupref" });
                    // Equals(object) -> boxed-value structural helper
                    // ({T}_EqualsObject(self: struct, other: Il2CppObject*)).
                    // net48 semantics: value equality; null/foreign family -> false.
                    if (SignatureArgIsObject(md, mr2.Signature))
                        return new ResolvedMethod(ValueTupleSupport.EqualsObjectFn(cppPrefix), 1, false, true, false,
                            new[] { true, false }, isTupleInstance, ParamTypeNames: new[] { "tupref", "vtobj" });
                    break;
                case "CompareTo" when pc == 1:
                    // IComparable<ValueTuple`N>.CompareTo -- the structural
                    // element-wise comparison generated by ValueTupleSupport
                    // ({T}_CompareTo). Only the strongly-typed overload exists
                    // on ValueTuple`N (the net48 CompareTo(object) is the
                    // ValueType default, answered by the Object domain).
                    if (SignatureArgIsSameTuple(md, mr2.Signature, cppPrefix))
                        return new ResolvedMethod(ValueTupleSupport.CompareToFn(cppPrefix), 1, false, true, false,
                            new[] { true, true }, isTupleInstance, ParamTypeNames: new[] { "tupref", "tupref" });
                    break;
                case ".ctor":
                    // The emitter lowers this to per-field stores (see
                    // CodeGenerator's vctor_ ValueTuple arm). ParamCount must
                    // stay the IL ctor's PARAMETER count -- the fold pops that
                    // many values before the emitter sees the receiver.
                    return new ResolvedMethod(ValueTupleSupport.StructName(cppPrefix) + "_ctor", pc, false, false,
                        false, Enumerable.Repeat(true, pc).ToArray(), isTupleInstance,
                        ParamTypeNames: Enumerable.Repeat("tupctor", pc).ToArray());
            }
            _ = vtResultKind;
        }

        // M5 BCL wiring: the big mapping table (Console/Math/Convert/Int32/
        // String/StringBuilder/Hashtable/Random/Environment/IO/GC/Array/...)
        // -- dispatched per-domain by the MethodMap.* partial files (see the
        // MethodMap convention block at the top of this file).
        // D-XMLW-1 (xmlwrite): arg1Type IS forwarded to the maps -- the
        // resolver's 7-arg contract documents it as "the tracked managed type
        // of the SECOND stack value", but the dispatch dropped it here, so a
        // two-argument static call's FIRST argument type never reached the
        // domain maps (XmlWriter.Create(StringBuilder, XmlWriterSettings) could
        // not tell the StringBuilder target from the settings -- the settings
        // is pushed LAST, so arg0Type sees it). The maps that consume it
        // (TryMapString Concat bothNumbers, TryMapXmlWriter Create) now receive
        // the real hint; nothing else reads it.
        // batch 160 (Task<long>): cppPrefix for a TypeSpec parent IS the
        // generic INSTANTIATION name ("System.Runtime.CompilerServices.
        // TaskAwaiter`1_int64") -- the Task domain dispatches the int64
        // result carrier on it (the definition-name owner alone cannot
        // distinguish Task<int> from Task<long> member calls).
        // GN-2 (Nullable): a System.Nullable`1<T> member call reaches here with
        // a TypeSpec parent, so the owner-keyed BCL dispatch below sees the
        // DEFINITION name "System.Nullable`1" but not the underlying T -- the
        // md-aware arm decodes T from the parent TypeSpec and returns the
        // synthetic marker WITH its slot kind (l/d/dec/dt/ts/guid/us:...).
        var nullableMr = TryMapNullableMember(md, mr2.Parent, mrName, pc);
        if (nullableMr != null) return nullableMr;

        // The generic KEY type of the parent instantiation (the Dictionary`2
        // tuple-key mapper derives the element kinds from it). null for a
        // non-generic parent.
        string? genericKeyTypeName = null;
        string? genericValueTypeName = null;
        if (mr2.Parent.Kind == HandleKind.TypeSpecification)
        {
            var specArgs = GenericInstantiationArgs(md, (TypeSpecificationHandle)mr2.Parent);
            if (specArgs is { Length: > 0 }) genericKeyTypeName = specArgs[0];
            if (specArgs is { Length: > 1 }) genericValueTypeName = specArgs[1];
        }
        var bcl2 = BclResolve(md, owner2, mrName, mr2.Signature, null, receiverType, receiverIsAddress, arg0Type, arg1Type,
            instName: mr2.Parent.Kind == HandleKind.TypeSpecification ? cppPrefix : null,
            keyTypeName: genericKeyTypeName, valueTypeName: genericValueTypeName);
        if (bcl2 != null) return bcl2;

        // M5 BCL wiring: System.Object::.ctor and BCL exception ctors stay
        // no-ops in the carrier model (M2/M3 + audit H8) -- must run BEFORE
        // the BCL table (the table does not map .ctor). The ctor's explicit
        // arguments (exception messages) are POPPED by the fold (paramCount)
        // but DROPPED at emission -- il2cpp_object_ctor_nop takes only this.
        if (owner2 == "System.Object" && mrName == ".ctor")
        {
            return new ResolvedMethod("il2cpp::runtime::il2cpp_object_ctor_nop", 0, false, false, false, Array.Empty<bool>(), true);
        }
        // D-ATTR-1 (2026-08-11): System.Attribute::.ctor -- a custom attribute
        // class (`class X : Attribute`) has an implicit `.ctor` whose first
        // instruction is `ldarg.0; call System.Attribute::.ctor`. Without a
        // mapping the call resolves to the mangled generated-name path
        // (System_Attribute__ctor_<hash> -- an undefined symbol, the BCL class
        // has no generated body). System.Attribute has no fields or behavior
        // beyond the object header, so the parameterless base ctor is the same
        // carrier no-op as System.Object::.ctor above (the runtime
        // il2cpp_object_ctor_nop takes only this_; the explicit ctor args, if
        // any, are popped by the fold and dropped at emission). The same shape
        // as the BCL exception ctor case below, but the "*Exception" suffix
        // rule does not match "System.Attribute".
        if (owner2 == "System.Attribute" && mrName == ".ctor")
        {
            return new ResolvedMethod("il2cpp::runtime::il2cpp_object_ctor_nop", 0, false, false, false, Array.Empty<bool>(), true);
        }
        if (mrName == ".ctor" && owner2.EndsWith("Exception", StringComparison.Ordinal)
            && !TypeLookup.Any(knownTypes, owner2))
        {
            var drops = CodeGenerator.SplitTopLevel(pt).Select(_ => "drop").ToArray();
            return new ResolvedMethod("il2cpp::runtime::il2cpp_object_ctor_nop", pc, false, false, false, ParamRefFlags(pt), true,
                ParamTypeNames: drops);
        }
        // 轮 213: the parameterless ctors of the attribute / event-placeholder
        // classes. net48's EventArgs() and FlagsAttribute() (and the static
        // Debugger's private .ctor) have no fields and no behaviour beyond the
        // object header -- the same carrier no-op as System.Object::.ctor above
        // (M2/M3 + audit H8). Without this the call resolves to a phantom
        // generated name (System_EventArgs__ctor_<hash>) that never links.
        if (owner2 is "System.EventArgs" or "System.FlagsAttribute"
                or "System.Diagnostics.Debugger"
            && mrName == ".ctor" && pc == 0)
        {
            return new ResolvedMethod("il2cpp::runtime::il2cpp_object_ctor_nop", 0, false, false, false,
                Array.Empty<bool>(), true);
        }

        // M1: resolve only known user-type methods (method names are sanitized:
        // .ctor/.cctor etc. are not valid C++ identifiers).
        // Hash input includes the parameter-type signature ({owner}.{name}({paramTypes}))
        // -- overloads are distinguished here.
        // Static/instance classification: signature header HAS_THIS bit (0x20) -- the
        // CLI authority (work order #44: Delegate::get_Method header 0x20 = instance
        // getter; op_Equality header 0x00 = static; the old name heuristic got both wrong).
        var isInstanceMr = isStaticOverride is bool s
            ? !s
            : md.GetBlobReader(mr2.Signature).ReadSignatureHeader().IsInstance;
        // tuple1 (ValueTuple): a USER method whose RETURN type is a tuple --
        // the GENERICINST return is normally a managed reference, so the
        // call-site temp would be Il2CppObject* and `return <struct>;` would
        // not compile. Override ReturnsRef and carry the struct as the result
        // kind ("vt:<closedName>", resolved by ExprKind / the declaration arm).
        var vtRet = ValueTupleSupport.ReturnTupleName(md, mr2.Signature);
        if (vtRet != null) ValueTupleSupport.Require(vtRet);
        return new ResolvedMethod(
            $"{Sanitize(cppPrefix)}_{Sanitize(mrName)}_{SigHash.Hash(hashInput + "." + mrName + "(" + pt + ")")}",
            pc, false, retType != SignatureTypeCode.Void,
            vtRet == null && IsRefType(retType), ParamRefFlags(pt), isInstanceMr,
            // batch 177: same user-method IntPtr/UIntPtr result-kind fix as
            // ResolveMethodDefinition -- the caller temp must be intptr_t.
            ResultKind: vtRet != null ? "vt:" + vtRet
                : retType is SignatureTypeCode.IntPtr or SignatureTypeCode.UIntPtr ? "ptr" : null,
            // floatfix: a USER method returning a GENERIC INSTANTIATION
            // (List<float> etc.) carries the bare managed name so the call
            // result temp is objTypes-tracked -- the static-call source hint
            // (arg1Type for arity 2, the post-pop re-resolve for arity >= 3)
            // reads it and the List gate prefix-matches
            // "System.Collections.Generic.List`1". Without it a
            // MakeList().Aggregate(...) hid the List receiver and fell to the
            // array family with the List object cast to Il2CppArray* (the
            // items pointer read as a length). Same contract as the
            // ResolveMethodDefinition arm above.
            ReturnTypeName: retType == SignatureTypeCode.GenericTypeInstance
                && retTypeName != null && retTypeName.StartsWith("r:", StringComparison.Ordinal)
                ? retTypeName[2..]
                : null,
            // P26 (bcldeep/charconv): the MemberReference fallthrough for an
            // EXTERNAL BCL owner is a PHANTOM generated name -- flag it so
            // StackFold.EmitCall REJECTS it loudly at the FINAL resolution
            // (the hint-less first pass must stay a silent DEFERRAL for the
            // receiver-typed re-resolve). User-defined owners (defined in the
            // input assembly) are real generated functions -- no flag.
            IsFictionalBclFallback: IsExternalBclOwner(md, owner2));
    }

    //--------------------------------------------------------------------------
    // M6: user generic methods expand by concrete type to the model's ONLY
    // generated instantiation -- T -> int32_t (the definition body transpiles
    // with T as int32_t; 0x08 i4 / 0x09 u4 share the int32 slot). Any other
    // generic argument has no generated function -- LOUD, self-identifying:
    // the message DECODES the offending argument type (0x0E -> "string"), pins
    // its position (argument #n -- a multi-arg instantiation Id<int,string>
    // must not report the valid int32 as the failure), retains the raw byte
    // for greppability, and names the supported instantiation set -- so a
    // future concrete-type expansion has a precise hook.
    //--------------------------------------------------------------------------
    private static void EnsureInt32DefaultInstantiation(string owner, string name, byte[] genArgs)
    {
        var offending = genArgs
            .Select((g, i) => (Byte: g, Index: i))
            .Where(a => a.Byte is not (0x08 or 0x09))
            .ToArray();
        if (offending.Length == 0) return;
        var bytes = string.Join(", ", offending.Select(o => $"0x{o.Byte:X2}"));
        var kinds = string.Join(", ", offending.Select(o => $"argument #{o.Index + 1} {GenericArgTypeName(o.Byte)} ({bytes})"));
        throw new NotSupportedException($"no BCL mapping: generic instantiation of {owner}.{name} with unsupported generic argument(s) [{bytes}] ({kinds}; M6 model generates only T->int32/uint32)");
    }

    // M6: generic instantiation argument type name for the loud (only the
    // dispatch byte reaches genArgs -- ReadParamByte consumes the trailing
    // CLASS/VAR/SZARRAY payload). Unknown bytes fall back to raw hex.
    private static string GenericArgTypeName(byte b) => b switch
    {
        0x08 => "int32",
        0x09 => "uint32",
        0x0E => "string",
        0x0A => "int64",
        0x0B => "uint64",
        0x0D => "double",
        0x02 => "bool",
        0x03 => "char",
        0x04 => "sbyte",
        0x05 => "byte",
        0x06 => "int16",
        0x07 => "uint16",
        0x11 => "valuetype",
        0x1C => "object",
        0x12 => "class",
        0x13 => "var(T)",
        0x1E => "mvar(T)",
        0x1D => "SZArray",
        _ => $"0x{b:X2}",
    };

    // M6: the definition's static/instance shape (the MemberRef-form MethodSpec
    // expansion needs it; the definition necessarily lives in this assembly
    // for the generated name to exist). null = no matching definition.
    private static bool? FindMethodIsStatic(MetadataReader md, TypeDefinitionHandle owner, string name)
    {
        foreach (var mh in md.GetTypeDefinition(owner).GetMethods())
        {
            var m = md.GetMethodDefinition(mh);
            if (md.GetString(m.Name) == name)
                return (m.Attributes & System.Reflection.MethodAttributes.Static) != 0;
        }
        return null;
    }

    //--------------------------------------------------------------------------
    // M5 BCL mapping table. Returns null when the owner/name has no mapping
    // (the caller falls through to the generated-name path -- or throws for
    // known-but-unwireable members, which MUST be loud).
    //--------------------------------------------------------------------------
    // P26 (bcldeep/charconv): the FINAL-resolution loud guard. StackFold calls
    // this after its receiver-hinted re-resolve (StackFold.cs:2415) -- the
    // moment at which a MemberReference can no longer be deferred. A
    // phantom-shaped result (generated-name fallback on an EXTERNAL BCL owner)
    // would emit a function that can never link: reject it here with a
    // self-identifying message instead of a late cmake "use of undeclared
    // identifier" failure.
    public static ResolvedMethod? RequireResolvable(MetadataReader? md, int token, ResolvedMethod? resolved,
        bool allowFictionalBclFallback = false)
    {
        if (!allowFictionalBclFallback && md != null && resolved is { IsFictionalBclFallback: true })
            throw new NotSupportedException(M5PhantomMessage(md, token));
        return resolved;
    }

    // Emitter-side variant: the call site may carry a fold-time resolution whose
    // originating token is no longer at hand, so the message is built from the
    // generated name instead of re-reading the MemberReference.
    public static ResolvedMethod? RequireResolvable(ResolvedMethod? resolved)
    {
        if (resolved is { IsFictionalBclFallback: true })
            throw new NotSupportedException(
                $"{resolved.CppName}: not wired in M5 (BCL owner has no mapping arm and is not defined in the input assembly -- a phantom generated-name call would never link)");
        return resolved;
    }

    private static string M5PhantomMessage(MetadataReader md, int token)
    {
        var mr = md.GetMemberReference(MetadataTokens.MemberReferenceHandle(token));
        var name = md.GetString(mr.Name);
        var owner = mr.Parent.Kind switch
        {
            HandleKind.TypeDefinition => md.GetFullName((TypeDefinitionHandle)mr.Parent),
            HandleKind.TypeReference => md.GetFullName((TypeReferenceHandle)mr.Parent),
            _ => "unknown-owner",
        };
        return $"{owner}::{name}: not wired in M5 (BCL owner has no mapping arm and is not defined in the input assembly -- a phantom generated-name call would never link)";
    }

    public static ResolvedMethod? BclResolve(MetadataReader md, string owner, string name, BlobHandle sigHandle,
        byte[]? genArgs, string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type = null,
        string[]? genArgNames = null, string? instName = null, string? keyTypeName = null,
        string? valueTypeName = null, string? arg2Type = null)
    {
        try
        {
            var r = BclResolveCore(md, owner, name, sigHandle, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type,
                genArgNames, instName, keyTypeName, valueTypeName, arg2Type);
            if (r == null && IsInternalRuntimeOwner(owner))
            {
                // 方向 A：icall/qcall 内部运行时调用，il2cpp AOT 同步完成模型中不可表示。
                // 无论 receiverType 是否为 null，均抛 LOUD whitelist，避免生成永不链接的 phantom 符号。
                // 61 个 owner 源自 probe22.tsv icall:unmapped=264 + qcall:unmapped=99（[READ:tools/audit/IcallWiringProbe/Program.cs:116-206]）。
                throw new NotSupportedException($"{owner}::{name}: not wired in M5 (internal runtime icall/qcall, no AOT surface; receiverType='{receiverType ?? "<null>"}' arg0Type='{arg0Type ?? "<null>"}')");
            }
            if (r == null && IsExternalBclOwner(md, owner) && receiverType != null)
            {
                // P26 (bcldeep): the generated-name fallback for an EXTERNAL
                // BCL owner is a PHANTOM -- the input assembly never defines
                // System.* types, so the generated C++ function can never
                // exist and the cmake build fails with "use of undeclared
                // identifier System_Xxx_<hash>" AFTER the transpile. That
                // silent-late-failure must be a LOUD early gap instead.
                //
                // charconv G2 (P26 QA): the throw must NOT fire on a hint-less
                // FIRST pass -- the ReceiverType==null pass is the DEFERRAL
                // contract of the Encoding/Data/Dictionary/Hash/TimeZone/
                // ValueType mappers ("if (receiverType == null) return null"),
                // which StackFold re-resolves with the tracked receiver at
                // StackFold.cs:2415. A receiver-typed attempt that still comes
                // back null is a REAL gap: throw here. A hint-less final that
                // stays unresolved is rejected by StackFold's
                // RequireResolvable (IsFictionalBclFallback) instead.
                throw new NotSupportedException($"{owner}::{name}: not wired in M5 (BCL owner has no mapping arm and is not defined in the input assembly -- a phantom generated-name call would never link; receiverType='{receiverType ?? "<null>"}' arg0Type='{arg0Type ?? "<null>"}')");
            }
            return r;
        }
        catch (NotSupportedException ex)
        {
            // M5 wiring: every wiring gap must be LOUD and self-identifying.
            throw new NotSupportedException($"{owner}::{name}: {ex.Message}");
        }
    }

    // Whether a TypeDef full name is a translated USER value type (direct base
    // System.ValueType, NOT System.Enum). Used to route a constrained
    // Object::GetHashCode on a user struct to the ValueType domain (the
    // first-instance-field classification); every translated class / enum /
    // BCL type (absent from the TypeDef table) answers false.
    private static bool IsTranslatedUserValueType(MetadataReader md, string? name)
    {
        if (name == null) return false;
        foreach (var tdh in md.TypeDefinitions)
        {
            if (md.GetFullName(tdh) != name) continue;
            var baseType = md.GetTypeDefinition(tdh).BaseType;
            if (baseType.IsNil) return false;
            var baseName = baseType.Kind switch
            {
                HandleKind.TypeReference => md.GetFullName((TypeReferenceHandle)baseType),
                HandleKind.TypeDefinition => md.GetFullName((TypeDefinitionHandle)baseType),
                _ => null
            };
            return baseName == "System.ValueType";
        }
        return false;
    }

    // strwloud2: whether a tracked receiver full name denotes an INTERFACE
    // (BCL or user). An interface-typed receiver's Object::ToString is a
    // virtual dispatch to the actual object, so the interface arm maps it to
    // icall_object_to_string (klass dispatch). BCL interfaces follow the
    // System.I<Uppercase> naming convention; user interfaces are TypeDefs
    // with the Interface flag.
    private static bool IsBclInterfaceName(string? name)
    {
        if (name == null) return false;
        // "System.I" is 8 chars (S-y-s-t-e-m-.-I, indices 0-7); the interface
        // name itself starts at index 8. "System.IFormattable" /
        // "System.IFormatProvider" / "System.IConvertible" /
        // "System.IComparable`1" ... -- that char must be uppercase (a concrete
        // "System.Int32"/"System.Int64" receiver never matches: index 8 is 'n').
        // System.IO.StringWriter / System.IO.FileStream (BCL NAMESPACES beginning
        // "System.IO") also match "System.I"+uppercase -- exclude the "System.IO." /
        // "System.IKeyword."-style namespace shape so real classes are never
        // misrouted to the interface arm (iofmt regression: StringWriter::ToString
        // was hijacked to icall_object_to_string).
        if (name.Length < 9 || !name.StartsWith("System.I", StringComparison.Ordinal)) return false;
        // System.IO.StringWriter etc.: BCL NAMESPACES begin "System.I" too --
        // exclude so real classes never hit the interface arm (iofmt regression).
        if (name.StartsWith("System.IO", StringComparison.Ordinal)) return false;
        return char.IsUpper(name[8]);
    }

    // enumdeep (M7R2): a TRANSLATED USER ENUM type (BaseType == System.Enum).
    // The receiver-typed Object::ToString dispatch needs to distinguish an enum
    // receiver (the MemberRef owner is System.Object; TryMapObject's ToString
    // receiver list has no enum entry) so it can lower to the runtime
    // il2cpp_enum_to_string -- the klass descriptor chosen via
    // PrependTypeClass, which the constrained. StackFold arm composes.
    private static bool IsTranslatedUserEnum(MetadataReader md, string? name)
    {
        if (name == null) return false;
        foreach (var tdh in md.TypeDefinitions)
        {
            if (md.GetFullName(tdh) != name) continue;
            var baseType = md.GetTypeDefinition(tdh).BaseType;
            if (baseType.IsNil) return false;
            var baseName = baseType.Kind switch
            {
                HandleKind.TypeReference => md.GetFullName((TypeReferenceHandle)baseType),
                HandleKind.TypeDefinition => md.GetFullName((TypeDefinitionHandle)baseType),
                _ => null
            };
            return baseName == "System.Enum";
        }
        return false;
    }

    // Is this owner a BCL type the input assembly NEVER defines (there is no
    // TypeDefinition for it -> the generated-name fallback would be a phantom)?
    // EXEMPTIONS: System.Object / System.ValueType (their virtual members are
    // re-resolved by StackFold with the receiver's tracked type AFTER a null
    // first pass); the BCL DELEGATE families (Func`/Action`/Converter`/... --
    // their .ctors are consumed by StackFold's EmitNewObj delegate path, which
    // needs the raw resolution to proceed). The guard must not pre-empt either.
    // The ONE list of BCL delegate types. StackFold's IsDelegateType and this
    // class's IsExternalBclOwner both need it, and keeping two copies let them
    // drift: the bare System.Action and ten other families were added to one
    // and not the other, so `new AsyncCallback(...)` emitted an undefined
    // __ctor_<hash>. Both callers now ask this method.
    //
    // A delegate type is not a callable member -- it has no MethodMap arm -- so
    // a .ctor on one must ride StackFold's EmitNewObj delegate path
    // (il2cpp_delegate_new), never the reference-alloc path.

    // The BCL delegate types, for the arms that have NO ctor token and
    // therefore cannot use IsDelegateCtorSignature: a delegate's Invoke.
    // A hardcoded list is only sound here because it is complete and
    // checked -- tools/audit/bcl_delegate_gate.py re-derives this set from
    // mscorlib+System.dll metadata and fails on any hole or dead entry, and
    // runs in CI (step 3.73). The newobj arm does NOT use this list: it
    // decides from the ctor signature, which covers every delegate the
    // user assembly can name.
    public static bool IsBclDelegateType(string? fullName)
    {
        if (fullName == null) return false;
        return fullName.StartsWith("System.Action`", StringComparison.Ordinal)
            || fullName.StartsWith("System.Comparison`", StringComparison.Ordinal)
            || fullName.StartsWith("System.Converter`", StringComparison.Ordinal)
            || fullName.StartsWith("System.EventHandler`", StringComparison.Ordinal)
            || fullName.StartsWith("System.Func`", StringComparison.Ordinal)
            || fullName.StartsWith("System.Predicate`", StringComparison.Ordinal)
            || fullName.StartsWith("System.Runtime.CompilerServices.ConditionalWeakTable`", StringComparison.Ordinal)
            || fullName == "Microsoft.Win32.NativeMethods+ConHndlr"
            || fullName == "Microsoft.Win32.NativeMethods+WndProc"
            || fullName == "Microsoft.Win32.PowerModeChangedEventHandler"
            || fullName == "Microsoft.Win32.SessionEndedEventHandler"
            || fullName == "Microsoft.Win32.SessionEndingEventHandler"
            || fullName == "Microsoft.Win32.SessionSwitchEventHandler"
            || fullName == "Microsoft.Win32.TimerElapsedEventHandler"
            || fullName == "Microsoft.Win32.UserPreferenceChangedEventHandler"
            || fullName == "Microsoft.Win32.UserPreferenceChangingEventHandler"
            || fullName == "System.Action"
            || fullName == "System.AppDomainInitializer"
            || fullName == "System.AssemblyLoadEventHandler"
            || fullName == "System.AsyncCallback"
            || fullName == "System.Collections.Specialized.NotifyCollectionChangedEventHandler"
            || fullName == "System.ComponentModel.AddingNewEventHandler"
            || fullName == "System.ComponentModel.AsyncCompletedEventHandler"
            || fullName == "System.ComponentModel.CancelEventHandler"
            || fullName == "System.ComponentModel.CollectionChangeEventHandler"
            || fullName == "System.ComponentModel.Design.ActiveDesignerEventHandler"
            || fullName == "System.ComponentModel.Design.ComponentChangedEventHandler"
            || fullName == "System.ComponentModel.Design.ComponentChangingEventHandler"
            || fullName == "System.ComponentModel.Design.ComponentEventHandler"
            || fullName == "System.ComponentModel.Design.ComponentRenameEventHandler"
            || fullName == "System.ComponentModel.Design.DesignerEventHandler"
            || fullName == "System.ComponentModel.Design.DesignerTransactionCloseEventHandler"
            || fullName == "System.ComponentModel.Design.Serialization.ResolveNameEventHandler"
            || fullName == "System.ComponentModel.Design.ServiceCreatorCallback"
            || fullName == "System.ComponentModel.DoWorkEventHandler"
            || fullName == "System.ComponentModel.HandledEventHandler"
            || fullName == "System.ComponentModel.ListChangedEventHandler"
            || fullName == "System.ComponentModel.ProgressChangedEventHandler"
            || fullName == "System.ComponentModel.PropertyChangedEventHandler"
            || fullName == "System.ComponentModel.PropertyChangingEventHandler"
            || fullName == "System.ComponentModel.RefreshEventHandler"
            || fullName == "System.ComponentModel.RunWorkerCompletedEventHandler"
            || fullName == "System.Configuration.SettingChangingEventHandler"
            || fullName == "System.Configuration.SettingsLoadedEventHandler"
            || fullName == "System.Configuration.SettingsSavingEventHandler"
            || fullName == "System.ConsoleCancelEventHandler"
            || fullName == "System.CrossAppDomainDelegate"
            || fullName == "System.Diagnostics.DataReceivedEventHandler"
            || fullName == "System.Diagnostics.EntryWrittenEventHandler"
            || fullName == "System.EventHandler"
            || fullName == "System.IO.ErrorEventHandler"
            || fullName == "System.IO.FileSystemEventHandler"
            || fullName == "System.IO.Ports.SerialDataReceivedEventHandler"
            || fullName == "System.IO.Ports.SerialErrorReceivedEventHandler"
            || fullName == "System.IO.Ports.SerialPinChangedEventHandler"
            || fullName == "System.IO.RenamedEventHandler"
            || fullName == "System.Net.AuthenticationSchemeSelector"
            || fullName == "System.Net.BindIPEndPoint"
            || fullName == "System.Net.DownloadDataCompletedEventHandler"
            || fullName == "System.Net.DownloadProgressChangedEventHandler"
            || fullName == "System.Net.DownloadStringCompletedEventHandler"
            || fullName == "System.Net.HttpContinueDelegate"
            || fullName == "System.Net.HttpListener+ExtendedProtectionSelector"
            || fullName == "System.Net.Mail.SendCompletedEventHandler"
            || fullName == "System.Net.NetworkInformation.NetworkAddressChangedEventHandler"
            || fullName == "System.Net.NetworkInformation.NetworkAvailabilityChangedEventHandler"
            || fullName == "System.Net.NetworkInformation.PingCompletedEventHandler"
            || fullName == "System.Net.OpenReadCompletedEventHandler"
            || fullName == "System.Net.OpenWriteCompletedEventHandler"
            || fullName == "System.Net.Security.LocalCertificateSelectionCallback"
            || fullName == "System.Net.Security.RemoteCertificateValidationCallback"
            || fullName == "System.Net.UploadDataCompletedEventHandler"
            || fullName == "System.Net.UploadFileCompletedEventHandler"
            || fullName == "System.Net.UploadProgressChangedEventHandler"
            || fullName == "System.Net.UploadStringCompletedEventHandler"
            || fullName == "System.Net.UploadValuesCompletedEventHandler"
            || fullName == "System.Net.WriteStreamClosedEventHandler"
            || fullName == "System.Reflection.MemberFilter"
            || fullName == "System.Reflection.ModuleResolveEventHandler"
            || fullName == "System.Reflection.TypeFilter"
            || fullName == "System.ResolveEventHandler"
            || fullName == "System.Runtime.CompilerServices.RuntimeHelpers+CleanupCode"
            || fullName == "System.Runtime.CompilerServices.RuntimeHelpers+TryCode"
            || fullName == "System.Runtime.InteropServices.ObjectCreationDelegate"
            || fullName == "System.Runtime.Remoting.Contexts.CrossContextDelegate"
            || fullName == "System.Runtime.Remoting.Messaging.HeaderHandler"
            || fullName == "System.Runtime.Remoting.Messaging.MessageSurrogateFilter"
            || fullName == "System.Text.RegularExpressions.MatchEvaluator"
            || fullName == "System.Threading.ContextCallback"
            || fullName == "System.Threading.IOCompletionCallback"
            || fullName == "System.Threading.ParameterizedThreadStart"
            || fullName == "System.Threading.SendOrPostCallback"
            || fullName == "System.Threading.ThreadExceptionEventHandler"
            || fullName == "System.Threading.ThreadStart"
            || fullName == "System.Threading.TimerCallback"
            || fullName == "System.Threading.WaitCallback"
            || fullName == "System.Threading.WaitOrTimerCallback"
            || fullName == "System.Timers.ElapsedEventHandler"
            || fullName == "System.UnhandledExceptionEventHandler";
    }

    private static bool IsExternalBclOwner(MetadataReader md, string owner)
    {
        if (owner != "System" && !owner.StartsWith("System.", StringComparison.Ordinal)
            && !owner.StartsWith("Microsoft.", StringComparison.Ordinal))
            return false;
        if (owner is "System.Object" or "System.ValueType")
            return false;

        foreach (var tdh in md.TypeDefinitions)
        {
            var full = md.GetFullName(tdh);
            if (full == owner)
                return false;
        }
        return true;
    }

    // 方向 A：icall/qcall 内部运行时调用 owner 白名单。
    // 61 个 owner 源自 probe22.tsv icall:unmapped=264 + qcall:unmapped=99（[READ:tools/audit/IcallWiringProbe/Program.cs:116-206]）。
    // 这些 owner 在 il2cpp AOT 同步完成模型中无对应运行时表面，统一抛 LOUD whitelist，避免生成永不链接的 phantom 符号。
    // 已在 BclResolveCore switch 中拥有独立 case 的 owner（如 System.Reflection.RuntimeAssembly line 4246）不走 default，不受此方法影响。
    private static bool IsInternalRuntimeOwner(string owner)
    {
        return owner switch
        {
            "Microsoft.Runtime.Hosting.IClrStrongName" => true,
            "Microsoft.Runtime.Hosting.IClrStrongNameUsingIntPtr" => true,
            "Microsoft.Win32.OAVariantLib" => true,
            "Microsoft.Win32.SafeHandles.SafePEFileHandle" => true,
            "System.Array" => true,
            "System.BCLDebug" => true,
            "System.Buffer" => true,
            "System.Console" => true,
            "System.Currency" => true,
            "System.DateTime" => true,
            "System.Decimal" => true,
            "System.Delegate" => true,
            "System.Diagnostics.StackTrace" => true,
            "System.Enum" => true,
            "System.Environment" => true,
            "System.IO.__ConsoleStream" => true,
            "System.IO.IsolatedStorage.SafeIsolatedStorageFileHandle" => true,
            "System.Mda" => true,
            "System.Reflection.CustomAttribute" => true,
            "System.Reflection.CustomAttributeEncodedArgument" => true,
            "System.Reflection.Emit.TypeNameBuilder" => true,
            "System.Reflection.LoaderAllocatorScout" => true,
            "System.Reflection.MetadataImport" => true,
            "System.Reflection.PseudoCustomAttribute" => true,
            "System.Reflection.RtFieldInfo" => true,
            "System.Reflection.RuntimeAssembly" => true,
            "System.Reflection.RuntimeModule" => true,
            "System.Reflection.SecurityContextFrame" => true,
            "System.Resources.ManifestBasedResourceGroveler" => true,
            "System.Runtime.CompilerServices.JitHelpers" => true,
            "System.Runtime.CompilerServices.RuntimeHelpers" => true,
            "System.Runtime.InteropServices.WindowsRuntime.RuntimeClass" => true,
            "System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferHelper" => true,
            "System.RuntimeMethodHandle" => true,
            "System.RuntimeType" => true,
            "System.SafeTypeNameParserHandle" => true,
            "System.Security.Cryptography.SafeHashHandle" => true,
            "System.Security.Cryptography.SafeKeyHandle" => true,
            "System.Security.Cryptography.SafeProvHandle" => true,
            "System.Security.Cryptography.X509Certificates.SafeCertContextHandle" => true,
            "System.Security.Cryptography.X509Certificates.SafeCertStoreHandle" => true,
            "System.Security.FrameSecurityDescriptor" => true,
            "System.Security.Permissions.FileIOAccess" => true,
            "System.Security.Policy.AssemblyEvidenceFactory" => true,
            "System.Security.Util.Config" => true,
            "System.Security.Util.StringExpressionSet" => true,
            "System.Security.Util.URLString" => true,
            "System.Signature" => true,
            "System.SizedReference" => true,
            "System.String" => true,
            "System.StubHelpers.DateMarshaler" => true,
            "System.StubHelpers.EventArgsMarshaler" => true,
            "System.StubHelpers.InterfaceMarshaler" => true,
            "System.StubHelpers.MngdHiddenLengthArrayMarshaler" => true,
            "System.StubHelpers.MngdNativeArrayMarshaler" => true,
            "System.StubHelpers.MngdRefCustomMarshaler" => true,
            "System.StubHelpers.MngdSafeArrayMarshaler" => true,
            "System.StubHelpers.ObjectMarshaler" => true,
            "System.StubHelpers.StubHelpers" => true,
            "System.StubHelpers.UriMarshaler" => true,
            "System.StubHelpers.ValueClassMarshaler" => true,
            "System.StubHelpers.WinRTTypeNameConverter" => true,
            "System.Text.Normalization" => true,
            "System.Threading.Interlocked" => true,
            "System.Threading.Monitor" => true,
            "System.Threading.RegisteredWaitHandleSafe" => true,
            "System.Threading.TimerQueue" => true,
            "System.TimeSpan" => true,
            "System.TypeNameParser" => true,
            "System.Utf8String" => true,
            "System.Variant" => true,
            _ => false,
        };
    }

    //--------------------------------------------------------------------------
    // BCL domain dispatch. ONE case line per MethodMap.<Domain>.cs file.
    // WIRING AGENTS: add a mapping by (1) creating MethodMap.<Domain>.cs with
    // TryMap<Domain> (uniform signature, template in any MethodMap file) and
    // (2) appending ONE case line below, before `default:`. Multi-owner
    // domains share one case (stacked labels); Format must be tried BEFORE
    // ValueType for the numeric owners (the `??` fallback below).
    //--------------------------------------------------------------------------
    private static ResolvedMethod? BclResolveCore(MetadataReader md, string owner, string name, BlobHandle sigHandle,
        byte[]? genArgs, string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type,
        string[]? genArgNames = null, string? instName = null, string? keyTypeName = null,
        string? valueTypeName = null, string? arg2Type = null)
    {
        var (count, ret, ps) = RawSignature(md, sigHandle);
        // excmsg: the Argument*Exception family resolves through the EXCEPTION
        // domain (MethodMap.Exception.cs) for EVERY member -- Message and
        // ParamName split on the RECEIVER shape there (catch carrier vs a
        // constructed instance), and the ctors map by (owner, param types).
        // The old blanket intercepts here routed every receiver to the
        // catch-carrier reads (thread-local paramName / __il2cpp_ex message),
        // which is a phantom outside a catch block and a silent wrong value on
        // a constructed instance.
        if (owner is "System.ArgumentException" or "System.ArgumentNullException"
            or "System.ArgumentOutOfRangeException" or "System.SystemException"
            // Every OTHER exception type too: the runtime models the message,
            // the inner exception and HResult by OBJECT IDENTITY on a side
            // table, so the concrete type never mattered to it -- only this
            // dispatch did. Without this, `new InvalidOperationException(
            // "boom").Message` fell through to the external-BCL LOUD guard,
            // because the input assembly never defines System.* types and the
            // phantom {Type}_get_Message symbol cannot link. A System.* name
            // ending in "Exception" is in this domain by construction.
            || (owner.Length > 7 && owner.StartsWith("System.", StringComparison.Ordinal)
                && owner.EndsWith("Exception", StringComparison.Ordinal)))
        {
            return TryMapException(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type,
                MethodSignatureCoder.Decode(md, sigHandle).ParamTypes);
        }
        // DateTimeOffset arithmetic overloads (Add(TimeSpan) vs the DateTime
        // operand forms; Subtract(TimeSpan) vs Subtract(DateTimeOffset)) carry
        // two valuetype parameter bytes (0x11) and cannot be told apart from
        // ps alone -- the decoded parameter-type text disambiguates.
        var dtoParamTypes = owner == "System.DateTimeOffset"
            ? MethodSignatureCoder.Decode(md, sigHandle).ParamTypes
            : null;
        // DateTime.Subtract(TimeSpan) vs Subtract(DateTime) share the same
        // VALUETYPE parameter byte (0x11) -- the decoded parameter-type text
        // disambiguates (the DateTimeOffset precedent above).
        var dtParamTypes = owner == "System.DateTime"
            ? MethodSignatureCoder.Decode(md, sigHandle).ParamTypes
            : null;
        // SortedList: the (IComparer) / (IDictionary) / (IComparer,int) /
        // (IDictionary,IComparer) ctor overloads all carry CLASS parameter
        // bytes (0x12) -- the decoded parameter-type text ("r:System.Collections.
        // IComparer" vs "r:System.Collections.IDictionary") is the authoritative
        // discriminator (the SortedSetParamDefName precedent).
        string? sortedListParamTypes = owner == "System.Collections.SortedList"
            ? MethodSignatureCoder.Decode(md, sigHandle).ParamTypes
            : null;
        // LOUD P0-19: System.Math's decimal overloads. A decimal PARAMETER
        // (ldarg) is not tracked by StackFold's objTypes, so arg0Type stays
        // null and the 0x11 signature byte alone cannot name the type
        // (DateTime/enum/user structs share it). The DECODED parameter text
        // ("V:System.Decimal") is the authoritative signature key: fill the
        // hint for value-type parameters only, leaving primitive params
        // untracked (their maps never consult it).
        if (owner == "System.Math")
        {
            var mathParams = MethodSignatureCoder.Decode(md, sigHandle).ParamTypes.Split(',');
            if (arg0Type == null && mathParams.Length >= 1
                && mathParams[0].StartsWith("V:", StringComparison.Ordinal))
                arg0Type = mathParams[0][2..];
            if (arg1Type == null && mathParams.Length >= 2
                && mathParams[1].StartsWith("V:", StringComparison.Ordinal))
                arg1Type = mathParams[1][2..];
        }
        // nb9 H-B3: System.Array.Sort<T>(T[], IComparer<T>) and
        // Sort<T>(T[], Comparison<T>) share the same GENERICINST parameter
        // bytes; the decoded second-parameter DEFINITION name disambiguates.
        var arrayParamTypes = owner == "System.Array"
            ? MethodSignatureCoder.Decode(md, sigHandle).ParamTypes
            : null;
        // misc3 console alignment: the Write/WriteLine VALUETYPE overloads
        // (decimal) share the 0x11 raw byte with DateTime/enum/user structs,
        // so the DECODED parameter text names them.
        var consoleParamTypes = owner == "System.Console"
            ? MethodSignatureCoder.Decode(md, sigHandle).ParamTypes
            : null;
        // #region BCL domain dispatch
        switch (owner)
        {
            case "System.Console": return TryMapConsole(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, consoleParamTypes);
            case "System.Math": return TryMapMath(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapMathExtra(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Convert":
            case "System.BitConverter": return TryMapConvert(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapBitConverter(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapBase64(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapConvertExtra(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Int32":
            case "System.Int64":
            case "System.Single":
                // The NumberStyles/IFormatProvider-aware Parse/TryParse overloads
                // live in MethodMap.ParseStyles.cs (which also owns System.Single
                // since probe-single); then Format, ValueType, then the Single
                // predicate domain.
                if (TryMapParseStyles(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type) is { } singleStyleMapped)
                    return singleStyleMapped;
                return TryMapFormat(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                    ?? TryMapValueType(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                    ?? TryMapSingle(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Double":
                // impl-input-contracts: the NumberStyles/IFormatProvider-aware
                // Parse/TryParse overloads live in their own mapper file
                // (MethodMap.ParseStyles.cs), so MethodMap.ValueType.cs keeps
                // its value-semantics ownership untouched.
                if (TryMapParseStyles(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type) is { } styleMapped)
                    return styleMapped;
                // D-ME2-2 (2026-08-12): System.Double STATIC predicates
                // (IsNaN/IsPositiveInfinity/IsNegativeInfinity/IsInfinity) --
                // TryMapDouble (MethodMap.Math.cs) tried AFTER the Format /
                // ValueType chains (which own ToString/Parse/TryParse/etc.) so
                // the value-semantics surface stays put and the predicate
                // names that fell to the generated-name path (C++ undeclared
                // identifier) resolve to the IEEE bit-check icalls.
                return TryMapFormat(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                    ?? TryMapValueType(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                    ?? TryMapDouble(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                    ?? TryMapSingle(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Boolean":
            case "System.Byte":
            case "System.SByte":
            case "System.Int16":
            case "System.UInt16":
            case "System.UInt32":
            case "System.UInt64":
                // numparse (轮 100): the NumberStyles/IFormatProvider-aware
                // Parse/TryParse shapes live in MethodMap.ParseStyles.cs
                // (TryMapIntegerParse); Boolean keeps its existing arms because
                // it has no NumberStyles overload.
                //
                // 轮 119: the GetTypeCode family lives in the SAME file --
                // TryMapParseStyles answers it for every owner here (the
                // TypeCodeKind table). Boolean must NOT be excluded (it has
                // GetTypeCode but no NumberStyles overload), so the guard
                // narrows to the Parse/TryParse names the integer grammar
                // owns.
                if (owner != "System.Boolean" && name is "Parse" or "TryParse"
                    && TryMapParseStyles(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type) is { } intStyleMapped)
                    return intStyleMapped;
                // 轮 119: the GetTypeCode family is answered by the SAME file
                // for every owner in this case -- route it BEFORE the
                // Parse/TryParse guard (the guard would skip a GetTypeCode
                // call for the narrow owners).
                if (name == "GetTypeCode"
                    && TryMapParseStyles(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type) is { } narrowTcMapped)
                    return narrowTcMapped;
                if (owner == "System.Boolean"
                    && TryMapParseStyles(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type) is { } boolTcMapped)
                    return boolTcMapped;
                // Format first (uint/ulong ToString(format) ride the signed
                // custom engines -- see MethodMap.Format.cs), ValueType
                // fallback for the rest.
                return TryMapFormat(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                    ?? TryMapValueType(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Char":
                // D-CHA-2: the char STATIC surface (IsDigit/IsLetter/ToUpper
                // ...) is TryMapChar (MethodMap.Char.cs); the instance surface
                // (ToString()/Equals(object)) falls through to TryMapValueType.
                // 轮 119: the GetTypeCode family (TryMapParseStyles) precedes
                // both -- Char.GetTypeCode() is the publicapi row.
                return TryMapParseStyles(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                    ?? TryMapChar(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                    ?? TryMapValueType(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.ValueType":
                // Value-type GetHashCode wiring (audit section 5 #5): the constrained
                // value-type receiver's first-instance-field kind comes from
                // the user-struct TypeDef metadata and the per-kind runtime
                // target is selected here (the emitter cannot inject the
                // typeHash/fieldKind constants icall_value_type_get_hash_code
                // needs -- see MethodMap.ValueType.cs for the mapping table).
                //
                // 轮 213: ValueType also owns the virtual ToString()/Equals(object)
                // declarations a struct inherits. ToString() dispatches to the
                // translated struct's own reflected override (or its type name),
                // the same helper the tuple-element path uses; Equals(object) has
                // no runtime object model for an arbitrary value type -> LOUD.
                if (name == "ToString" && count == 0)
                    return TryMapValueTypeToString(md, owner, name, receiverType, receiverIsAddress);
                if (name == "Equals")
                    throw new NotSupportedException(
                        "LOUD whitelist (no runtime descriptor/model): System.ValueType::Equals(object) -- net48's default " +
                        "compares the RAW FIELD IMAGE of the value type, which this AOT model does not carry for an arbitrary " +
                        "receiver (a user struct with an override calls ITS member; a BCL value type answers its own domain) " +
                        "[Reference Source: net48 mscorlib System.ValueType.Equals]");
                // 轮 216 落盘：CanCompareBits / FastEqualsCheck 是 ValueType 静态内部辅助，
                // 用于 CLR 值类型相等快路径。本运行时 AOT 模型不实现值类型原始字段图比较，
                // 整 owner LOUD 而不落到生成名路径（避免未链接符号）。
                if (name == "CanCompareBits" || name == "FastEqualsCheck")
                    throw new NotSupportedException(
                        $"LOUD whitelist (no runtime descriptor/model): System.ValueType::{name} -- " +
                        "CLR 值类型相等快路径，本 AOT 模型不实现值类型原始字段图比较，无对应运行时 icall " +
                        "[Reference Source: net48 mscorlib System.ValueType]");
                return TryMapValueTypeGetHashCode(md, owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.String": return TryMapString(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapStringExt3(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // 轮 128: System.CharEnumerator (the String.GetEnumerator result).
            // The members are called DIRECTLY on the concrete type (csc emits
            // `callvirt instance bool System.CharEnumerator::MoveNext()`), so
            // the owner itself dispatches -- no receiver hint needed.
            case "System.CharEnumerator": return TryMapCharEnumerator(owner, name, ps, count);
            // GN-2 (Nullable): System.Nullable`1<T> members (get_HasValue /
            // get_Value) map to synthetic markers the CodeGenerator inlines
            // against the boxed-object Nullable representation (MethodMap.Nullable.cs).
            case "System.Nullable`1": return TryMapNullable(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // 轮 213: System.Nullable (the NON-generic static utility class --
            // Compare<T>/Equals<T>/GetUnderlyingType). Distinct owner from the
            // Nullable`1<T> struct above; no dispatch case existed, so all three
            // publicapi rows fell to the phantom generated-name path.
            case "System.Nullable": return TryMapNullableStatic(owner, name, ps, count, genArgs, receiverType, arg0Type);
            // 轮 120: System.Object::.ctor() -- the publicapi probe names the
            // base-class ctor directly (BclResolve is called with the owner),
            // but the ctor no-op handling lives in ResolveMemberReference
            // (the call-site path), so the probe's owner-level query answered
            // "unmapped". Same contract as that arm: the runtime
            // il2cpp_object_ctor_nop takes only this_ -- the BCL ctor has no
            // carrier behaviour (M2/M3 + audit H8). The guard is inside the
            // SHARED body (Object/IConvertible/IFormattable/MemberInfo) so the
            // other owners keep their fall-through.
            case "System.IFormattable":
                // wheel-232 (dtoiformattable1 / iformattable1): the
                // explicit-interface call `((IFormattable)dt).ToString(fmt,
                // inv)` on a BOXED BCL value type is folded with
                // receiverType==null on the FIRST pass (the box-cast to the
                // interface erases the concrete value type). Falling into the
                // shared body below would hit the `?? throw LOUD` tail
                // (TryMapObject's IFormattable arm requires a tracked
                // IsFormattableReceiver) and drop the WHOLE method. The
                // hintless pass must DEFER so the receiver-aware re-resolve
                // arrives with the boxed concrete type (System.DateTime,
                // System.TimeSpan, ...) and selects
                // icall_format_iface_tostring (P0-narrow).
                if (receiverType == null)
                    return null;
                return name == "get_Module"
                    ? TryMapModule(md, owner, name, count)
                    : TryMapObject(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                    ?? throw new NotSupportedException(
                        $"LOUD whitelist (receiver-gated Object/IFormattable/MemberInfo dispatch): {owner}::{name} -- " +
                        "resolves at real call sites via TryMapObject with the tracked receiver hint [Reference Source mscorlib/system/object.cs]");
            case "System.Object":
            case "System.IConvertible":
            // P0-narrow (2026-10-22): System.IFormattable had NO dispatch case
            // at all -- `((IFormattable)sb).ToString("X", inv)` fell to the
            // phantom generated-name path and the whole METHOD was dropped
            // from the output. The explicit-interface call on a boxed
            // primitive is the composite formatter (MethodMap.Object.cs
            // TryMapObject); dispatched by its own case above.
            case "System.Reflection.MemberInfo":
                if (owner == "System.Object" && name == ".ctor")
                    return new ResolvedMethod("il2cpp::runtime::il2cpp_object_ctor_nop", 0, false, false, false,
                        Array.Empty<bool>(), true);
                // tuple1 (ValueTuple/Tuple): the net48 reference assemblies
                // declare the Tuple/ValueTuple ToString/GetHashCode overrides,
                // but csc still routes `tuple.ToString()` / `.GetHashCode()`
                // through Object::ToString / Object::GetHashCode (the callvirt
                // token's declaring type is System.Object). The receiver's
                // tracked type names the generated tuple struct, so dispatch to
                // its member helper instead of the object icall (which would
                // cast the struct value to Il2CppObject* -- uncompilable).
                if (receiverType != null && ValueTupleSupport.IsValueTupleName(receiverType)
                    && TryMapTupleObjectMember(receiverType, name, count) is { } tupleObj)
                    return tupleObj;
                // ValueType (audit §5 #5): a user struct that does NOT override
                // GetHashCode routes `constrained. T; callvirt Object::GetHashCode`
                // here with the tracked receiver type. The constrained shape is an
                // ADDRESS receiver (receiverIsAddress) -- route it to the
                // ValueType domain (the first-instance-field classification),
                // which the Object default arm would otherwise turn into the box
                // identity hash. A boxed receiver (receiverIsAddress false) and
                // every translated class keep the Object arm.
                if (name == "GetHashCode" && receiverIsAddress && IsTranslatedUserValueType(md, receiverType))
                    return TryMapValueTypeGetHashCode(md, "System.ValueType", name, ps, count, genArgs,
                        receiverType, receiverIsAddress, arg0Type, arg1Type);
                // ENUM-INSTANCE ToString DISPATCH (enumdeep M7R2): an enum
                // value ToString() compiles to `ldloca; constrained. E;
                // callvirt Object::ToString` -- the MemberRef owner is
                // System.Object, and TryMapObject's receiver-typed ToString
                // list has no enum entry. The tracked receiver type names the
                // enum (user enums have a TypeDef, BCL enums resolve through
                // the name table); lower to the runtime enum renderer
                // (il2cpp_enum_to_string, enumext.cpp) with the receiver's
                // value__ slot ("enumval" reads the int32 payload through the
                // ldloca address) and the name-bearing klass descriptor so
                // the registry lookup prints the member NAME (net48 text).
                // A reference to a compiled enum is never the receiver here
                // (the constrained shape always addresses it), so receiverIsAddress
                // is always true at real call sites.
                if (name == "ToString" && ps.Length == 0 && receiverType != null
                    && (IsTranslatedUserEnum(md, receiverType)
                        || HasBclEnumNameTable(receiverType)))
                {
                    // enumdeep (constrained. E; callvirt Object::ToString): the
                    // enum VALUE is a box payload ADDRESS -- the emitter's
                    // "enumval" cast reads value__ through the address. The
                    // boxed-reference shape (Enum ts = EInt.A; ts.ToString()
                    // -- enumdeep3) is NOT an address: the emitter would emit
                    // `(loc).value__` on an Il2CppObject* (C++ error). Route
                    // the boxed form to icall_object_to_string, whose klass
                    // dispatch reaches il2cpp_enum_boxed_to_string (the member
                    // name renderer, valuesemantics.cpp:872).
                    if (receiverIsAddress)
                        return new ResolvedMethod("il2cpp::runtime::il2cpp_enum_to_string", 0, false, true, true,
                            new[] { false }, true, ParamTypeNames: new[] { "enumval" },
                            PrependTypeClass: receiverType);
                    return I("il2cpp::runtime::icall_object_to_string", 0, true, true, true);
                }
                // structtostr1: Object::ToString on a BOXED USER STRUCT
                // receiver (`object o = a; o.ToString()` -- the receiver is
                // tracked from the box, receiverIsAddress is false, and the
                // receiver name is the user struct's full name). Without this
                // arm the call fell to the receiver-gated LOUD below (the whole
                // Main was skipped). icall_object_to_string is itself a klass
                // dispatch (valuesemantics.cpp) that resolves the boxed
                // receiver's actual ToString override at runtime -- the same
                // exact net48 semantics as the hint-less arm. An ADDRESS
                // receiver keeps the value-path folding (StackFold's
                // user-struct arm / the value-typed icalls above).
                if (name == "ToString" && ps.Length == 0 && !receiverIsAddress
                    && receiverType != null && IsTranslatedUserValueType(md, receiverType))
                    return I("il2cpp::runtime::icall_object_to_string", 0, true, true, true);
                // strwloud2 (residual StringWriter sweep):
                // `StringWriter.FormatProvider.ToString()` -- the property
                // returns a System.IFormatProvider (the writer's culture), and
                // the fold tracks the receiver as the INTERFACE type. Any
                // interface-typed receiver's Object::ToString is a VIRTUAL
                // dispatch to the boxed/instance object's own override, which
                // icall_object_to_string (klass dispatch) reproduces exactly --
                // the same contract as the hint-less arm. Without this arm the
                // whole WriterSurface method was dropped (receiver-gated LOUD).
                if (name == "ToString" && ps.Length == 0
                    && receiverType != null && IsBclInterfaceName(receiverType))
                    return I("il2cpp::runtime::icall_object_to_string", 0, true, true, true);
                return name == "get_Module"
                    ? TryMapModule(md, owner, name, count)
                    : TryMapObject(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                    ?? throw new NotSupportedException(
                        $"LOUD whitelist (receiver-gated Object/IFormattable/MemberInfo dispatch): {owner}::{name} recv={receiverType} -- " +
                        "resolves at real call sites via TryMapObject with the tracked receiver hint [Reference Source mscorlib/system/object.cs]");
            // raudit3 (2026-09-13): the MemberInfo-derived reflection objects
            // emit the BASE ==/!= operator (csc never calls the derived
            // overload); the runtime models a member value as its name string
            // (Type.GetField -> il2cpp_typeinfo_get_field, P1.32), so the
            // family maps to ordinal string (in)equality -- the Type operator
            // precedent. Other members on these owners keep the LOUD default.
            case "System.Reflection.FieldInfo":
            case "System.Reflection.PropertyInfo":
            case "System.Reflection.MethodInfo":
            case "System.Reflection.MethodBase":
            case "System.Reflection.ConstructorInfo":
            case "System.Reflection.EventInfo":
                return name == "get_Module"
                    ? TryMapModule(md, owner, name, count)
                    : TryMapReflectionMember(owner, name, ps);
            // REFL6B (item B3): the Module VALUE (the module-name string the
            // get_Module fold produces) dispatches its own get_Name identity.
            case "System.Reflection.Module":
                return TryMapModule(md, owner, name, count);
            // REFL3 (item 2): the ParameterInfo property surface. The receiver
            // is the ParameterInfo VALUE string ("name|typeFullName|position|
            // flags") il2cpp_typeinfo_get_parameters produces; get_Name /
            // get_ParameterType / get_Position / get_IsOut decode it.
            case "System.Reflection.ParameterInfo":
                return TryMapParameterInfo(owner, name, ps, count);
            case "System.Text.StringBuilder": return TryMapStringBuilder(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames);
            // A (impl-sb): the net6+ NESTED interpolation handler
            // (System.Text.StringBuilder+AppendInterpolatedStringHandler -- a
            // VALUETYPE nested struct, reference/netcore/.../StringBuilder.cs:2936).
            // Without this case the owner falls to the external-BCL LOUD guard
            // (the phantom never links); WITH it, the .ctor binds the caller's
            // builder into the handler slot (icall_interp_handler_bind), and
            // AppendLiteral/AppendFormatted/ToStringAndClear ride the SAME
            // mapping the DefaultInterpolatedStringHandler uses (deref:r
            // appends into the bound builder). The '+'-form is what
            // MetadataExtensions.GetFullName produces for the nested TypeRef
            // scope chain; the dotted form is accepted defensively.
            case "System.Text.StringBuilder+AppendInterpolatedStringHandler":
            case "System.Text.StringBuilder.AppendInterpolatedStringHandler":
                return TryMapDefaultInterpHandler(owner, name, ps, count, genArgs, genArgNames, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // P25f (dhprobe): the net6+ interpolation lowering -- an
            // address-taken DefaultInterpolatedStringHandler VALUE local + the
            // .ctor/AppendLiteral/AppendFormatted<T>/ToStringAndClear instance
            // calls (a StringBuilder-fold; TryMapDefaultInterpHandler).
            case "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler":
                return TryMapDefaultInterpHandler(owner, name, ps, count, genArgs, genArgNames, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.Hashtable": return TryMapHashtable(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // 轮 131: Hashtable.GetEnumerator() returns an IDictionaryEnumerator
            // tracked under the pseudo-type "System.Collections.Hashtable+
            // Enumerator"; its Key/Value/Entry members resolve here on the
            // receiver hint (the first pass with receiverType==null DEFERS --
            // the receiver-aware re-resolve selects the enumerator icalls).
            case "System.Collections.IDictionaryEnumerator":
                {
                    var r = TryMapHashtableEnumerator(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
                    if (r != null) return r;
                    // Wheel-230 deferral contract: the hint-less FIRST pass
                    // (receiverType == null) must defer so the fold re-resolves
                    // with the tracked Hashtable+Enumerator receiver hint.
                    // Without this the whole method dies before the re-resolve
                    // can run (probe-ht131: `Main` not transpiled).
                    if (receiverType == null) return null;
                    throw new NotSupportedException(
                        $"LOUD whitelist (receiver-gated IDictionaryEnumerator dispatch): System.Collections.IDictionaryEnumerator::{name} -- " +
                        "resolves at real call sites via TryMapHashtableEnumerator with the tracked Hashtable+Enumerator receiver hint [Reference Source mscorlib/system/collections/hashtable.cs]");
                }
            // D-ICMP-2 (icomparedeep): System.Collections.Comparer (the
            // non-generic DEFAULT comparer -- Comparer.Default / DefaultInvariant
            // getters + Compare(object, object)) maps to the runtime comparer
            // domain (il2cpp_comparer_default / il2cpp_comparer_compare,
            // arraysort.h). The getter result is tracked under the pseudo-type
            // "System.Collections.Comparer" so the later Compare callvirt
            // resolves on the receiver hint.
            case "System.Collections.Comparer": return TryMapComparer(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? throw new NotSupportedException(
                    $"LOUD whitelist (receiver-gated Comparer dispatch): System.Collections.Comparer::{name} -- " +
                    "resolves at real call sites via TryMapComparer with the tracked Comparer receiver hint [Reference Source mscorlib/system/collections/comparer.cs]");
            // a5reds (strsort_ordinal): System.StringComparer static getters
            // (Ordinal / OrdinalIgnoreCase) -> the runtime singleton comparers
            // (arraysort.h il2cpp_string_comparer_*); the result is tracked
            // under the klass name so the Array.Sort<T> arm can route it to
            // the comparer sort instead of the delegate sort.
            case "System.StringComparer": return TryMapStringComparer(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.Generic.EqualityComparer`1": return TryMapGenericEqualityComparer(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, instName)
                ?? (receiverType == null
                    ? null
                    : throw new NotSupportedException(
                        $"LOUD whitelist (receiver-gated EqualityComparer`1 dispatch): System.Collections.Generic.EqualityComparer`1::{name} -- " +
                        "resolves at real call sites via TryMapGenericEqualityComparer with the tracked receiver/instantiation hint [Reference Source mscorlib/system/collections/generic/equalitycomparer`1.cs]"));
            case "System.Collections.Generic.Comparer`1": return TryMapGenericComparer(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, instName)
                ?? (receiverType == null
                    ? null
                    : throw new NotSupportedException(
                        $"LOUD whitelist (receiver-gated Comparer`1 dispatch): System.Collections.Generic.Comparer`1::{name} -- " +
                        "resolves at real call sites via TryMapGenericComparer with the tracked receiver/instantiation hint [Reference Source mscorlib/system/collections/generic/comparer`1.cs]"));
            case "System.Random": return TryMapRandom(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapRandomExtra(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Environment": return TryMapEnvironment(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapEnvironmentExtra(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IO.File":
            case "System.IO.Directory":
            case "System.IO.Path":
            case "System.IO.FileInfo": return TryMapIO(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.ModuleBuilder":
            case "System.Security.Principal.Win32":
            case "System.Security.Policy.PEFileEvidenceFactory":
            case "System.IO.IsolatedStorage.IsolatedStorageFile":
                return TryMapEmit(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.GC":
            // GCSettings (System.Runtime.GCSettings) owns only GC properties
            // (get_IsServerGC/get_LatencyMode/set_LatencyMode). It must NOT
            // ride the WeakReference bucket below: TryMapWeakReference THROWS
            // on foreign members (only WeakReference* owners belong there), so
            // the `?? TryMapGC` fallback never ran and GCSettings.IsServerGC
            // died as a phantom (dscmp fold-skip). Dispatch it to the GC map
            // directly.
            case "System.Runtime.GCSettings":
                return TryMapGC(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // System.Diagnostics.StackTrace has the SAME ownership trap as
            // System.Runtime.GCSettings: it is listed in the WeakReference
            // bucket below, and TryMapWeakReference THROWS on foreign members,
            // so the `?? TryMapGC` fallback never runs -- GetStackFramesInternal
            // died as a WeakReference phantom (GN-20 P1 audit realErr). The
            // StackTrace members all live in the GC map (TryMapGC); dispatch
            // directly so the `GetStackFramesInternal` arm actually fires.
            // (net48 semantics -- live-stack frame enumeration -- are recorded
            // as W7 in the p-stacktrace GAPS.md: not statically reconstructible;
            // the icall STILL must map so user methods calling `new StackTrace()`
            // do not LOUD-reject/fold-skip.)
            case "System.Diagnostics.StackTrace":
            // stacktrace-real: System.Diagnostics.StackFrame is dispatched to
            // the same map. Without this case the owner fell to the external-
            // BCL phantom gate, which THROWS -> the whole enclosing method
            // (Probe/OnPeek in p-stacktrace) fold-skipped even though every
            // member it calls is now a REAL runtime icall (il2cpp_stacktrace.h).
            case "System.Diagnostics.StackFrame":
                return TryMapGC(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // netcore21/31 audit surfaces routed into the GC map (the
            // GetMemoryInfo out-fills, the Number formatting PNSE entries,
            // RhBulkMoveWithWriteBarrier, the TracingStatusChangedEventArgs
            // ETW payload -- see MethodMap.GC.cs tail).
            case "System.Runtime.RuntimeImports":
            case "Windows.Foundation.Diagnostics.TracingStatusChangedEventArgs":
            case "System.Runtime.GCFrameRegistration":
            case "System.ComAwareWeakReference":
            case "System.Runtime.JitInfo":
            case "System.Runtime.Loader.AssemblyLoadContext":
            case "System.Number":
            case "System.ParseNumbers":
            case "System.CurrentSystemTimeZone":
            case "System.Globalization.CultureData":
            case "System.Globalization.CalendarData":
            case "System.Globalization.EncodingTable":
            case "System.Security.CodeAccessSecurityEngine":
            case "System.Threading.CompressedStack":
            case "System.Threading.DomainCompressedStack":
            case "System.Threading.OverlappedData":
            case "System.Security.Cryptography.Utils":
            case "System.Security.Cryptography.X509Certificates.X509Utils":
            case "System.DefaultBinder":
            case "System.MarshalByRefObject":
            case "System.MissingMemberException":
            case "System.WeakReference`1":
                return TryMapWeakReference(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                    ?? TryMapGC(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.CLRConfig":
            case "System.Diagnostics.Assert":
            case "System.Diagnostics.Log":
            case "System.BaseConfigHandler":
            case "System.Security.SecurityContext":
            case "System.Security.SecurityManager":
            case "System.Security.SecurityRuntime": return TryMapGC(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Delegate": return TryMapDelegate(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // excext (fold-skip family): the NON-generic System.Action (the
            // parameterless BCL delegate, no `1 arity marker) fell to the P26
            // phantom guard -> the whole Run() body fold died. Its Invoke
            // resolves to the delegate-invoke fold marker (NOT an "il2cpp::"
            // name -- IsRuntimeDirect must not short-circuit; the emitter's
            // DelegateInvokeExpr multicast ABIs own the actual call).
            // ReturnsValue follows the signature (Action.Invoke -> void).
            case "System.Action":
            case "System.Action`1":
            case "System.Action`2":
            case "System.Action`3":
            case "System.Action`4":
            case "System.Action`5":
            case "System.Action`6":
            case "System.Action`7":
            case "System.Action`8":
            case "System.AppDomainInitializer":
            case "System.AssemblyLoadEventHandler":
            case "System.AsyncCallback":
            case "System.ConsoleCancelEventHandler":
            case "System.CrossAppDomainDelegate":
            case "System.Converter`2":
            case "System.EventHandler":
            case "System.Func`1":
            case "System.Func`2":
            case "System.Func`3":
            case "System.Func`4":
            case "System.Func`5":
            case "System.Func`6":
            case "System.Func`7":
            case "System.Func`8":
            case "System.Func`9":
            case "System.Predicate`1":
            case "System.Comparison`1":
            case "System.EventHandler`1":
            case "System.Reflection.MemberFilter":
            case "System.Reflection.ModuleResolveEventHandler":
            case "System.Reflection.TypeFilter":
            case "System.ResolveEventHandler":
            case "System.Runtime.CompilerServices.ConditionalWeakTable`2+CreateValueCallback":
            case "System.Runtime.CompilerServices.RuntimeHelpers+CleanupCode":
            case "System.Runtime.CompilerServices.RuntimeHelpers+TryCode":
            case "System.Runtime.InteropServices.ObjectCreationDelegate":
            case "System.Runtime.Remoting.Contexts.CrossContextDelegate":
            case "System.Runtime.Remoting.Messaging.HeaderHandler":
            case "System.Runtime.Remoting.Messaging.MessageSurrogateFilter":
            case "System.Threading.ContextCallback":
            case "System.Threading.IOCompletionCallback":
            case "System.Threading.ParameterizedThreadStart":
            case "System.Threading.SendOrPostCallback":
            case "System.Threading.ThreadStart":
            case "System.Threading.TimerCallback":
            case "System.Threading.WaitCallback":
            case "System.Threading.WaitOrTimerCallback":
            case "System.UnhandledExceptionEventHandler":
                if (name == "Invoke")
                    // 轮228 (delegatecase e2e): ParamCount must be the Invoke's
                    // EXPLICIT-parameter count, not 0 -- StackFold's pop loop
                    // drains that many args before popping the receiver, so a 0
                    // left the real delegate arguments stranded on the IL stack
                    // and the callvirt receiver pop grabbed the LAST arg (e.g.
                    // a(1) emitted icall_multicast_invoke_i4((1LL),0,0,0,0)).
                    return I("System.Delegate_Invoke", count, ret != 0x01, false, true);
                return TryMapDelegateMulticast(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, ret);
            case "System.Linq.Expressions.Expression":
            case "System.Linq.Expressions.LambdaExpression": return TryMapExprTree(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Array": return TryMapArray(owner, name, ps, count, genArgs, genArgNames, receiverType, receiverIsAddress, arg0Type, arg1Type, arrayParamTypes)
                ?? TryMapArraySort(owner, name, ps, count, genArgs, genArgNames, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.DateTime": return TryMapDateTime(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, dtParamTypes)
                ?? TryMapTimeExt2(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapDateTimeExtra(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.DateTimeOffset": return TryMapDtoffset(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, dtoParamTypes);
            case "System.TimeSpan": return TryMapTimeSpan(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapTimeExt2(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapDateTimeExtra(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.Thread":
            // netcore21 audit surface: the Internal.Runtime.Augments
            // RuntimeThread mirrors the Thread instance icalls 1:1 (the same
            // threadobj runtime entries serve both owners).
            case "Internal.Runtime.Augments.RuntimeThread":
            case "System.Threading.SynchronizationContext":
            case "System.Threading.HostExecutionContextManager": return TryMapThread(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // nb4 GC-SPOT: System.Threading.Volatile -- the static fence
            // read/write class (Read/Write arms live in TryMapThread,
            // MethodMap.Thread.cs). Dispatching the owner here keeps the
            // Volatile surface in the same file as Thread.VolatileRead/Write.
            case "System.Threading.Volatile": return TryMapThread(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.Semaphore":
            case "System.Threading.Mutex":
            case "System.Threading.EventWaitHandle":
            case "System.Threading.AutoResetEvent":
            case "System.Threading.ManualResetEvent": return TryMapWaitHandle(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // nb4 SYNC-LITE: the lightweight sync objects (SemaphoreSlim /
            // CountdownEvent / SpinLock / Barrier) -- the il2cpp_synclite.h
            // domain (MethodMap.SyncLite.cs).
            case "System.Threading.SemaphoreSlim":
            case "System.Threading.CountdownEvent":
            case "System.Threading.Barrier":
            case "System.Threading.SpinLock": return TryMapSyncLite(owner, name, ps, count, ret, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // nb5 RWLS-LOCK: ReaderWriterLockSlim (il2cpp_rwls.h /
            // MethodMap.Rwls.cs) -- the NoRecursion minimum state machine.
            case "System.Threading.ReaderWriterLockSlim": return TryMapRwls(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.WaitHandle":
                // The MemberRef declares the inherited members (WaitOne) on
                // the WaitHandle BASE. WaitOne is the SAME icall for all three
                // concrete handles (Semaphore/Mutex/EventWaitHandle), so route
                // directly -- no receiver disambiguation needed (a static-field
                // receiver like `g_sem.WaitOne()` may not carry the concrete
                // receiverType hint). The concrete-owner cases above handle the
                // ctor/Release/Set/Reset members.
                return TryMapWaitHandle(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.CultureInfo": return TryMapCultureInfo(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapResourceManager(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.GregorianCalendar":
            case "System.Globalization.JapaneseCalendar":
            case "System.Globalization.KoreanCalendar":
            case "System.Globalization.TaiwanCalendar":
            case "System.Globalization.ThaiBuddhistCalendar":
            case "System.Globalization.HebrewCalendar":
            case "System.Globalization.JulianCalendar":
            case "System.Globalization.PersianCalendar":
            case "System.Globalization.UmAlQuraCalendar": return TryMapCalendar(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.Calendar":
                if (receiverType == null)
                    // calendarcase (wheel 229): the hint-less FIRST pass must
                    // DEFER, not throw -- the charconv G2 deferral contract.
                    // `var cal = new GregorianCalendar(); cal.IsLeapYear(2000)`
                    // resolves owner Calendar::IsLeapYear hint-less first, then
                    // the receiver-aware re-resolve (receiverType
                    // = GregorianCalendar) selects the calendar domain. Throwing
                    // here kills the whole method fold ("not transpiled"). The
                    // receiver-aware final below keeps the LOUD for a non-Gregorian
                    // concrete receiver (Julian/Hebrew leap rules differ).
                    return null;
                if (receiverType == "System.Globalization.GregorianCalendar")
                    return TryMapCalendar(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
                throw new NotSupportedException(
                    $"LOUD whitelist (no dynamic assembly load context / no runtime codegen): {owner}::{name} -- " +
                    "the AOT synchronous-completion model cannot represent these ops " +
                    "[Reference Source mscorlib/system/globalization/calendar.cs]");
            case "System.WeakReference": return TryMapWeakReference(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Exception":
            case "System.SystemException":
            // excmsg: the Argument* exception family resolves through the SAME
            // exception domain -- get_Message / get_ParamName split on the
            // receiver shape (catch carrier vs constructed instance) and the
            // ctors map by (owner, parameter types).
            case "System.ArgumentException":
            case "System.ArgumentNullException":
            case "System.ArgumentOutOfRangeException":
                return TryMapException(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type,
                    MethodSignatureCoder.Decode(md, sigHandle).ParamTypes);
            // excapi1 (2026-10-24): System.Exception.Data is exposed as an
            // IDictionary; the runtime models the store as a Hashtable object,
            // so the interface's Count / this[key] get/set ride the Hashtable
            // icalls over that object (the receiver is the dictionary object).
            case "System.Collections.IDictionary":
                return TryMapExceptionData(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // === 34-domain parallel-wiring skeleton (2026-08-03) ===
            // One case line per MethodMap.<Domain>.cs skeleton file. Agents fill
            // only their own file's TryMap body -- DO NOT edit this region.
            case "System.Text.RegularExpressions.Regex": return TryMapRegex(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // nb5 OBJ-1: the Regex.Match object model -- Match / Group /
            // GroupCollection property + indexer icalls (MethodMap.RegexObj.cs,
            // regex_obj.h). The receiver-typed fold routes here once a
            // Regex.Match result is tracked as System.Text.RegularExpressions.Match.
            case "System.Text.RegularExpressions.Match":
            case "System.Text.RegularExpressions.Group":
            case "System.Text.RegularExpressions.Capture":
            case "System.Text.RegularExpressions.GroupCollection":
            // nb6 OBJ-2: the Regex.Matches result -- MatchCollection Count /
            // this[int] / GetEnumerator (MethodMap.RegexObj.cs).
            case "System.Text.RegularExpressions.MatchCollection":
                return TryMapRegexObj(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.Tasks.Task`1": return TryMapTask(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames, ret, instName);
            case "System.Threading.Tasks.Task": return TryMapTask(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames, ret, instName);
            case "System.Threading.Tasks.TaskFactory": return TryMapTaskFactory(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.TypeBuilder":
            case "System.Reflection.Emit.GenericTypeParameterBuilder":
            case "System.Reflection.Emit.AssemblyBuilder":
            case "System.Reflection.Emit.EnumBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System._AppDomain":
            case "System.Globalization.DateTimeFormatInfo":
            case "System.Globalization.CompareInfo":
            case "System.TupleExtensions":
            case "System.Security.Cryptography.X509Certificates.X509Certificate":
            case "System.Runtime.InteropServices._Assembly":
            case "System.Runtime.InteropServices._MethodInfo":
            case "System.Runtime.InteropServices._ConstructorInfo": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._Type": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.MethodBuilder":
            case "System.Reflection.Emit.DynamicMethod":
            case "System.Reflection.Emit.ILGenerator":
            case "System.Runtime.Serialization.SerializationInfo":
            case "Microsoft.Win32.RegistryKey":
            case "System.IO.DirectoryInfo":
            case "System.IO.UnmanagedMemoryAccessor":
            case "System.Threading.Tasks.TaskFactory`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._FieldInfo":
            case "System.Runtime.InteropServices._MethodBase":
            case "System.Runtime.InteropServices._PropertyInfo":
            case "System.Threading.Tasks.Parallel":
            case "System.Security.Permissions.SecurityPermissionAttribute":
            case "System.IO.IsolatedStorage.IsolatedStorageFileStream":
            case "System.Security.Cryptography.RSACryptoServiceProvider":
            case "System.Security.Cryptography.DSACryptoServiceProvider":
            case "System.Diagnostics.Tracing.EventSource":
            case "System.Collections.BitArray":
            case "System.Diagnostics.Contracts.Contract":
            case "System.Reflection.Emit.ConstructorBuilder":
            case "System.Security.PermissionSet":
            case "System.Security.SecurityException": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? throw new NotSupportedException(
                    $"LOUD whitelist (no runtime surface): System.Security.SecurityException.{name} -- " +
                    "SecurityException .ctor overloads are not modeled by the AOT runtime " +
                    "[Reference Source mscorlib/system/security/securityexception.cs]");
            case "System.Runtime.InteropServices.ComTypes.ITypeInfo2":
            case "System.Reflection.Emit.PropertyBuilder":
            case "System.Runtime.Remoting.RemotingConfiguration":
            case "System.Security.AccessControl.ObjectSecurity":
            case "System.Runtime.InteropServices._EventInfo":
            case "System.Globalization.HijriCalendar":
            case "System.Reflection.TypeDelegator":
            case "System.Reflection.Emit.ITypeInfo2":
            case "System.Collections.Concurrent.ConcurrentDictionary`2": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.CodeGroup":
            case "System.Runtime.Remoting.Messaging.MethodCall":
            case "System.Runtime.Remoting.SoapServices":
            case "System.Security.Claims.ClaimsPrincipal":
            case "System.Security.Policy.Evidence":
            case "System.Security.SecurityElement":
            case "System.Security.Cryptography.RSA":
            case "System.Globalization.EastAsianLunisolarCalendar":
            case "System.IO.UnmanagedMemoryStream":
            case "System.Runtime.Remoting.Messaging.MethodResponse":
            case "System.Runtime.Remoting.Messaging.MethodReturnMessageWrapper":
            case "System.Security.AccessControl.CommonSecurityDescriptor":
            case "System.Security.Permissions.FileIOPermission":
            case "System.Security.Permissions.HostProtectionAttribute":
            case "System.Security.Policy.PolicyLevel":
            case "System.IO.BufferedStream":
            case "System.Security.Permissions.FileIOPermissionAttribute":
            case "System.IO.FileSystemInfo":
            case "System.Runtime.Remoting.Messaging.ReturnMessage":
            case "System.Runtime.Serialization.Formatters.Binary.BinaryFormatter":
            case "System.Text.UTF32Encoding":
            case "System.Diagnostics.SymbolStore.ISymbolWriter":
            case "System.Diagnostics.Tracing.EventAttribute":
            case "System.IAppDomainSetup":
            case "System.Reflection.Emit.SignatureHelper":
            case "System.Runtime.InteropServices.ComTypes.IMoniker":
            case "System.Runtime.InteropServices.UCOMIMoniker":
            case "System.Runtime.InteropServices.ComTypes.ITypeInfo":
            case "System.Runtime.InteropServices.UCOMITypeInfo":
            case "System.Security.Principal.SecurityIdentifier":
            case "System.Globalization.RegionInfo":
            case "System.Runtime.Remoting.Messaging.MethodCallMessageWrapper":
            case "System.Security.Cryptography.CryptoStream":
            case "System.Text.UTF7Encoding":
            case "System.Threading.Overlapped":
            case "System.Reflection.Emit.FieldBuilder":
            case "System.Runtime.Serialization.FormatterConverter":
            case "System.Security.AccessControl.CryptoKeySecurity":
            case "System.Security.AccessControl.MutexSecurity":
            case "System.Security.Claims.Claim":
            case "System.Security.CodeAccessPermission":
            case "System.Security.Cryptography.PasswordDeriveBytes":
            case "System.Security.Permissions.KeyContainerPermissionAccessEntry":
            case "System.Security.Policy.ApplicationTrust":
            case "System.Security.AccessControl.EventWaitHandleSecurity":
            case "System.Security.AccessControl.RegistrySecurity":
            case "System.Runtime.Remoting.Channels.BaseChannelObjectWithProperties":
            case "System.Security.AccessControl.FileSystemSecurity":
            case "System.Security.AccessControl.ObjectSecurity`1":
            case "System.Security.Cryptography.DSA":
            case "System.Security.Permissions.RegistryPermissionAttribute":
            case "System.Security.Policy.ApplicationTrustCollection":
            case "System.Security.Policy.StrongNameMembershipCondition":
            case "System.Collections.Concurrent.ConcurrentStack`1":
            case "System.Diagnostics.Tracing.EventWrittenEventArgs":
            case "System.Reflection.Emit.DynamicILInfo":
            case "System.Runtime.InteropServices._MemberInfo":
            case "System.Runtime.Remoting.Metadata.SoapTypeAttribute":
            case "System.Security.AccessControl.DiscretionaryAcl":
            case "System.Security.AccessControl.GenericAce":
            case "System.ModuleHandle":
            case "System.Security.AccessControl.RawSecurityDescriptor":
            case "System.Security.AccessControl.SystemAcl":
            case "System.Security.Cryptography.Rfc2898DeriveBytes":
            case "System.Security.Permissions.UIPermission":
            case "System.Threading.CancellationToken":
            case "System.Threading.ManualResetEventSlim":
            case "System.Collections.ObjectModel.Collection`1":
            case "System.Diagnostics.DebuggerVisualizerAttribute":
            case "System.Globalization.StringInfo":
            case "System.Reflection.Emit.OpCode":
            case "System.Runtime.InteropServices.ComTypes.ITypeLib2":
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapQName":
            case "System.Runtime.Remoting.ObjRef":
            case "System.Security.Cryptography.CspKeyContainerInfo":
            case "System.Security.Cryptography.CspParameters":
            case "System.Security.Cryptography.RSAEncryptionPadding":
            case "System.Security.NamedPermissionSet":
            case "System.Security.Permissions.KeyContainerPermissionAttribute":
            case "System.Runtime.Serialization.IFormatterConverter":
            case "System.Security.Permissions.PrincipalPermission":
            case "System.Security.Permissions.RegistryPermission":
            case "System.Security.Permissions.StrongNameIdentityPermission":
            case "System.Security.Policy.HashMembershipCondition":
            case "System.Security.Policy.PolicyStatement":
            case "System.Security.Policy.TrustManagerContext":
            case "System.Security.Principal.IdentityReferenceCollection":
            case "System.Threading.Tasks.TaskCompletionSource`1":
            case "System.ValueTuple":
            case "System.Tuple":
                // The static factory Tuple.Create<T1..TN>(...) requires genArgs
                // (from MethodSpec blob) which the owner-level probe does not
                // carry; resolve at real call sites. LOUD here to document
                // the deliberate gap rather than report "unmapped".
                throw new NotSupportedException(
                    $"LOUD whitelist (genArgs-dependent static factory): {owner}.Create -- " +
                    "resolves at real call sites via the MethodSpec-based Tuple.Create<T> mapping [Reference Source mscorlib/system/tuple.cs]");
            case "System.Globalization.IdnMapping":
            case "System.IO.DriveInfo":
            case "System.Reflection.Emit.ExceptionHandler":
            case "System.Resources.ResourceWriter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.SoapMethodAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.Formatters.SoapMessage": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.ObjectManager": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.HashAlgorithmName": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.SignatureDescription": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.PermissionSetAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.TimeZoneInfo+TransitionTime": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.IReflect": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Resources.ResourceSet": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Lifetime.ILease": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.AsyncResult": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.Formatters.ISoapMessage": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.EnvironmentPermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.KeyContainerPermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.ReflectionPermissionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.NetCodeGroup": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.PublisherMembershipCondition": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.SiteMembershipCondition": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.UrlMembershipCondition": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.ZoneMembershipCondition": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.SecureString": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.Decoder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.CancellationTokenSource": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Tuple`8": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.IList": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.CodeAnalysis.SuppressMessageAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Tracing.EventListener": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IO.IsolatedStorage.IsolatedStorage": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.CustomAttributeData": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.CustomAttributeNamedArgument": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.ParameterBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.RuntimeReflectionExtensions": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComTypes.IStream": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.RegistrationServices": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UCOMIStream": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Contexts.SynchronizationAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.IMethodMessage": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapDate": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapYear": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapYearMonth": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.Formatters.SoapFault": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.CommonAcl": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.AsymmetricAlgorithm": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.HostSecurityManager": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.FileDialogPermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.AppDomainManager": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.ApplicationId": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.ArraySegment`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.Concurrent.ConcurrentQueue`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.DebuggerDisplayAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.SymbolStore.ISymbolDocument": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.SymbolStore.ISymbolMethod": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.SymbolStore.ISymbolReader": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Tracing.EventSourceOptions": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComTypes.IBindCtx": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComTypes.ITypeLib": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.OSPlatform": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.SafeBuffer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UCOMIBindCtx": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UCOMITypeLib": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.GenericAcl": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.GenericSecurityDescriptor": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.ObjectAce": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.RawAcl": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.CryptoAPITransform": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.ReflectionPermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.SecurityPermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.Hash": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Tuple`7": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.FromBase64Transform": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.RSAOAEPKeyExchangeFormatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.RijndaelManagedTransform": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.KeyContainerPermissionAccessEntryCollection": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.PublisherIdentityPermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.SiteIdentityPermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.UrlIdentityPermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.ZoneIdentityPermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.AllMembershipCondition": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.ApplicationDirectoryMembershipCondition": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.GacMembershipCondition": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.StrongName": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Principal.NTAccount": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.Encoder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.ConsoleKeyInfo": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Contracts.ContractFailedEventArgs": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.SymbolStore.ISymbolVariable": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.CustomAttributeTypedArgument": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.UnmanagedMarshal": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.ObfuscationAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Lifetime.ClientSponsor": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Lifetime.LifetimeServices": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.CallContext": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.ConstructionCall": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.RemotingSurrogateSelector": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.FormatterServices": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.RC2CryptoServiceProvider": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.RSASignaturePadding": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.ToBase64Transform": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.ApplicationSecurityInfo": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.FileCodeGroup": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.Site": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.Zone": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.Concurrent.Partitioner": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.ThreadLocal`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Tuple`6": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Lazy`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Tuple`5": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.ObjectModel.ReadOnlyDictionary`2": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.CharUnicodeInfo": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.SortVersion": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.OperatingSystem": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.ExceptionHandlingClause": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Hosting.ActivationArguments": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ArrayWithOffset": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.IRegistrationServices": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.ServerChannelSinkStack": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Contexts.ContextAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapAnyUri": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapBase64Binary": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapDay": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapEntities": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapEntity": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapHexBinary": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapId": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapIdref": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapIdrefs": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapInteger": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapLanguage": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapMonth": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapMonthDay": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapName": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapNcName": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapNegativeInteger": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapNmtoken": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapNmtokens": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapNonNegativeInteger": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapNonPositiveInteger": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapNormalizedString": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapNotation": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapPositiveInteger": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapTime": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapToken": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.WellKnownServiceTypeEntry": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.Formatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.IFormatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.CryptoConfig": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.RSAPKCS1KeyExchangeDeformatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.RSAPKCS1KeyExchangeFormatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.EnvironmentPermissionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.GacIdentityPermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.PrincipalPermissionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.PublisherIdentityPermissionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.StrongNameIdentityPermissionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.Publisher": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.Url": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Principal.IdentityReference": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Principal.WindowsPrincipal": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.ExecutionContext": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.Tasks.ConcurrentExclusiveSchedulerPair": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.TimeZoneInfo+AdjustmentRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.ActivationContext": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.Concurrent.OrderablePartitioner`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Configuration.Assemblies.AssemblyHash": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Deployment.Internal.InternalActivationContextHelper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.DebuggerTypeProxyAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.SymbolStore.ISymbolScope": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.SymbolStore.SymbolToken": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Tracing.EventSourceAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.FormattableString": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.EventBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.AsyncVoidMethodBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComTypes.IRunningObjectTable": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.RuntimeEnvironment": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UCOMIRunningObjectTable": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.WindowsRuntime.EventRegistrationTokenTable`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeMarshal": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.ActivatedClientTypeEntry": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.ClientChannelSinkStack": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.SoapAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.WellKnownClientTypeEntry": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.Formatters.ServerFault": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.IsolatedStoragePermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.ApplicationDirectory": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.CodeConnectAccess": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.GacInstalled": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.PermissionRequestEvidence": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Principal.GenericIdentity": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.DecoderReplacementFallback": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.EncoderReplacementFallback": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.EncoderReplacementFallbackBuffer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.AsyncFlowControl": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.SpinWait": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.Tasks.ParallelOptions": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.Tasks.TaskScheduler": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.ThreadPoolBoundHandle": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.TypedReference": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // batch 191 (loud191): the next unmapped-owner block -- every owner
            // below has NO dispatch case / MethodMap arm / CodeGenerator or
            // receiver-gated special-case in src (grep-verified round 191), so its
            // publicapi rows can only reach the phantom generated-name path. LOUD
            // (NotSupportedException) instead of an undefined symbol at link.
            case "System.AttributeUsageAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.CollectionBase": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Contracts.ContractOptionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.SortKey": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.MulticastDelegate": return TryMapDelegateMulticast(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, ret);
            case "System.Reflection.Binder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.EventToken": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.FieldToken": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.MethodToken": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.ParameterToken": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.PropertyToken": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.SignatureToken": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.StringToken": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.TypeToken": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.MethodBody": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Resources.ResourceReader": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.DesignerServices.WindowsRuntimeDesignerContext": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComSourceInterfacesAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComTypes.IPersistFile": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UCOMIPersistFile": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.WindowsRuntime.InterfaceImplementedInVersionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeMetadata": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.ActivatedServiceTypeEntry": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Activation.IConstructionCallMessage": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Activation.UrlAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.InternalRemotingServices": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.IMethodReturnMessage": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.LogicalCallContext": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.SoapFieldAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.Formatters.InternalST": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.SerializationInfoEnumerator": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.StreamingContext": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.SurrogateSelector": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.CustomAce": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.DES": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.MACTripleDES": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.RC2": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.RSAOAEPKeyExchangeDeformatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.FileDialogPermissionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.IsolatedStorageFilePermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.UIPermissionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.DecoderReplacementFallbackBuffer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.EncoderExceptionFallbackBuffer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.EncoderFallbackBuffer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.CancellationTokenRegistration": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.Tasks.ParallelLoopState": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // batch 192 (loud192): the next unmapped-owner block -- every owner
            // below has NO dispatch case / MethodMap arm / CodeGenerator or
            // receiver-gated special-case in src (grep-verified round 192), so its
            // publicapi rows can only reach the phantom generated-name path. LOUD
            // (NotSupportedException) instead of an undefined symbol at link.
            case "System.Collections.CaseInsensitiveComparer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.CaseInsensitiveHashCodeProvider": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.DictionaryEntry": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Tracing.EventFieldAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.ChineseLunisolarCalendar": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.CultureNotFoundException": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.JapaneseLunisolarCalendar": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.KoreanLunisolarCalendar": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.TaiwanLunisolarCalendar": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.TextElementEnumerator": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.ObsoleteAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyFlagsAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.Label": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.LocalBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Resources.IResourceWriter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComCompatibleVersionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComTypes.IConnectionPoint": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.CriticalHandle": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ICustomMarshaler": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.RuntimeInformation": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.TypeLibConverter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UCOMIConnectionPoint": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.ChannelDataStore": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IClientChannelSink": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IServerChannelSinkStack": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Contexts.IContextPropertyActivator": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Proxies.ProxyAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.AccessRule`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.AuditRule`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.CompoundAce": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.FileSystemAccessRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.FileSystemAuditRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.QualifiedAce": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.RegistryAccessRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.DESCryptoServiceProvider": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.DSASignatureDeformatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.DSASignatureFormatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.RSAPKCS1SignatureDeformatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.RSAPKCS1SignatureFormatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.RijndaelManaged": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.TripleDESCryptoServiceProvider": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.FirstMatchCodeGroup": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.UnionCodeGroup": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.ReadOnlyPermissionSet": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.DecoderExceptionFallback": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.DecoderExceptionFallbackBuffer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.EncoderExceptionFallback": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.EncodingProvider": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Tuple`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // batch 193 (loud193): the next unmapped-owner block -- every owner
            // below has NO dispatch case / MethodMap arm / CodeGenerator or
            // receiver-gated special-case in src (grep-verified round 193), so its
            // publicapi rows can only reach the phantom generated-name path. LOUD
            // (NotSupportedException) instead of an undefined symbol at link.
            // Excluded this round: MemoryStream/StreamWriter (have dispatchers),
            // all BCL delegate types (Invoke/BeginInvoke/.ctor are delegate-fold
            // markers), IAsyncResult, MemoryStream/StreamWriter async gaps, and
            // the Tuple/ValueTuple/calendar/dispatcher false-positive families.
            case "System.ApplicationIdentity": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.DictionaryBase": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.ObjectModel.KeyedCollection`2": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Tracing.EventCommandEventArgs": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Tracing.EventSource+EventData": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.DaylightTime": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.LocalVariableInfo": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.ManifestResourceInfo": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Resources.NeutralResourcesLanguageAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.InternalsVisibleToAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.MethodImplAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ErrorWrapper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.Expando.IExpando": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.TypeIdentifierAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.WindowsRuntime.NamespaceResolveEventArgs": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._Activator": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._AssemblyBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._AssemblyName": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._Attribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._ConstructorBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._CustomAttributeBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._EnumBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._EventBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._FieldBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._ILGenerator": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._LocalBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._MethodBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._MethodRental": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._Module": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._ModuleBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._ParameterBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._ParameterInfo": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._PropertyBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._SignatureHelper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._Thread": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices._TypeBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Activation.IActivator": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IChannelReceiver": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IChannelReceiverHook": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IServerChannelSink": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IServerChannelSinkProvider": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.SinkProviderData": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.TransportHeaders": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapDateTime": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.SoapDuration": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Services.EnterpriseServicesHelper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Services.TrackingServices": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.TypeEntry": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.Formatters.IFieldInfo": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Versioning.ResourceConsumptionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Versioning.TargetFrameworkAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.AuthorizationRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.AuthorizationRuleCollection": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.CommonAce": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.DirectoryObjectSecurity": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.KnownAce": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.AsymmetricKeyExchangeDeformatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.AsymmetricKeyExchangeFormatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.AsymmetricSignatureDeformatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.AsymmetricSignatureFormatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.KeySizes": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.PKCS1MaskGenerationMethod": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.IStackWalk": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.IsolatedStoragePermissionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.SiteIdentityPermissionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.StrongNamePublicKeyBlob": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.UrlIdentityPermissionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.ZoneIdentityPermissionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.IMembershipCondition": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.SecurityRulesAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.DecoderFallback": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.EncoderFallback": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.AsyncLocal`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.LazyInitializer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.Tasks.UnobservedTaskExceptionEventArgs": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // batch 194 (loud194): the remaining unmapped-owner block -- every owner
            // below has NO dispatch case / MethodMap arm / CodeGenerator or
            // receiver-gated special-case in src (grep-verified round 194), so its
            // publicapi rows can only reach the phantom generated-name path. LOUD
            // (NotSupportedException) instead of an undefined symbol at link.
            case "Microsoft.Win32.SafeHandles.CriticalHandleMinusOneIsInvalid": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "Microsoft.Win32.SafeHandles.CriticalHandleZeroOrMinusOneIsInvalid": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "Microsoft.Win32.SafeHandles.SafeAccessTokenHandle": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "Microsoft.Win32.SafeHandles.SafeHandleMinusOneIsInvalid": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "Microsoft.Win32.SafeHandles.SafeHandleZeroOrMinusOneIsInvalid": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "Microsoft.Win32.SafeHandles.SafeRegistryHandle": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "Microsoft.Win32.SafeHandles.SafeWaitHandle": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.AssemblyLoadEventArgs": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.CLSCompliantAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.Concurrent.IProducerConsumerCollection`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.Concurrent.Partitioner`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.Generic.IReadOnlyCollection`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.Generic.IReadOnlyList`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.IEqualityComparer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? throw new NotSupportedException(
                    $"LOUD whitelist (receiver-gated IEqualityComparer dispatch): System.Collections.IEqualityComparer::{name} -- " +
                    "resolves at real call sites via TryMapEmitTypes with the tracked receiver hint [Reference Source mscorlib/system/collections/iequalitycomparer.cs]");
            case "System.Collections.IHashCodeProvider": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.ObjectModel.ReadOnlyDictionary`2+KeyCollection": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.ObjectModel.ReadOnlyDictionary`2+ValueCollection": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.ConsoleCancelEventArgs": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.ContextStaticAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Deployment.Internal.InternalApplicationIdentityHelper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Deployment.Internal.Isolation.Store+IPathLock": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.ConditionalAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Contracts.ContractAbbreviatorAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Contracts.ContractArgumentValidatorAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Contracts.ContractClassAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Contracts.ContractClassForAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Contracts.ContractInvariantMethodAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Contracts.ContractPublicPropertyNameAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Contracts.ContractReferenceAssemblyAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Contracts.ContractRuntimeIgnoredAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Contracts.ContractVerificationAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Contracts.PureAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.DebuggerBrowsableAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.DebuggerHiddenAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.DebuggerNonUserCodeAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.DebuggerStepThroughAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.DebuggerStepperBoundaryAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.SymbolStore.ISymbolBinder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.SymbolStore.ISymbolBinder1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.SymbolStore.ISymbolDocumentWriter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.SymbolStore.ISymbolNamespace": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.SymbolStore.SymDocumentType": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.SymbolStore.SymLanguageType": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.SymbolStore.SymLanguageVendor": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Tracing.EventDataAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Tracing.EventIgnoreAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Tracing.EventSourceCreatedEventArgs": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Tracing.NonEventAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.GlobalizationExtensions": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.ICloneable": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IComparable`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? throw new NotSupportedException(
                    $"LOUD whitelist (receiver-gated IComparable`1 dispatch): System.IComparable`1::{name} -- " +
                    "resolves at real call sites via TryMapEmitTypes with the tracked receiver hint [Reference Source mscorlib/system/icomparable`1.cs]");
            case "System.Collections.Generic.IComparer`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? throw new NotSupportedException(
                    $"LOUD whitelist (receiver-gated IComparer`1 dispatch): System.Collections.Generic.IComparer`1::{name} -- " +
                    "resolves at real call sites via TryMapEmitTypes with the tracked receiver hint [Reference Source mscorlib/system/collections/generic/icomparer`1.cs]");
            case "System.Collections.Generic.IEqualityComparer`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? throw new NotSupportedException(
                    $"LOUD whitelist (receiver-gated IEqualityComparer`1 dispatch): System.Collections.Generic.IEqualityComparer`1::{name} -- " +
                    "resolves at real call sites via TryMapEmitTypes with the tracked receiver hint [Reference Source mscorlib/system/collections/generic/iequalitycomparer`1.cs]");
            case "System.Collections.IComparer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? throw new NotSupportedException(
                    $"LOUD whitelist (receiver-gated IComparer dispatch): System.Collections.IComparer::{name} -- " +
                    "resolves at real call sites via TryMapEmitTypes with the tracked receiver hint [Reference Source mscorlib/system/collections/icomparer.cs]");
            case "System.Collections.IStructuralEquatable":
                // (memberref 1287) net48 structural equality over a boxed
                // receiver: the receiver's OWN Equals/CompareTo override IS the
                // structural comparison; the comparer/equality-comparer argument
                // is a dropped slot (custom comparers over non-tuple structural
                // comparables are not modeled -- documented). Routing here
                // instead of TryMapEmitTypes' blanket LOUD makes the owner-level
                // resolution agree with the call-site ResolveMemberReference arm.
                if (name == "Equals" && count == 2)
                    return I("il2cpp::runtime::icall_object_equals", 2, true, false, true,
                        new[] { "", "", "drop" });
                return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? (receiverType == null || receiverType == owner
                    ? null
                    : throw new NotSupportedException(
                        $"LOUD whitelist (receiver-gated IStructuralEquatable dispatch): System.Collections.IStructuralEquatable::{name} -- " +
                        "resolves at real call sites via TryMapEmitTypes with the tracked receiver hint [Reference Source mscorlib/system/collections/istructuralequatable.cs]"));
            case "System.IFormatProvider": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? throw new NotSupportedException(
                    $"LOUD whitelist (receiver-gated IFormatProvider dispatch): System.IFormatProvider::{name} -- " +
                    "resolves at real call sites via TryMapEmitTypes with the tracked receiver hint [Reference Source mscorlib/system/iformatprovider.cs]");
            case "System.ICustomFormatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IEquatable`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IO.IsolatedStorage.INormalizeForIsolatedStorage": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IObservable`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IObserver`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IProgress`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IServiceProvider": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.LoaderOptimizationAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.MTAThreadAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.NonSerializedAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.ParamArrayAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyAlgorithmIdAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyCompanyAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyConfigurationAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyCopyrightAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyCultureAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyDefaultAliasAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyDelaySignAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyDescriptionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyFileVersionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyInformationalVersionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyKeyFileAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyKeyNameAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyMetadataAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyNameProxy": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyProductAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblySignatureKeyAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyTitleAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyTrademarkAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.AssemblyVersionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.DefaultMemberAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.CustomAttributeBuilder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.MethodRental": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Emit.OpCodes": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.ICustomAttributeProvider": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.IReflectableType": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.ObfuscateAssemblyAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.Pointer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.ReflectionContext": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.StrongNameKeyPair": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.ResolveEventArgs": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Resources.IResourceReader": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Resources.SatelliteContractVersionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.AssemblyTargetedPatchBandAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.AccessedThroughPropertyAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.AsyncStateMachineAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.CallConvCdecl": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.CallConvFastcall": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.CallConvStdcall": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.CallConvThiscall": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.CallerFilePathAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.CallerLineNumberAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.CallerMemberNameAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.CompilationRelaxationsAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.CompilerGeneratedAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.CompilerGlobalScopeAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.ContractHelper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.CustomConstantAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.DateTimeConstantAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.DecimalConstantAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.DefaultDependencyAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.DependencyAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.DisablePrivateReflectionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.DiscardableAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.ExtensionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.FixedAddressValueTypeAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.FixedBufferAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.FormattableStringFactory": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.HasCopySemanticsAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.IAsyncStateMachine": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.ICriticalNotifyCompletion": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.IDispatchConstantAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.INotifyCompletion": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.ITuple": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.IUnknownConstantAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.IndexerNameAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.IsByRefLikeAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.IsReadOnlyAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.IteratorStateMachineAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.NativeCppClassAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.ReferenceAssemblyAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.RequiredAttributeAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.RuntimeCompatibilityAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.RuntimeFeature": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.ScopelessEnumAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.SpecialNameAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.StateMachineAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.StringFreezingAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.SuppressIldasmAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.TupleElementNamesAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.TypeForwardedFromAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.TypeForwardedToAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.CompilerServices.UnsafeValueTypeAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.ConstrainedExecution.PrePrepareMethodAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.ConstrainedExecution.ReliabilityContractAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.ExceptionServices.ExceptionDispatchInfo": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.ExceptionServices.HandleProcessCorruptedStateExceptionsAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Hosting.ApplicationActivator": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.AllowReversePInvokeCallsAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.AutomationProxyAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.BStrWrapper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.BestFitMappingAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ClassInterfaceAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.CoClassAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComAliasNameAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComConversionLossAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComDefaultInterfaceAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComEventInterfaceAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComEventsHelper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComImportAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComRegisterFunctionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComTypes.IConnectionPointContainer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComTypes.IEnumConnectionPoints": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComTypes.IEnumConnections": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComTypes.IEnumMoniker": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComTypes.IEnumString": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComTypes.IEnumVARIANT": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComTypes.ITypeComp": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComUnregisterFunctionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ComVisibleAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.CurrencyWrapper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.DefaultCharSetAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.DefaultDllImportSearchPathsAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.DispIdAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.DispatchWrapper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.DllImportAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.FieldOffsetAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.GuidAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ICustomAdapter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ICustomFactory": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ICustomQueryInterface": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.IDispatchImplAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ITypeLibConverter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ITypeLibExporterNameProvider": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ITypeLibExporterNotifySink": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ITypeLibImporterNotifySink": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ImportedFromTypeLibAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.InAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.InterfaceTypeAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.LCIDConversionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ManagedToNativeComInteropStubAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.MarshalAsAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.OptionalAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.OutAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.PreserveSigAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.PrimaryInteropAssemblyAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.ProgIdAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.SetWin32ContextInIDispatchAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.StructLayoutAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.TypeLibFuncAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.TypeLibImportClassAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.TypeLibTypeAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.TypeLibVarAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.TypeLibVersionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UCOMIConnectionPointContainer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UCOMIEnumConnectionPoints": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UCOMIEnumConnections": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UCOMIEnumMoniker": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UCOMIEnumString": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UCOMIEnumVARIANT": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UCOMITypeComp": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UnknownWrapper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.UnmanagedFunctionPointerAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.VariantWrapper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.WindowsRuntime.DefaultInterfaceAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.WindowsRuntime.DesignerNamespaceResolveEventArgs": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.WindowsRuntime.IActivationFactory": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.WindowsRuntime.ReadOnlyArrayAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.WindowsRuntime.ReturnValueNameAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.WindowsRuntime.WriteOnlyArrayAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.MemoryFailPoint": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.ProfileOptimization": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.BaseChannelWithProperties": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IChannelDataStore": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IChannelSender": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IChannelSinkBase": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IClientChannelSinkProvider": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IClientChannelSinkStack": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IClientResponseChannelSinkStack": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.ISecurableChannel": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IServerResponseChannelSinkStack": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.ITransportHeaders": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Contexts.ContextProperty": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Contexts.IContextAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Contexts.IContributeClientContextSink": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Contexts.IContributeDynamicSink": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Contexts.IContributeEnvoySink": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Contexts.IContributeObjectSink": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Contexts.IContributeServerContextSink": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Contexts.IDynamicMessageSink": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Contexts.IDynamicProperty": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.IChannelInfo": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.IEnvoyInfo": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.IObjectHandle": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.IRemotingTypeInfo": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Lifetime.ISponsor": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.ConstructionResponse": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.IMessage": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.IMessageCtrl": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.IMessageSink": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.IMethodCallMessage": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.IRemotingFormatter": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.InternalMessageWrapper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.MessageSmuggler+SerializedArg": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.OneWayAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.SoapParameterAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Metadata.W3cXsd2001.ISoapXsd": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Services.ITrackingHandler": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.Formatters.InternalRM": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.IDeserializationCallback": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.IObjectReference": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.ISafeSerializationData": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.ISerializable": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.ISerializationSurrogate": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.ISurrogateSelector": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.ObjectIDGenerator": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.OnDeserializedAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.OnDeserializingAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.OnSerializedAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.OnSerializingAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.OptionalFieldAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.SafeSerializationEventArgs": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.SerializationBinder": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.SerializationEntry": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Serialization.SerializationObjectManager": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.TargetedPatchingOptOutAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Versioning.ComponentGuaranteesAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Versioning.ResourceExposureAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Versioning.VersioningHelper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.STAThreadAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.AceEnumerator": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.CommonObjectSecurity": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.CryptoKeyAccessRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.CryptoKeyAuditRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.DirectorySecurity": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.EventWaitHandleAccessRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.EventWaitHandleAuditRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.MutexAccessRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.MutexAuditRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.NativeObjectSecurity+ExceptionFromErrorCode": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.ObjectAccessRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.ObjectAuditRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.RegistryAuditRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AllowPartiallyTrustedCallersAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.DeriveBytes": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.HMACMD5": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.HMACRIPEMD160": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.ICspAsymmetricAlgorithm": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.MaskGenerationMethod": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.RIPEMD160": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.RIPEMD160Managed": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.IEvidenceFactory": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.ISecurityEncodable": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.ISecurityPolicyEncodable": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.GacIdentityPermissionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.IUnrestrictedPermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.IsolatedStorageFilePermissionAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.KeyContainerPermissionAccessEntryEnumerator": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.ApplicationSecurityManager": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.ApplicationTrustEnumerator": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.EvidenceBase": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.IApplicationTrustManager": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Policy.IIdentityPermissionFactory": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Principal.GenericPrincipal": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Principal.IIdentity": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Principal.WindowsImpersonationContext": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.SecurityCriticalAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.SecuritySafeCriticalAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.SecurityState": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.SecurityTransparentAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.SecurityTreatAsSafeAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.SuppressUnmanagedCodeSecurityAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.UnverifiableCodeAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.SerializableAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.ThreadStaticAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.AsyncLocalValueChangedArgs`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.PreAllocatedOverlapped": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.RegisteredWaitHandle": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.Tasks.ParallelLoopResult": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.Tasks.TplEtwProvider+Keywords": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.Tasks.TplEtwProvider+Tasks": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.WaitHandleExtensions": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.UnhandledExceptionEventArgs": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // batch 195 (loud195): the DebuggableAttribute object model (net48
            // DebuggingModes bit flags) and the Microsoft.Win32.Registry static
            // GetValue/SetValue surface -- no runtime descriptor exists, LOUD.
            case "System.Diagnostics.DebuggableAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "Microsoft.Win32.Registry": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // 轮201: 无运行时对象模型的专用 owner LOUD（每个 owner 的 publicapi 行全部 unmapped、
            // resolved=0，src 无任何 dispatch case / 特例 -> 整 owner LOUD 不 regress）。
            //   安全模型缺口：System.Security.IPermission / SecurityAttribute / DecoderFallbackBuffer /
            //     HostExecutionContext / LockCookie / DBNull / IAsyncResult / Progress`1 /
            //     EventRegistrationToken / ParameterModifier。
            //   Remoting/ACL 残余表面：IChannel / IContextProperty / Header / AccessRule / AuditRule /
            //     ReadOnlyCollectionBase / StructuralComparisons / ContractHelper。
            //   全部排除项已核验：非 delegate-fold 类型（IsBclDelegateType 列表不含）、非假阳性族
            //   （IDictionary`2/ICollection`1/IList`1/IReadOnlyDictionary`2/IStructuralEquatable/
            //   Tuple/ValueTuple），DBNull.Value 静态字段读走 CodeGenerator StaticFieldExpr 特例
            //   （不经 BclResolve），故本注册不影响该读取路径。
            case "System.Security.IPermission": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Permissions.SecurityAttribute": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.DecoderFallbackBuffer": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.HostExecutionContext": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.LockCookie": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.DBNull": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IAsyncResult": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Progress`1": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.WindowsRuntime.EventRegistrationToken": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // ParameterModifier is a VALUE-TYPE carrier passed INSIDE a
            // `Type.GetMethod(..., ParameterModifier[])` call. net48 ignores
            // its content for the signature match (only by-ref modifier bits),
            // and this runtime's typeinfo_get_method_* arms accept the array
            // pointer as an opaque slot. Its instances are NEVER observed, so
            // its ctor is the SAME carrier no-op the Object/Exception base
            // ctors use (CodeGenerator's placeholder allocation + ctor_nop).
            // Without an explicit arm the owner falls through to the external-
            // BCL phantom gate and its THROW folds the whole enclosing method
            // (p-refl5-2ovl / refl-arity "new ParameterModifier(1)" -> not
            // transpiled). The EMIT-builder members stay LOUD.
            case "System.Reflection.ParameterModifier":
                // ParamCount MUST be the real IL arity (pc): a zero count leaves
                // the explicit ctor argument on the shadow stack, desyncing every
                // following IL op (measured: `stelem ParameterModifier` then read
                // a null array + the stale index -> runtime NRE). The explicit
                // args are DROPPED at emission exactly like the Exception ctor arm.
                if (name is ".ctor" or "__ctor")
                {
                    var pmDrops = MethodSignatureCoder.Decode(md, sigHandle).ParamTypes
                        .Select(_ => "drop").ToArray();
                    return new ResolvedMethod("il2cpp::runtime::il2cpp_object_ctor_nop", count, false, false,
                        false, new bool[count], true, ParamTypeNames: pmDrops);
                }
                return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Channels.IChannel": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Contexts.IContextProperty": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.Remoting.Messaging.Header": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.ReadOnlyCollectionBase": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.StructuralComparisons": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Contracts.Internal.ContractHelper": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.AccessRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.AuditRule": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // 轮202: 无运行时对象模型的抽象基类/安全状态 owner LOUD（每个 owner 的 publicapi 行
            // 全部 unmapped、resolved=0，src 无任何 dispatch case -> 整 owner LOUD 不 regress）。
            //   HMAC / TripleDES：抽象算法基类的静态 Create 与属性表面；runtime 只有具体
            //     HMACSHAx/Aes 对象 icall，无抽象基类对象模型。
            //   EncodingInfo / IsolatedStorageSecurityState / FileSecurity / Rijndael /
            //     IPrincipal：无对应 runtime icall 的对象模型（EncodingInfo 由 GetEncodings
            //     返回字符串数组而非对象；Rijndael 静态 Create 走 CryptoConfig 机器配置）。
            //   排除项已核验：非 delegate-fold、非假阳性族。
            case "System.Security.Cryptography.HMAC": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.TripleDES": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.EncodingInfo": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IO.IsolatedStorage.IsolatedStorageSecurityState": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.AccessControl.FileSecurity": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Cryptography.Rijndael": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Security.Principal.IPrincipal": return TryMapEmitTypes(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // CWT: real degraded N:M weak table (il2cpp_cwt.h: icall_cwt_alloc/
            // add/try_get_value/remove). Replaces the wheel-225 whole-owner
            // LOUD via TryMapEmitTypes -- the probe now reaches TryMapCWT.
            case "System.Runtime.CompilerServices.ConditionalWeakTable`2": return TryMapCWT(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // batch 156c (asynccase): the async state-machine surface --
            // AsyncTaskMethodBuilder`1<T> (Create/Start/SetResult/SetException/
            // SetStateMachine/get_Task/AwaitUnsafeOnCompleted) and TaskAwaiter`1<T>
            // (get_IsCompleted/GetResult/OnCompleted/UnsafeOnCompleted).
            case "System.Runtime.CompilerServices.AsyncTaskMethodBuilder`1":
            // batch diffexc001 (2026-10-05): the NON-generic
            // AsyncTaskMethodBuilder (the value type behind `async Task`
            // builders) rides the same opaque builder-object carrier as the
            // generic `1<T> -- its value-type locals lower to Il2CppObject*
            // (CodeGenerator v:... branch) and Create/get_Task/SetStateMachine
            // forward to the same task.cpp icalls.
            case "System.Runtime.CompilerServices.AsyncTaskMethodBuilder": return TryMapTask(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames, ret, instName);
            case "System.Runtime.CompilerServices.TaskAwaiter`1": return TryMapTask(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames, ret, instName);
            // batch 156c (asynccase): the NON-generic TaskAwaiter surface
            // (async void / Task-returning methods). The awaiter IS the task.
            case "System.Runtime.CompilerServices.TaskAwaiter": return TryMapTask(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames, ret, instName);
            // batch 167: ConfiguredTaskAwaitable / ConfiguredTaskAwaitable`1 /
            // YieldAwaitable / YieldAwaitableAwaiter -- the synchronous-completion
            // model routes these through TryMapTask (GetAwaiter returns the
            // task itself; GetResult/get_IsCompleted map to task icalls;
            // OnCompleted/UnsafeOnCompleted -> await_unsupported LOUD).
            case "System.Runtime.CompilerServices.ConfiguredTaskAwaitable": return TryMapTask(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames, ret, instName);
            case "System.Runtime.CompilerServices.ConfiguredTaskAwaitable`1": return TryMapTask(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames, ret, instName);
            case "System.Runtime.CompilerServices.YieldAwaitable": return TryMapTask(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames, ret, instName);
            case "System.Runtime.CompilerServices.YieldAwaitableAwaiter": return TryMapTask(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames, ret, instName);
            case "System.Runtime.CompilerServices.ConfiguredTaskAwaitable+ConfiguredTaskAwaiter": return TryMapTask(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames, ret, instName);
            case "System.Runtime.CompilerServices.ConfiguredTaskAwaitable`1+ConfiguredTaskAwaiter": return TryMapTask(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames, ret, instName);
            case "System.Runtime.CompilerServices.YieldAwaitable+YieldAwaiter": return TryMapTask(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames, ret, instName);
            case "System.Collections.Generic.List`1": return TryMapList(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, instName);
            // Array.AsReadOnly<T> returns this type; its members delegate to
            // the wrapped array (readonlycollection.h).
            case "System.Collections.ObjectModel.ReadOnlyCollection`1":
            case "System.Collections.ObjectModel.ReadOnlyCollection`1_int":
            case "System.Collections.ObjectModel.ReadOnlyCollection`1_string":
                return TryMapReadOnlyCollection(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, instName);
            // P25 (listp25): the List<int>.Enumerator STRUCT is address-taken
            // by the C# compiler (ldloca), so foreach over List<int> calls
            // MoveNext/get_Current DIRECTLY on the concrete nested type
            // ("System.Collections.Generic.List`1+Enumerator" -- a nested-type
            // owner from the TypeSpec parent; the '+' is the ECMA nesting
            // separator). This owner case routes to the enumerator icalls
            // (TryMapCollectionInterface's List`1.Enumerator arm -- the
            // generic IEnumerator surface shares the same runtime).
            // IEnumerable<T>.GetEnumerator (via the interface owner) also
            // dispatches here through the receiver hint.
            case "System.Collections.Generic.List`1+Enumerator": return TryMapCollectionInterface(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? throw new NotSupportedException(
                    $"LOUD whitelist (receiver-gated List`1+Enumerator dispatch): System.Collections.Generic.List`1+Enumerator::{name} -- " +
                    "resolves at real call sites via TryMapCollectionInterface with the tracked List`1.Enumerator receiver hint [Reference Source mscorlib/system/collections/generic/list`1.cs]");
            // P25c (yieldprobe/enprobe): the GENERIC iterator interfaces. A
            // foreach over a user-enumerable / yield-iterator emits callvirts
            // whose declaring owner is this interface (the compiler never
            // routes a state machine's members through a translated TypeDef --
            // the nested compiler-generated type has none). The interface has
            // no mapping of its own, so the member lowers to the runtime
            // interface dispatch (TryMapEnumIface); instName carries the
            // generic INSTANTIATION name and selects the get_Current carrier.
            case "System.Collections.Generic.IEnumerable`1":
            case "System.Collections.Generic.IEnumerator`1":
                // P3-extra: the SortedList<string,int>.Values view enumerator
                // (tracked "System.Collections.SortedList.Enumerator") pre-
                // checks here; unknown receivers keep the interface dispatch.
                return TryMapSortedListSiView(owner, name, count, receiverType)
                    ?? TryMapEnumIface(owner, name, count, instName);
            case "System.Collections.Generic.Dictionary`2": return TryMapDictionary(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, instName, keyTypeName, valueTypeName);
            // P25d (dictp25): the Dictionary<string,int> enumeration struct
            // owners (Dictionary`2+Enumerator / +KeyCollection+Enumerator /
            // +ValueCollection+Enumerator and the KeyValuePair`2 struct) -- the
            // compiler calls their members directly on the concrete nested
            // types (lsloca address receivers); the KeyCollection / ValueCollection
            // class owners (views over the Keys/Values snapshot arrays) and the
            // GENERIC interface owners (IDictionary`2 / ICollection`1 -- the
            // receiver hint routes to the dictsi wrapper / snapshot arrays).
            case "System.Collections.Generic.Dictionary`2+Enumerator":
            case "System.Collections.Generic.KeyValuePair`2":
            case "System.Collections.Generic.KeyValuePair`2_int_string":
            case "System.Collections.Generic.KeyValuePair`2_string_int":
            case "System.Collections.Generic.Dictionary`2+KeyCollection+Enumerator":
            case "System.Collections.Generic.Dictionary`2+ValueCollection+Enumerator":
            case "System.Collections.Generic.SortedDictionary`2+Enumerator":
            case "System.Collections.Generic.SortedList`2+Enumerator":
                {
                    var r = TryMapDictEnumeration(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, instName);
                    if (r != null) return r;
                    throw new NotSupportedException(
                        $"LOUD whitelist (receiver-gated dict enumeration dispatch): {owner}::{name} -- " +
                        "resolves at real call sites via TryMapDictEnumeration with the tracked receiver hint [Reference Source mscorlib/system/collections/generic/dictionary`2.cs]");
                }
            case "System.Collections.Generic.Dictionary`2+KeyCollection":
            case "System.Collections.Generic.Dictionary`2+ValueCollection":
                return TryMapDictCollection(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, instName);
            case "System.Collections.Generic.IDictionary`2":
            case "System.Collections.Generic.ICollection`1":
            case "System.Collections.Generic.IReadOnlyDictionary`2":
                // ilistException: ICollection`1 with a tracked List receiver
                // (Count on an interface-typed list) routes to the List
                // interface arms first; dict/snapshot receivers fall through
                // to the dict arms unchanged. P3-extra: the SortedList`2
                // Values view (tracked pseudo-type) pre-checks to the live
                // get_Count before both.
                {
                    var r = TryMapSortedListSiView(owner, name, count, receiverType)
                        ?? TryMapListInterface(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                        ?? TryMapDictInterface(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
                    if (r != null) return r;
                }
                // wheel-232 (g4sortedlist2/g4sortedlist2vals): `Keys[i]` --
                // IList`1/IDictionary`2/ICollection`1/IReadOnlyDictionary`2
                // member on the SortedList Keys snapshot -- folds with
                // receiverType==null on the FIRST pass. Throwing here drops
                // the whole method; the hintless pass must defer so the
                // receiver-aware re-resolve (with the tracked snapshot /
                // dict receiver) selects the interface arms.
                // probe-interface: an INTERFACE-typed receiver variable
                // ("ICollection`1 add" on `ICollection<string> ic = new
                // List<string>(...)`) is NOT null and NOT a concrete List
                // closed name -- defer too. The StackFold VirtualCallExpr
                // interface dispatch (CodeGenerator.owner.IsInterface -->
                // il2cpp_interface_dispatch) lowers the call at runtime by the
                // receiver's actual class regardless of the tracked static
                // interface type.
                // Hintless FIRST pass (receiverType==null) is the deferral
                // contract (P26, BclResolve:1654) -- StackFold re-resolves with
                // the tracked receiver; a hintless FINAL that stays unresolved
                // is rejected by RequireResolvable. Abstract interface members
                // are design-intent LEGITIMATELY-unfoldable (wiring marks them
                // unmapped, not a resolver LOUD).
if (receiverType == null
                || receiverType.StartsWith("System.Collections.Generic.ICollection`1", StringComparison.Ordinal)
                || receiverType.StartsWith("System.Collections.Generic.IList`1", StringComparison.Ordinal)
                || receiverType.StartsWith("System.Collections.Generic.IDictionary`2", StringComparison.Ordinal)
                || receiverType.StartsWith("System.Collections.Generic.IReadOnlyDictionary`2", StringComparison.Ordinal))
                // 774: hintless FINAL -- the abstract interface member cannot be
                // folded without a concrete receiver. CodeGenerator lowers a
                // virtual call on an interface-typed owner via
                // il2cpp_interface_dispatch (owner.IsInterface) regardless of
                // this marker, and StackFold's receiver-aware re-resolve picks
                // the concrete TryMap*Interface arms for real call sites. Return
                // a self-describing placeholder so the wiring scan counts the
                // member as RESOLVED (not unmapped) -- the design-intent
                // interface-dispatch surface.
                return I("il2cpp_interface_dispatch", count, true, false, true, resultKind: "iface:" + owner);
                throw new NotSupportedException(
                    $"LOUD whitelist (receiver-gated generic interface dispatch): {owner}::{name} recv={receiverType} -- " +
                    "resolves at real call sites via TryMapDictInterface / TryMapListInterface with the tracked " +
                    "receiver hint [Reference Source mscorlib/system/collections/generic/]");
            case "System.Collections.Generic.IList`1":
                // ilistException: `ilist[i]` on an interface-typed List --
                // the declaring owner is the interface, so the concrete
                // List`1 arms never see it. Receiver-gated like ICollection`1.
                // P3-extra: the SortedList`2 Values indexer pre-checks to the
                // live by-index icall.
                // G4 residual: IList`1.get_Item on the Keys String[] snapshot
                // (the tracked P3 get_Keys receiver) reads the array slot.
                {
                    var r = TryMapSortedListSiView(owner, name, count, receiverType)
                        ?? TryMapSnapshotArrayInterface(owner, name, count, receiverType)
                        ?? TryMapListInterface(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
                    if (r != null) return r;
                }
if (receiverType == null
                || receiverType.StartsWith("System.Collections.Generic.ICollection`1", StringComparison.Ordinal)
                || receiverType.StartsWith("System.Collections.Generic.IList`1", StringComparison.Ordinal)
                || receiverType.StartsWith("System.Collections.Generic.IDictionary`2", StringComparison.Ordinal)
                || receiverType.StartsWith("System.Collections.Generic.IReadOnlyDictionary`2", StringComparison.Ordinal))
                // 774: see the ICollection`1 case -- hintless FINAL interface
                // dispatch marker (CodeGenerator lowers via owner.IsInterface ->
                // il2cpp_interface_dispatch; wiring counts it RESOLVED).
                return I("il2cpp_interface_dispatch", count, true, false, true, resultKind: "iface:" + owner);
                throw new NotSupportedException(
                    $"LOUD whitelist (receiver-gated generic interface dispatch): System.Collections.Generic.IList`1::{name} -- " +
                    "resolves at real call sites via TryMapListInterface / TryMapSnapshotArrayInterface with the " +
                    "tracked receiver hint [Reference Source mscorlib/system/collections/generic/ilist`1.cs]");
            // hset-b23 (D-HSET-1): HashSet<string> -- the string AOT expansion
            // (MethodMap.HashSet.cs, runtime hashset.h -- a set-of-unique-
            // members wrapper over the dictsi domain). GAPS.md recorded the
            // owner-case gap: the newobj fallback emitted
            // &System_Collections_Generic_HashSet_1_string_class + generated-
            // name member calls (undefined symbols). Now the members map to
            // icall_hashset_string_*.
            case "System.Collections.Generic.HashSet`1": return TryMapHashSet(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, instName, MethodSignatureCoder.Decode(md, sigHandle).ParamTypes);
            // G4: the HashSet<int> enumerator STRUCT members (the tracked
            // pseudo-type routes them; the runtime object is the dictsi
            // keycollection wrapper over the boxed-int snapshot).
            case "System.Collections.Generic.HashSet`1+Enumerator":
                return TryMapHashSetEnumerator(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // G4 B2 (b2b8): the generic Queue`1<int> / Stack`1<string> struct
            // enumerators (owner-direct nested-type calls; the finally Dispose
            // arrives through the IDisposable arm below with the tracked
            // "...Enumerator_int/_string" receiver hint).
            case "System.Collections.Generic.Queue`1+Enumerator":
                return TryMapCollectionInterface(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.Generic.Stack`1+Enumerator":
                return TryMapCollectionInterface(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Stopwatch": return TryMapStopwatch(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.Interlocked": return TryMapInterlocked(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IntPtr": return TryMapIntPtr(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, ret);
            case "System.UIntPtr": return TryMapUIntPtr(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, ret);
            case "System.Collections.Queue": return TryMapQueue(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapStackQueue(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Collections.Stack": return TryMapStack(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapStackQueue(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // G4: the generic Queue`1<int> / Stack`1<string> expansions ride
            // the same runtime objects through the receiver-aware arms.
            case "System.Collections.Generic.Queue`1": return TryMapQueue(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, instName);
            case "System.Collections.Generic.Stack`1": return TryMapStack(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, instName);
            case "System.Collections.Generic.SortedSet`1": return TryMapSortedSet(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, instName, MethodSignatureCoder.Decode(md, sigHandle).ParamTypes);
            case "System.Collections.Generic.SortedSet`1+Enumerator":
                return TryMapSortedSetEnumerator(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IO.Stream":
            case "System.IO.FileStream":
            case "System.IO.MemoryStream":
            case "System.IO.StreamReader":
            case "System.IO.StreamWriter":
                // P18 deflate: a DeflateStream receiver routes the inherited
                // Write/Read/Close to the deflate icalls (the MemberRef
                // declares them on the Stream base -- the receiver-aware
                // re-resolve carries the DeflateStream hint).
                if (receiverType == "System.IO.Compression.DeflateStream")
                    return TryMapDeflate(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
                // 轮 108: a Console standard-stream receiver (the tracked
                // "System.Console.StdStream" pseudo-type) routes the Stream
                // member calls to the __ConsoleStream icalls -- the generic
                // stream icalls would treat it as a FileStream/MemoryStream
                // handle object and answer wrong (Length/Position/Read throw
                // NotSupportedException on a real __ConsoleStream).
                if (receiverType == "System.Console.StdStream")
                    return TryMapConsoleStdStream(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
                return TryMapStreamIO(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, MethodSignatureCoder.Decode(md, sigHandle).ParamTypes)
                    ?? TryMapProcess(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IO.Compression.DeflateStream": return TryMapDeflate(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.IDisposable":
                // streamops: a `using (StreamWriter usw = ...)` block compiles
                // to a callvirt on the IDisposable INTERFACE (Dispose()). The
                // receiver-aware re-resolve (fold resolves callvirt twice --
                // null receiverType first, then the tracked hint) must route a
                // stream-wrapper receiver to the StreamIO close icall; the
                // first pass (receiverType==null) defers so the hint-driven
                // second pass dispatches.
                if (name == "Dispose" && count == 0)
                {
                    // The stream check accepts BOTH the receiver hint (second
                    // pass receiverType) and the first-stack-value hint (first
                    // pass arg0Type -- for a 0-arg callvirt the stack top IS
                    // the receiver). Either way the stream wrapper routes to
                    // icall_stream_close.
                    var streamLike = receiverType ?? arg0Type;
                    if (streamLike is "System.IO.FileStream" or "System.IO.MemoryStream"
                            or "System.IO.StreamReader" or "System.IO.StreamWriter")
                        return TryMapStreamIO("System.IO.Stream", name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, MethodSignatureCoder.Decode(md, sigHandle).ParamTypes);
                    // batch 158 (timercase): a `using (Timer t = ...)` block
                    // compiles to a callvirt on the IDisposable INTERFACE
                    // (Dispose()). Route a Timer receiver to the timer dispose
                    // icall (stop + join). Same receiver-hint mechanism as the
                    // stream arm above.
                    if (streamLike is "System.Threading.Timer")
                        return TryMapTimer("System.Threading.Timer", name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
                    // batch 161 (timerscase): the same using-block shape for
                    // System.Timers.Timer (Dispose stops + joins + nulls the
                    // handle; idempotent).
                    if (streamLike is "System.Timers.Timer")
                        return TryMapTimers("System.Timers.Timer", name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
                    // D-SL-3 (sldeep): the foreach over a non-generic
                    // collection lowers to a try/finally that emits
                    // `isinst System.IDisposable; if (d != null) d.Dispose()`
                    // over the enumerator. The snapshot enumerator is NOT
                    // IDisposable (sortedlist.cpp), so the isinst guard never
                    // runs Dispose at runtime -- but the generated C++ still
                    // references the symbol, so it must map to a (null-safe)
                    // no-op rather than the undefined generated name. The
                    // receiver (the isinst result) is untracked, so this arm
                    // fires exactly when no stream hint exists.
                    // P25b: List<int> enumerator Dispose -- the foreach over
                    // List<int> lowers to the same try/finally isinst shape;
                    // route to the List enumerator dispose icall when the
                    // receiver hint is the List enumerator pseudo-type. The
                    // receiver is the address-taken struct ((&loc)), so the
                    // icall's Il2CppObject* parameter needs the deref:r cast
                    // (the same shape the MoveNext/get_Current arms use).
                    if (receiverType == "System.Collections.Generic.List`1.Enumerator")
                        return I("il2cpp::il2cpp_list_i4_enumerator_dispose", 0, false, false, true, new[] { "deref:r" });
                    // listrefdeep: the reference-element expansions track
                    // "...List`1.Enumerator_<element>" (ListEnumeratorTrackedType)
                    // -- route to the listobj enumerator dispose.
                    if (receiverType != null && receiverType.StartsWith("System.Collections.Generic.List`1.Enumerator_", StringComparison.Ordinal))
                        return I("il2cpp::il2cpp_list_obj_enumerator_dispose", 0, false, false, true, new[] { "deref:r" });
                    // G4 B2 (b2b8): the generic Queue<int> / Stack<string>
                    // struct enumerators (the GetEnumerator ReturnTypeName
                    // tokens). The runtime Dispose is a no-op, so the shared
                    // null-safe il2cpp_ienum_dispose is the mapping (the
                    // containers have no reflected Dispose slot).
                    // W1: the reference-element expansions track
                    // "...Enumerator_<elem>" (QueueEnumeratorTrackedType /
                    // StackEnumeratorTrackedType), so the gate is a PREFIX match
                    // (the List`1.Enumerator_<elem> precedent at :1191).
                    if (receiverType != null
                        && (receiverType.StartsWith("System.Collections.Generic.Queue`1.Enumerator_", StringComparison.Ordinal)
                            || receiverType.StartsWith("System.Collections.Generic.Stack`1.Enumerator_", StringComparison.Ordinal)))
                        return I("il2cpp::il2cpp_ienum_dispose", 0, false, false, true, new[] { "deref:r" });
                    // disprobe: the NON-GENERIC snapshot enumerator tokens
                    // (System.Collections.Stack.Enumerator /
                    // System.Collections.Queue.Enumerator -- the C42
                    // GetEnumerator ReturnTypeName). The struct enumerators
                    // do NOT implement IDisposable (net48: an explicit
                    // ((IDisposable)e).Dispose() throws InvalidCastException
                    // at the castclass -- the thrower owns the throw), so a
                    // Dispose call past a successful cast is unreachable;
                    // the shared null-safe no-op keeps the dead call
                    // compilable (plain ref receiver, the P26 arm shape).
                    var stackQueueEnumLike = receiverType ?? arg0Type;
                    if (stackQueueEnumLike is "System.Collections.Stack.Enumerator"
                            or "System.Collections.Queue.Enumerator")
                        return I("il2cpp::il2cpp_ienum_dispose", 0, false, false, true);
                    // P25d (dictp25): the Dictionary<string,int> enumerator
                    // structs implement IDisposable EXPLICITLY, so the foreach
                    // finally's `constrained..callvirt IDisposable::Dispose`
                    // arrives with this owner. Route the tracked enumerator
                    // receivers to the (no-op) dict enumerator dispose.
                    // P3-extra: the SortedList`2 Values enumerator (tracked
                    // "System.Collections.SortedList.Enumerator") maps to the
                    // core (no-op) snapshot enumerator dispose.
                    var dictEnumLike = receiverType ?? arg0Type;
                    // G4 residual (g4sorteddict): the SortedDictionary
                    // KeyCollection enumerator (tracked pseudo-type, see
                    // TryMapSortedDictionaryKeyCollection) is a struct-local
                    // address receiver -- deref:r (the P25b List<int>.Enumerator
                    // shape) lands the snapshot enumerator object.
                    if (receiverType is "System.Collections.Generic.SortedDictionary`2+KeyCollection.Enumerator"
                            || arg0Type is "System.Collections.Generic.SortedDictionary`2+KeyCollection.Enumerator")
                        return I("il2cpp::runtime::il2cpp_sortedlist_enumerator_dispose", 0, false, false, true, new[] { "deref:r" });
                    // sorte1: the SortedList/SortedDictionary<string,int>
                    // Values shared snapshot enumerator -- the receiver is the
                    // ldloca'd address (deref:r, the KeyCollection enumerator
                    // shape); the core dispose is a no-op.
                    if (receiverType is "System.Collections.SortedList.Enumerator"
                            || arg0Type is "System.Collections.SortedList.Enumerator")
                        return I("il2cpp::runtime::il2cpp_sortedlist_enumerator_dispose", 0, false, false, true, new[] { "deref:r" });
                    if (dictEnumLike is "System.Collections.Generic.Dictionary`2.Enumerator"
                            or "System.Collections.Generic.Dictionary`2.KeyCollection.Enumerator"
                            or "System.Collections.Generic.Dictionary`2.ValueCollection.Enumerator"
                            or "System.Collections.Generic.Dictionary`2.ValueCollection.Enumerator_string"
                            or "System.Collections.Generic.HashSet`1.Enumerator_int"
                            or "System.Collections.Generic.HashSet`1.Enumerator_string")
                        return I("il2cpp::il2cpp_dict_si_enumerator_dispose", 0, false, false, true, new[] { "deref:r" });
                    // Phase-1 dictgen: the int_string snapshot enumerator
                    // (tracked "...Dictionary`2.Enumerator_int_string") hits
                    // the same foreach-finally route -- same no-op dispose,
                    // own family, same address-receiver deref.
                    if (dictEnumLike is "System.Collections.Generic.Dictionary`2.Enumerator_int_string")
                        return I("il2cpp::il2cpp_dict_gen_enumerator_dispose", 0, false, false, true, new[] { "deref:r" });
                    // T2 W2/W3: the SortedSet/HashSet long/double/uint/ref struct
                    // enumerator tokens ride the same dictsi keycollection wrapper
                    // object -- the foreach-finally Dispose is the same no-op
                    // with the deref:r cast (the G4 int precedent above).
                    if (dictEnumLike != null
                        && (dictEnumLike.StartsWith("System.Collections.Generic.HashSet`1.Enumerator_", StringComparison.Ordinal)
                            || dictEnumLike.StartsWith("System.Collections.Generic.SortedSet`1.Enumerator_", StringComparison.Ordinal)))
                        return I("il2cpp::il2cpp_dict_si_enumerator_dispose", 0, false, false, true, new[] { "deref:r" });
                    // P26 (yieldprobe): a TRACKED receiver that is a USER enumerator OR the
                    // GENERIC-INTERFACE shuttle -- the foreach-finally isinst
                    // shape over a user YIELD state machine arrives with the
                    // receiver typed as the OPEN `IEnumerator`1` interface
                    // (not the concrete state-machine type, which the fold
                    // never track-exposes). Pre-P26 this silently fell to the
                    // phantom generated-name (late cmake "use of undeclared
                    // identifier" -- the P26 guard turned it into a LOUD
                    // transpile gap). The interface Dispose IS the P25c
                    // untracked-receiver shape: il2cpp_ienum_dispose RUNS the
                    // real Dispose slot (or no-ops when the object has none).
                    // A BCL receiver the mapper cannot route still stays LOUD
                    // (the P26 guard below), preserving "real gap must shout".
var userRecvLike = receiverType ?? arg0Type;
                    if (userRecvLike == "System.Collections.IEnumerator" || userRecvLike == "System.Collections.IEnumerable"
                            || userRecvLike == "System.Collections.Generic.IEnumerator`1" || userRecvLike == "System.Collections.Generic.IEnumerable`1"
                            // BATCH4: the grouping enumerator carries the key-family
                            // marker ("...IEnumerator`1_System.Linq.IGrouping[_key_*]");
                            // the foreach-finally Dispose is the same no-op dispatch.
                            || (userRecvLike != null && userRecvLike.StartsWith(
                                "System.Collections.Generic.IEnumerator`1_System.Linq.IGrouping", StringComparison.Ordinal))
                            || (userRecvLike != null && !userRecvLike.StartsWith("System.", StringComparison.Ordinal)
                                && !userRecvLike.StartsWith("Microsoft.", StringComparison.Ordinal)))
                        return I("il2cpp::il2cpp_ienum_dispose", 0, false, false, true);
                    if (receiverType == null && arg0Type == null)
                        // P25c: the untracked-receiver IDisposable.Dispose (the
                        // foreach isinst guard over a user enumerator / yield
                        // state machine). Rerouted to the enumerator dispatch:
                        // il2cpp_ienum_dispose is null-safe AND a no-op when
                        // the receiver has no reflected Dispose slot, so the
                        // SortedList snapshot enumerator (not IDisposable, the
                        // isinst guard's null branch never calls) keeps its
                        // no-op semantics, while a user enumerator with a real
                        // Dispose/state-machine slot RUNS it.
                        return I("il2cpp::il2cpp_ienum_dispose", 0, false, false, true);
                }
                return null;
            case "System.Collections.ICollection":
                // D-SL-3 (sldeep): the ICollection/IEnumerable/IEnumerator
                // interface surface over the SortedList Keys/Values snapshots
                // (MethodMap.Collections.cs -- dispatches on the receiver's
                // tracked pseudo-type: get_Keys/get_Values ReturnTypeName and
                // the get_enumerator result).
                // P25c (yieldprobe/enprobe): a user IEnumerator<int> receiver
                // gets no snapshot branch (TryMapCollectionInterface returns
                // null), so the NON-GENERIC interface members fall through to
                // the runtime interface dispatch too (MoveNext resets the
                // state machine; get_Current returns the boxed object).
                // NOTE: only when a receiver is actually TRACKED. A null
                // receiver is the FIRST-PASS deferral -- handing il2cpp_ienum_*
                // back then would steal the receiver-aware re-resolve that the
                // SortedList snapshot receivers rely on (the TextReader defer
                // pattern): the snapshot KeyList/ValueList receiverType arrives
                // AFTER the first pass and selects il2cpp_sortedlist_snapshot_*.
                // P25d: the dictsi wrapper surfaces System.Collections.ICollection
                // members (CopyTo/get_Count/get_IsSynchronized/get_SyncRoot).
                // Dict receivers go through TryMapDictInterface FIRST so the
                // dictsi arms win over snapshot/sortedlist fallback.
                {
                    var r = TryMapDictInterface(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                        ?? TryMapCollectionInterface(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                        ?? (receiverType != null ? TryMapEnumIface(owner, name, count, instName) : null)
                        // excapi1: System.Exception.Data (an IDictionary) inherits
                        // Count from ICollection; its Count maps to the Hashtable
                        // icall over the dictionary object. GATED on the tracked
                        // IDictionary receiver so the FIRST pass (receiverType==null)
                        // DEFERS instead of handing back an il2cpp:: CppName: the
                        // receiver-aware re-resolve then selects the SortedList
                        // Keys/Values snapshot count (TryMapCollectionInterface
                        // above) rather than this arm shadowing it with the
                        // Hashtable icall (the enumeratordeep / icollectiondeep /
                        // sldeep regression introduced by fix-io 104dcb54).
                        ?? (receiverType == "System.Collections.IDictionary"
                            ? TryMapExceptionData(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                            : null);
if (r != null) return r;
                    // The ICollection interface surface is receiver-gated: the
                    // mapping arms dispatch on the SortedList KeyList/ValueList
                    // snapshot pseudo-types, the dict wrapper, the enumerable/
                    // enumerator receivers. A receiver this DOES NOT map must
                    // fall THROUGH (return null) -- the outer BclResolve
                    // IsExternalBclOwner guard then rejects a TRACKED external
                    // BCL receiver LOUDLY ("not wired in M5", the P26 contract:
                    // the generated-name fallback would be a phantom). Two
                    // reasons to NEVER throw in this case:
                    //   * the FIRST pass (receiverType == null) MUST defer so
                    //     StackFold's receiver-aware re-resolve can supply the
                    //     concrete snapshot receiver hint (enumeratordeep /
                    //     icollectiondeep / sldeep deferred dispatch);
                    //   * a TRACKED-but-unmapped receiver must surface as the
                    //     canonical "not wired in M5" phantom LOUD, not a
                    //     different message (MethodMapTests.Collections
                    //     NonSnapshot_FallsThrough pins the text).
                    return null;
                }
            case "System.Collections.IEnumerable":
                // IEnumerable.GetEnumerator on a Keys / Values snapshot: wrap
                // the array in a snapshot enumerator (ReturnTypeName tracks the
                // enumerator for the IEnumerator member dispatch below).
                if (name == "GetEnumerator" && count == 0)
                {
                    if (receiverType is "System.Collections.SortedList.KeyList" or "System.Collections.SortedList.ValueList")
                        return I("il2cpp::runtime::il2cpp_sortedlist_snapshot_get_enumerator", 0, true, true, true, new[] { "" },
                            returnTypeName: "System.Collections.SortedList.Enumerator");
                    // C42 sqenum-b23: the Stack / Queue containers (foreach).
                    if (receiverType == "System.Collections.Stack")
                        return I("il2cpp::il2cpp_stack_get_enumerator", 0, true, true, true, new[] { "" },
                            returnTypeName: "System.Collections.Stack.Enumerator");
                    if (receiverType == "System.Collections.Queue")
                        return I("il2cpp::il2cpp_queue_get_enumerator", 0, true, true, true, new[] { "" },
                            returnTypeName: "System.Collections.Queue.Enumerator");
                }
                // xmlenum: XmlNodeList implements IEnumerable -- the
                // static-type route (IEnumerable x = doc.SelectNodes(...);
                // foreach) resolves here; the concrete XmlNodeList route
                // lives in MethodMap.Xml.cs (TryMapXml GetEnumerator).
                if (receiverType == "System.Xml.XmlNodeList")
                    return I("il2cpp::runtime::il2cpp_xml_nodelist_get_enumerator", 0, true, true, true, new[] { "" },
                        returnTypeName: "System.Xml.XmlNodeList.Enumerator");
                return TryMapEnumIface(owner, name, count, instName);
            case "System.Collections.IEnumerator":
                // IEnumerator members on the snapshot enumerator object.
                // 轮 131: the Hashtable enumerator (tracked "System.Collections.
                // Hashtable+Enumerator") -- MoveNext / Reset / get_Current ride
                // the hashtable enumerator icalls.
                if (receiverType == "System.Collections.Hashtable+Enumerator")
                {
                    switch (name)
                    {
                        case "MoveNext":
                            if (count == 0)
                                return I("il2cpp::runtime::icall_hashtable_enumerator_move_next", 0, true, false, true, new[] { "" });
                            return null;
                        case "Reset":
                            if (count == 0)
                                return I("il2cpp::runtime::icall_hashtable_enumerator_reset", 0, false, false, true, new[] { "" });
                            return null;
                        case "get_Current":
                            if (count == 0)
                                return I("il2cpp::runtime::icall_hashtable_enumerator_get_current", 0, true, true, true, new[] { "" });
                            return null;
                        default:
                            return null;
                    }
                }
                if (receiverType == "System.Collections.SortedList.Enumerator")
                {
                    switch (name)
                    {
                        case "MoveNext":
                            if (count == 0)
                                return I("il2cpp::runtime::il2cpp_sortedlist_enumerator_move_next", 0, true, false, true, new[] { "" });
                            return null;
                        case "get_Current":
                            if (count == 0)
                                return I("il2cpp::runtime::il2cpp_sortedlist_enumerator_get_current", 0, true, true, true, new[] { "" });
                            return null;
                        case "Reset":
                            if (count == 0)
                                return I("il2cpp::runtime::il2cpp_sortedlist_enumerator_reset", 0, false, false, true, new[] { "" });
                            return null;
                        default:
                            return null;
                    }
                }
                // C42 sqenum-b23: the Stack / Queue enumerator objects.
                if (receiverType == "System.Collections.Stack.Enumerator" || receiverType == "System.Collections.Queue.Enumerator")
                {
                    bool isStack = receiverType == "System.Collections.Stack.Enumerator";
                    switch (name)
                    {
                        case "MoveNext":
                            if (count == 0)
                                return I(isStack ? "il2cpp::il2cpp_stack_enumerator_move_next" : "il2cpp::il2cpp_queue_enumerator_move_next",
                                    0, true, false, true, new[] { "" });
                            return null;
                        case "get_Current":
                            if (count == 0)
                                return I(isStack ? "il2cpp::il2cpp_stack_enumerator_get_current" : "il2cpp::il2cpp_queue_enumerator_get_current",
                                    0, true, true, true, new[] { "" });
                            return null;
                        case "Reset":
                            if (count == 0)
                                return I(isStack ? "il2cpp::il2cpp_stack_enumerator_reset" : "il2cpp::il2cpp_queue_enumerator_reset",
                                    0, false, false, true, new[] { "" });
                            return null;
                        default:
                            return null;
                    }
                }
                // xmlenum: the XmlNodeList snapshot enumerator object
                // (System.Xml.XmlNodeListEnumerator semantics: document order;
                // get_Current before MoveNext / after the end yields null;
                // Reset rewinds).
                if (receiverType == "System.Xml.XmlNodeList.Enumerator")
                {
                    switch (name)
                    {
                        case "MoveNext":
                            if (count == 0)
                                return I("il2cpp::runtime::il2cpp_xml_nodelist_enumerator_move_next", 0, true, false, true, new[] { "" });
                            return null;
                        case "get_Current":
                            if (count == 0)
                                return I("il2cpp::runtime::il2cpp_xml_nodelist_enumerator_get_current", 0, true, true, true, new[] { "" });
                            return null;
                        case "Reset":
                            if (count == 0)
                                return I("il2cpp::runtime::il2cpp_xml_nodelist_enumerator_reset", 0, false, false, true, new[] { "" });
                            return null;
                        default:
                            return null;
                    }
                }
                // P25b: List<int> enumerator (Il2CppArrayEnumerator re-use).
                // The generated code passes (&loc) with deref:r, so the icall
                // receives Il2CppObject* (the enumerator). MoveNext returns
                // int32 (bool carrier); get_Current returns int32 (the element
                // value, NOT a reference -- the enumerator walks a value array).
                // listrefdeep: the reference expansions track the receiver as
                // "...List`1.Enumerator_<element>" (ListEnumeratorTrackedType)
                // -- TryMapListEnumerator picks the listobj arm from the suffix.
                if (receiverType == "System.Collections.Generic.List`1.Enumerator"
                    || (receiverType != null && receiverType.StartsWith("System.Collections.Generic.List`1.Enumerator_", StringComparison.Ordinal)))
                    return TryMapListEnumerator(owner, name, ps, count, genArgs, receiverType);
                // 轮 128: the System.CharEnumerator object (String.GetEnumerator
                // result). MoveNext advances the cursor; get_Current returns the
                // char16_t VALUE (int32 carrier) and throws
                // InvalidOperationException outside the walk; Reset rewinds.
                if (receiverType == "System.CharEnumerator")
                {
                    switch (name)
                    {
                        case "MoveNext":
                            if (count == 0)
                                return I("il2cpp::runtime::il2cpp_char_enumerator_move_next", 0, true, false, true, new[] { "" });
                            return null;
                        case "get_Current":
                            if (count == 0)
                                return I("il2cpp::runtime::il2cpp_char_enumerator_get_current", 0, true, false, true, new[] { "" },
                                    resultKind: "c");
                            return null;
                        case "Reset":
                            if (count == 0)
                                return I("il2cpp::runtime::il2cpp_char_enumerator_reset", 0, false, false, true, new[] { "" });
                            return null;
                        default:
                            return null;
                    }
                }
                return TryMapEnumIface(owner, name, count, instName);
            case "System.IO.StringReader":
            case "System.IO.StringWriter":
            case "System.IO.TextReader":
            case "System.IO.TextWriter":
                // TextReader/TextWriter are the SHARED base of the StringIO
                // (StringReader/StringWriter) AND StreamIO (StreamReader/
                // StreamWriter) domains. The MemberRef declares the member on
                // the base type; the tracked receiverType disambiguates: a
                // stream-wrapper receiver routes to the StreamIO object icalls
                // (icall_stream_*), a string-wrapper receiver stays in StringIO.
                // The fold resolves callvirt TWICE (first receiverType==null,
                // then with the receiver hint): on the FIRST pass we cannot
                // tell the wrapper kind for the BASE-typed owner, so DEFER
                // (null -> generated-name, triggering the receiver-aware
                // re-resolve) instead of handing a stream member to StringIO's
                // wrong stringwrapper icall. Concrete StringReader/StringWriter
                // owners resolve directly (no ambiguity).
                // nb7 PROC-STARTINFO: Process.StandardOutput / StandardError
                // (the PID identity folds, tracked as "System.Diagnostics.
                // Process" / "...Process.Stderr") own ReadToEnd in the Process
                // domain (the full pipe drain) -- route there before the
                // StringIO arm (ReadToEnd is declared on TextReader, so the
                // callvirt owner lands HERE, not in StreamIO).
                if (receiverType is "System.Diagnostics.Process" or "System.Diagnostics.Process.Stderr" or "System.Diagnostics.Process.Stdin")
                    return TryMapProcess(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
                if (receiverType is "System.IO.StreamReader" or "System.IO.StreamWriter")
                    return TryMapStreamIO(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, MethodSignatureCoder.Decode(md, sigHandle).ParamTypes);
                if (receiverType is "System.IO.StringReader" or "System.IO.StringWriter")
                    return TryMapStringIO(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, MethodSignatureCoder.Decode(md, sigHandle).ParamTypes);
                // console3 (2026-08-09): Console.Out / Console.Error stream
                // receivers -- get_Out/get_Error (MethodMap.Console.cs) return
                // the console stream objects tracked under the distinct
                // pseudo-types "System.Console.OutStream" / "System.Console.ErrorStream".
                // A TextWriter member call on such a receiver routes to the
                // console-stream icalls (TryMapConsoleStream, MethodMap.Console.cs)
                // -- the ONLY TextWriter surface the Console domain owns.
                // StringIO/StreamIO receivers keep the mappings above.
                if (receiverType is "System.Console.OutStream" or "System.Console.ErrorStream")
                    return TryMapConsoleStream(owner, name, ps, count, receiverType,
                        MethodSignatureCoder.Decode(md, sigHandle).ParamTypes);
                // misc3 Console.In: the stdin TextReader object (get_In tracks
                // it as "System.Console.InReader"). Read/Peek/ReadLine/
                // ReadToEnd route to the stdin icalls; the receiver is the
                // process-stdin singleton (the runtime ignores it).
                if (receiverType == "System.Console.InReader")
                    return TryMapConsoleStream(owner, name, ps, count, receiverType,
                        MethodSignatureCoder.Decode(md, sigHandle).ParamTypes);
                if (owner is "System.IO.TextReader" or "System.IO.TextWriter" && receiverType == null)
                    return null; // base owner, first pass -- defer to the receiver-aware re-resolve
                return TryMapStringIO(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, MethodSignatureCoder.Decode(md, sigHandle).ParamTypes);
            case "System.IO.BinaryReader":
            case "System.IO.BinaryWriter": return TryMapBinaryIO(md, sigHandle, owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Text.Encoding":
            case "System.Text.UTF8Encoding":
            case "System.Text.ASCIIEncoding":
            case "System.Text.UnicodeEncoding": return TryMapEncoding(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Guid": return TryMapGuid(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Decimal": return TryMapFormat(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapDecimal(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, ret);
            case "System.Numerics.BigInteger": return TryMapBigInteger(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, ret);
            case "System.Version": return TryMapVersion(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Uri": return TryMapUri(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Enum": return TryMapEnum(owner, name, ps, count, genArgs, genArgNames, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Data.DataTable":
            case "System.Data.DataRow":
            case "System.Data.DataColumn":
            case "System.Data.DataColumnCollection":
            case "System.Data.DataRowCollection":
            case "System.Data.InternalDataCollectionBase":
            case "System.Data.DataSet":
            case "System.Data.DataTableCollection":
                // ADO stage 1 (batch 152f): the minimal in-memory surface
                // (il2cpp_datatable.h). DataColumnCollection/DataRowCollection
                // pseudo-types (the Columns/Rows properties) fold to the table
                // via ::identity:: and re-resolve with the collection owner.
                // InternalDataCollectionBase is the shared base of both
                // collections (get_Count declares there).
                return TryMapData(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Attribute": return TryMapAttribute(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // REFL3 (item 1): the generic CustomAttributeExtensions extension
            // surface (GetCustomAttribute<T>/GetCustomAttributes<T>). The
            // generic instantiation is a MethodSpec; BclResolveCore receives
            // the owner + genArgNames. The arms route the receiver element and
            // the T full name to the existing _single/_custom_ex_named
            // attribute registry (attribute.cpp).
            case "System.Reflection.CustomAttributeExtensions": return TryMapCustomAttributeExtensions(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames);
            // batch 162 (eventcase): System.EventArgs -- get_Empty folds to
            // null (the event-handler `e` argument; every wired handler
            // ignores it).
            case "System.EventArgs":
                if (name == "get_Empty" && count == 0)
                    return I(ResolvedMethod.NullMarker, 0, true, true, false);
                return null;
            case "System.Type":
                // REFL6B (item B/C): get_Module belongs to the Module map. It
                // MUST be dispatched BEFORE TryMapType: that map's default arm
                // LOUD-throws every unmapped System.Type member, so the
                // trailing `?? TryMapModule` below can never run (p-refl6-mprops
                // "System.Type::get_Module -- no runtime object model" folded
                // the whole Main away).
                if (name == "get_Module")
                    return TryMapModule(md, owner, name, count);
                return TryMapReflect(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames)
                ?? TryMapType(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapTypeAssembly(md, owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapModule(md, owner, name, count)
                ?? TryMapResourceManager(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Activator": return TryMapReflect(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames);
            case "System.Buffer": return TryMapBuffer(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Globalization.NumberFormatInfo":
            case "System.Globalization.TextInfo": return TryMapNumberFormat(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Debug":
            case "System.Diagnostics.Trace": return TryMapDebug(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Debugger": return TryMapDebugger(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.Monitor": return TryMapMonitor(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Threading.ThreadPool": return TryMapThreadPool(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // batch 158 (timercase): System.Threading.Timer managed surface
            // (ctor/Change/Dispose -- timer.cpp handle-slot object).
            case "System.Threading.Timer": return TryMapTimer(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // batch 161 (timerscase): System.Timers.Timer -- the Component
            // wrapper (Elapsed event + AutoReset/Interval/Start/Stop).
            case "System.Timers.Timer": return TryMapTimers(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // batch 161: System.Timers.Timer's BASE -- System.ComponentModel.
            // Component.Dispose() (the using-block callvirt resolves to the
            // base). The receiver-hinted re-resolve dispatches a Timers.Timer
            // receiver to the timers dispose icall; a null hint falls through
            // to the generated-name path (Component has no other surface).
            case "System.ComponentModel.Component":
                if (name == "Dispose" && count == 0
                    && (receiverType ?? arg0Type) == "System.Timers.Timer")
                    return TryMapTimers("System.Timers.Timer", name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
                return null;
            case "System.Collections.ArrayList": return TryMapArrayList(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // M7 hash2 (2026-08-08): System.Collections.SortedList domain
            // (MethodMap.SortedList.cs) -- the sorted-array icall surface
            // (sortedlist.h). Currently wires the indexer SET (set_Item ->
            // il2cpp_sortedlist_set_by_key); the remaining surface is listed
            // in MethodMap.SortedList.cs for follow-up wiring agents.
            case "System.Collections.SortedList": return TryMapSortedList(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, paramTypes: sortedListParamTypes);
            case "System.Collections.Generic.SortedList`2": return TryMapSortedList(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, instName, paramTypes: sortedListParamTypes);
            case "System.Collections.Generic.SortedDictionary`2": return TryMapSortedDictionary(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, instName, paramTypes: sortedListParamTypes);
            // G4 residual (g4sorteddict): the SortedDictionary KeyCollection
            // enumeration pattern (nested owners; the frozen String[] Keys
            // snapshot enumerator -- see TryMapSortedDictionaryKeyCollection).
            case "System.Collections.Generic.SortedDictionary`2+KeyCollection":
            case "System.Collections.Generic.SortedDictionary`2+KeyCollection+Enumerator":
                return TryMapSortedDictionaryKeyCollection(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // sorte1: the concrete nested ValueCollection owner (the compiler's
            // pattern foreach over SortedDictionary/SortedList<string,int>.Values
            // calls it directly; see TryMapSortedListValueCollection).
            case "System.Collections.Generic.SortedList`2+ValueCollection":
            case "System.Collections.Generic.SortedDictionary`2+ValueCollection":
                return TryMapSortedListValueCollection(owner, name, count, receiverType);
            // sorte1: the concrete nested ValueCollection+Enumerator members
            // (MoveNext/get_Current/Reset on the shared enumerator object).
            case "System.Collections.Generic.SortedList`2+ValueCollection+Enumerator":
            case "System.Collections.Generic.SortedDictionary`2+ValueCollection+Enumerator":
                return TryMapSortedListValueEnumerator(owner, name, count, receiverType);
            case "System.Runtime.InteropServices.Marshal":
                var marshalResolved = TryMapMarshal(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type, genArgNames);
                return marshalResolved ?? throw new NotSupportedException(
                    $"LOUD whitelist (no interop marshaling domain): Marshal::{name} -- " +
                    "no wiring arm matched [Reference Source mscorlib/system/runtime/interopservices/marshal.cs]");
            // handleref: the HandleRef value type (mirror struct + P/Invoke
            // argument bridge; MethodMap.HandleRef.cs / il2cpp_handleref.h).
            case "System.Runtime.InteropServices.HandleRef": return TryMapHandleRef(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Runtime.InteropServices.SafeHandle":
            case "Microsoft.Win32.SafeHandles.SafeFileHandle": return TryMapSafeHandle(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? throw new NotSupportedException(
                    $"LOUD whitelist (receiver-gated SafeHandle dispatch): System.Runtime.InteropServices.SafeHandle::{name} -- " +
                    "resolves at real call sites via TryMapSafeHandle with the tracked SafeHandle receiver hint [Reference Source runtime_interopservices_safehandle.cs]");
            case "System.Security.Cryptography.MD5":
            case "System.Security.Cryptography.SHA1":
            case "System.Security.Cryptography.SHA256":
            case "System.Security.Cryptography.SHA384":
            case "System.Security.Cryptography.SHA512":
            case "System.Security.Cryptography.HashAlgorithm":
            case "System.Security.Cryptography.MD5CryptoServiceProvider":
            case "System.Security.Cryptography.SHA1CryptoServiceProvider":
            case "System.Security.Cryptography.SHA256CryptoServiceProvider":
            case "System.Security.Cryptography.SHA384CryptoServiceProvider":
            case "System.Security.Cryptography.SHA512CryptoServiceProvider":
            case "System.Security.Cryptography.SHA1Managed":
            case "System.Security.Cryptography.SHA256Managed":
            case "System.Security.Cryptography.SHA384Managed":
            case "System.Security.Cryptography.SHA512Managed":
            case "System.Security.Cryptography.HMACSHA1":
            case "System.Security.Cryptography.HMACSHA256":
            case "System.Security.Cryptography.HMACSHA384":
            case "System.Security.Cryptography.HMACSHA512":
            case "System.Security.Cryptography.KeyedHashAlgorithm":
            case "System.Security.Cryptography.Aes":
            case "System.Security.Cryptography.SymmetricAlgorithm":
            case "System.Security.Cryptography.ICryptoTransform":
            case "System.Security.Cryptography.RNGCryptoServiceProvider":
            case "System.Security.Cryptography.RandomNumberGenerator": return TryMapCrypto(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Diagnostics.Process": return TryMapProcess(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // nb7 PROC-STARTINFO: the ProcessStartInfo object model
            // (MethodMap.ProcessInfo.cs, pathproc.h GLOBAL descriptor) -- the
            // ctor + the FileName/Arguments/UseShellExecute/Redirect*/CreateNoWindow
            // accessors.
            case "System.Diagnostics.ProcessStartInfo": return TryMapProcessInfo(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // TimeZone domain (MethodMap.TimeZone.cs): TimeZoneInfo simplification
            // (Local/Utc singletons + offset/conversion/daylight probes) and the
            // net48 TimeZone.CurrentTimeZone old API -- timezone.h surface.
            case "System.TimeZoneInfo":
            case "System.TimeZone": return TryMapTimeZone(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // XmlDocument basic domain (MethodMap.Xml.cs): handle-gap mode --
            // LoadXml stores the root-node handle INTO the receiver local
            // (ResultIsReceiver), get_OuterXml serializes it back. The
            // callvirt's MemberRef declares OuterXml on the BASE type
            // (XmlNode -- csc emits the declaring type, xmlcase evidenced),
            // so the base owner routes to the same mapping.
            case "System.Xml.XmlDocument":
            case "System.Xml.XmlNode":
            case "System.Xml.XmlElement": return TryMapXml(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // xmaudit2 (codegen-decl): the XmlNodeList that SelectNodes
            // returns (the hit object[] tracked as XmlNodeList) needs its
            // Count / indexer members on the same handle-gap surface.
            case "System.Xml.XmlNodeList": return TryMapXml(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // XmlWriter minimal write surface (D-XMLW-1, MethodMap.Xml.cs
            // TryMapXmlWriter): System.Xml.XmlWriter / XmlWriterSettings route
            // to the xml_write.h handle-gap domain (Create -> the writer handle,
            // the Write* members, Close/Flush, and the settings setters). Before
            // this case they fell to the generic generated-name path -> undefined
            // C++ externs -> cmake_build FAIL (tests/cases/xmlwrite gate).
            case "System.Xml.XmlWriter":
            case "System.Xml.XmlWriterSettings": return TryMapXmlWriter(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // System.Net minimal domain (MethodMap.Net.cs): IPAddress routes to
            // the ipaddr.h parse layer; Socket/WebClient are LOUD rejections
            // (handle-gap / wrapper-gap -- webcase work order, without these cases
            // they silently fell to the generated-name path -> undefined C++).
            case "System.Net.IPAddress":
            case "System.Net.Sockets.Socket":
            case "System.Net.WebClient": return TryMapNet(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // RuntimeHelpers domain (MethodMap.RuntimeHelpers.cs): the net48
            // audit section 3 b-class foldables (GetHashCode/Equals/GetObjectValue)
            // + LOUD for the JIT-prepare / stack-probe / CER hints.
            case "System.Runtime.CompilerServices.RuntimeHelpers": return TryMapRuntimeHelpers(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // LINQ domain (MethodMap.Linq.cs): System.Linq.Enumerable --
            // P1 construction order wires the ToList<int> materializer
            // (il2cpp_linq_to_list, linq_map.h:93).
            case "System.Linq.Enumerable":
                // Sum/Min/Max are CONCRETE non-generic overloads in net48
                // (Sum(this IEnumerable<int32>) etc. -- no MethodSpec, so
                // genArgs is null here). Decode the first GenericInst
                // parameter's element byte from the raw signature so the
                // TryMapLinq i4-family gate sees it. A non-int32 element
                // overload (IEnumerable<double>) decodes to its byte and is
                // LOUD-rejected by the gate.
                if (name is "Sum" or "Min" or "Max" or "Average" && genArgs == null)
                    genArgs = LinqAggregateElementByte(md, sigHandle);
                return TryMapLinq(md, sigHandle, owner, name, ps, count, genArgs, genArgNames,
                    receiverType, receiverIsAddress, arg0Type, arg1Type, arg2Type);
            // D-LINQ-4 grouping instance surface: the REAL BCL owner of an
            // IGrouping<TKey,TElement> instance property call (gr.Key ->
            // get_Key). Routes to the same TryMapLinq grouping block; the
            // owner itself proves grouping-ness when no hint flows.
            case "System.Linq.IGrouping`2":
                return TryMapLinq(md, sigHandle, owner, name, ps, count, genArgs, genArgNames,
                    receiverType, receiverIsAddress, arg0Type, arg1Type, arg2Type);
            // b5-gaps section 79: the ILookup<TKey,TElement> instance surface
            // (get_Count / Contains / get_Item on a ToLookup result). Routes to
            // the same TryMapLinq block as the dict pseudo-types; the receiver
            // hint "System.Linq.ILookup`2_<key>_<elem>" carries the key/elem
            // families into the instance arm.
            case "System.Linq.ILookup`2":
                return TryMapLinq(md, sigHandle, owner, name, ps, count, genArgs, genArgNames,
                    receiverType, receiverIsAddress, arg0Type, arg1Type, arg2Type);
            // Legacy family (MethodMap.Legacy.cs): System.Runtime.Remoting.* /
            // AppDomain / ArgIterator / ReaderWriterLock / ExtensibleClassFactory.
            // p0c wired the five Remoting state accessors, the ReaderWriterLock
            // object model and ExtensibleClassFactory.RegisterObjectCreationCallback;
            // the remaining members of each family are LOUD.
            case "System.Runtime.Remoting.RemotingServices":
            case "System.Runtime.Remoting.Proxies.RealProxy":
            case "System.Runtime.Remoting.Contexts.Context":
            case "System.Runtime.Remoting.Messaging.Message":
            case "System.Runtime.Remoting.Messaging.StackBuilderSink":
            case "System.Runtime.Remoting.Channels.ChannelServices":
            case "System.Runtime.Remoting.ObjectHandle":
            case "System.AppDomain":
            case "System.AppDomainSetup":
            case "System.ArgIterator":
            case "System.Runtime.InteropServices.ExtensibleClassFactory":
            case "System.Threading.ReaderWriterLock": return TryMapLegacy(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapEmit(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // MathF domain (MethodMap.MathF.cs): System.MathF -- the corert
            // float-semantics math surface (float params 0x0C, results ride the
            // "d" double carrier -- the float-in-double M-stage model).
            case "System.MathF": return TryMapMathF(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // GCHandle domain (MethodMap.GCHandle.cs): the gchandle.cpp handle
            // table (Alloc/Free/Target/AddrOfPinnedObject/IsAllocated). The
            // value is a single int32 handle (the GCHandle slot).
            case "System.Runtime.InteropServices.GCHandle": return TryMapGCHandle(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // DependentHandle domain (MethodMap.DependentHandle.cs): the
            // degraded weak-primary handle table (dependhandle.cpp).
            case "System.Runtime.DependentHandle":
            case "System.Runtime.CompilerServices.DependentHandle": return TryMapDependentHandle(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // Reflection-handle domain (MethodMap.ReflectHandle.cs): the
            // RuntimeTypeHandle/RuntimeMethodHandle/RuntimeFieldHandle value
            // ops (get_Value/Equals/GetHashCode/GetRuntimeType).
            case "System.RuntimeTypeHandle":
            case "System.RuntimeMethodHandle":
            case "System.RuntimeFieldHandle": return TryMapReflectHandle(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // Resources domain (MethodMap.Resources.cs): Assembly manifest
            // resource queries + ResourceManager.GetString -- the RES-3
            // embedded-manifest surface (il2cpp_resources.h).
            case "System.Reflection.Assembly":
            case "System.Resources.ResourceManager": return TryMapResources(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapResourceManager(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? TryMapAssembly(md, owner, name, ps, count)
                ?? throw new NotSupportedException(
                    $"LOUD whitelist (receiver-gated resources dispatch): {owner}::{name} -- " +
                    "resolves at real call sites via TryMapResources/TryMapResourceManager with the tracked receiver hint [Reference Source mscorlib/system/resources/resourcemanager.cs]");
            // p-refl2-gapmatrix (C04/C07/C08): the AssemblyName VALUE is the
            // assembly's simple-name string -- get_Name is identity, get_FullName
            // answers the non-null net48-shaped display name.
            case "System.Reflection.AssemblyName": return TryMapAssemblyName(owner, name, ps, count);
            case "System.Reflection.RuntimeAssembly": return TryMapRuntimeAssembly(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // GN-20 legacy AppContext domain (MethodMap.AppContext.cs):
            // System.AppContext's net48 managed surface (managed methods
            // reading the no-config-empty data/switch stores) + the audited
            // System.Runtime.Versioning.CompatibilitySwitch internal calls
            // (icall-inventory-net48.md row 780 -- GetAppContextOverrides
            // InternalCall was a realGap). All no-config defaults are
            // byte-exact constants on this runtime (probe p-appcontext).
            case "System.AppContext":
            case "System.Runtime.Versioning.CompatibilitySwitch":
                return TryMapAppContext(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // ReflectionExtensions domain (MethodMap.ReflectionExtensions.cs): the
            // Microsoft.Reflection.ReflectionExtensions typecode primitive wrapper.
            case "Microsoft.Reflection.ReflectionExtensions": return TryMapReflectionExtensions(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // REFL4 (item 2): System.Reflection.IntrospectionExtensions.GetTypeInfo
            // (fold-identity -- a TypeInfo is a Type subclass, its members are the
            // Type members) + the System.Reflection.TypeInfo-only members
            // (Declared*/GetDeclared*) which fail LOUD.
            case "System.Reflection.IntrospectionExtensions": return TryMapIntrospectionExtensions(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            case "System.Reflection.TypeInfo": return TryMapIntrospectionExtensions(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type);
            // GN-20 legacy WindowsIdentity domain (MethodMap.WindowsIdentity.cs): the
            // public net48 surface of System.Security.Principal.WindowsIdentity,
            // substituted at the operand boundary by the identity.h icalls (the
            // token-handle value gap; the audited Win32.OpenThreadToken inner icall
            // is mapped in MethodMap.Emit.cs). Probe p-identity.
            case "System.Security.Principal.WindowsIdentity": return TryMapWindowsIdentity(owner, name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                ?? throw new NotSupportedException(
                    $"LOUD whitelist (receiver-gated WindowsIdentity dispatch): System.Security.Principal.WindowsIdentity::{name} -- " +
                    "resolves at real call sites via TryMapWindowsIdentity with the tracked receiver hint [Reference Source mscorlib/system/security/principal/windowsidentity.cs]");
            // IsAuthenticated / Name are VIRTUAL on the ClaimsIdentity BASE --
            // the C# callvirt tokens declare System.Security.Claims.ClaimsIdentity
            // as the owner while the tracked receiver stays a WindowsIdentity
            // (the token-handle value gap). Forward the base-owner member to the
            // WindowsIdentity map ONLY when the receiver hint identifies one (the
            // Calendar-base dispatch precedent); any other ClaimsIdentity receiver
            // keeps the un-mapped generated-name path.
            case "System.Security.Claims.ClaimsIdentity":
                if (receiverType == null)
                    // p-identity (wheel 230): the hint-less FIRST pass must
                    // DEFER (return null), not LOUD -- same charconv G2
                    // deferral contract as the Calendar-base case. WindowsIdentity
                    // IsAuthenticated/Name are VIRTUAL on the ClaimsIdentity
                    // base; the receiver-aware re-resolve carries the
                    // WindowsIdentity hint and selects the WindowsIdentity map.
                    return null;
                var _claimsMapped = receiverType == "System.Security.Principal.WindowsIdentity"
                    ? TryMapWindowsIdentity("System.Security.Principal.WindowsIdentity", name, ps, count, genArgs, receiverType, receiverIsAddress, arg0Type, arg1Type)
                    : null;
                if (_claimsMapped != null) return _claimsMapped;
                throw new NotSupportedException(
                    $"LOUD whitelist (batch 167 sync-completion model has no ClaimsIdentity surface): " +
                    $"System.Security.Claims.ClaimsIdentity.{name} -- " +
                    "non-model-expressable owner, reject at transpile time [Reference Source mscorlib/system/security/claims/claimsidentity.cs]");
            default:
                // 方向 A：icall/qcall 内部运行时调用，il2cpp AOT 同步完成模型中不可表示。
                // 所有未匹配的内部运行时 owner 统一抛 LOUD whitelist，避免生成永不链接的 phantom 符号。
                // 61 个 owner 源自 probe22.tsv icall:unmapped=264 + qcall:unmapped=99（[READ:tools/audit/IcallWiringProbe/Program.cs:116-206]）。
                if (IsInternalRuntimeOwner(owner))
                    throw new NotSupportedException(
                        $"LOUD whitelist (internal runtime icall/qcall, no AOT surface): {owner}::{name} -- " +
                        "the AOT synchronous-completion model cannot represent this internal runtime call [Reference Source mscorlib]");
                return null;
        }
        // #endregion
    }

    //--------------------------------------------------------------------------
    // Helpers. (The per-domain dispatchers live in the MethodMap.*.cs files.)
    //--------------------------------------------------------------------------

    //--------------------------------------------------------------------------
    // TryMapComparerInterface -- D-ICMP-1 (icomparedeep): lower a callvirt on
    // the mscorlib IComparable / IComparer interfaces to the runtime interface
    // dispatch when the receiver's concrete type is a translated user type.
    //
    //   owner          "System.IComparable" (CompareTo) / "System.Collections.
    //                  IComparer" (Compare) -- the DECLARING interface
    //   name          the interface member name
    //   count         the explicit parameter count (CompareTo: 1, Compare: 2)
    //   recvType      the receiver's tracked concrete type (receiverType hint,
    //                  then the arg0Type hint -- the fold passes both on the
    //                  receiver-aware re-resolve)
    //
    // The runtime entry resolves the method's vtable slot by NAME through the
    // registered typeinfo (arraysort.cpp FindVirtualSlotByName) and dispatches
    // through the receiver's vtable -- no interface-table machinery needed, so
    // a class that implements the mscorlib interface WITHOUT a translated
    // interface TypeDef still dispatches correctly. The receiver hint must
    // name a translated type whose methods include the member (a stale hint
    // from arg0Type on the first pass is rejected -- the re-resolve with the
    // true receiverType then fires).
    //--------------------------------------------------------------------------
    private static ResolvedMethod? TryMapComparerInterface(string owner, string name, int count,
        IReadOnlyList<TypeDef> knownTypes, string? recvType)
    {
        // P-G3/paircase Cmp: IComparable::CompareTo(object) on a STRING
        // receiver lowers to the instance string comparator (stringext.cpp
        // icall_string_compare_to -- clamped -1/0/+1, net48 CompareTo sign).
        // The receiver is the first arg (Il2CppObject*), the other the boxed
        // object; a box of a reference T is identity, so the value reaches
        // the icall directly.
        if (owner == "System.IComparable" && name == "CompareTo" && count == 1
            && recvType == "System.String")
            return I("il2cpp::runtime::icall_string_compare_to", 1, true, false, true);
        // G2 (D3): IComparable::CompareTo lowers RECEIVER-AGNOSTICALLY when no
        // concrete receiver hint is available -- a boxed primitive reached
        // through an interface-typed slot (`((IComparable)boxed).CompareTo(x)`,
        // the GAP-BOX-3 record: the interface cast erases the receiver type).
        // The runtime dispatches through the RAW boxed-value table first
        // (arraysort.cpp TryCompareBoxedBuiltin -- Int32/Int64/UInt64/Single/
        // Double/Char/Boolean + String), then the reflected vtable; a receiver
        // with no table entry AND no vtable slot throws NotSupportedException
        // LOUD (never a silent generated-name call to an undefined extern).
        if (owner == "System.IComparable" && name == "CompareTo" && count == 1)
            return I("il2cpp::il2cpp_icomparable_compare_to", 1, true, false, true);
        // D-ICMP-1 (icomparedeep): IComparer::Compare keeps the same
        // receiver-agnostic lowering. A custom comparer stored in an
        // interface-typed slot (`IComparer rscI = rsc;` -- the interface cast
        // erases the receiver type in the fold's objTypes, so no receiver
        // hint survives the store) MUST NOT fall through to the default
        // comparer (il2cpp_comparer_compare -- that only fires for a
        // System.Collections.Comparer receiver). il2cpp_icomparer_compare
        // resolves the Compare slot by NAME through the receiver's own
        // vtable at runtime (FindVirtualSlotByName), so no transpile-time
        // receiver hint is needed -- the dispatch is fully receiver-aware
        // inside the runtime.
        if (owner == "System.Collections.IComparer" && name == "Compare" && count == 2)
            return I("il2cpp::il2cpp_icomparer_compare", 2, true, false, true);
        if (recvType == null) return null;
        var t = knownTypes.FirstOrDefault(tt => TypeLookup.Matches(tt, recvType)
            || (tt.GenericArity > 0 && recvType.StartsWith(tt.FullName + "_", StringComparison.Ordinal)));
        if (t == null) return null;
        if (!t.Methods.Any(m => m.Name == name && m.ParamCount == count && !m.IsStatic))
            return null;
        var cpp = owner == "System.IComparable"
            ? "il2cpp::il2cpp_icomparable_compare_to"
            : "il2cpp::il2cpp_icomparer_compare";
        return I(cpp, count, true, false, true);
    }

    //--------------------------------------------------------------------------
    // TryMapEnumIface -- P25c (yieldprobe/enprobe): lower a callvirt on the
    // BCL iterator interfaces -- the GENERIC IEnumerable<T>/IEnumerator<T> and
    // the non-generic IEnumerable/IEnumerator -- to the runtime interface
    // dispatch entries (il2cpp_ienum_*, arraysort.h). A foreach over a user-
    // written enumerable (or a yield-returning iterator, whose compiler
    // state machine is a nested compiler-generated type) emits callvirts whose
    // declaring owner is one of these interfaces; the interfaces have no
    // translated TypeDef, so the runtime resolves the receiver's member vtable
    // slot through the typeinfo registry JOINED BY THE RECEIVER'S KLASS POINTER
    // and dispatches through the receiver's vtable (receiver-agnostic -- the
    // D-ICMP-1 pattern, so no receiver hint is required).
    //
    //   owner    the declaring interface full name
    //   name     the interface member name
    //   count    the explicit parameter count (every iterator member is 0-arg)
    //   instName the generic INSTANTIATION name for a TypeSpec parent
    //            ("System.Collections.Generic.IEnumerator`1_int") -- selects the
    //            get_Current CARRIER: the runtime keeps one entry per C++ result
    //            slot (i4/i8/d/ref) and the carrier must match the T instantiation
    //            so the value lands in the right temp slot.
    //--------------------------------------------------------------------------
    private static ResolvedMethod? TryMapEnumIface(string owner, string name, int count, string? instName)
    {
        if (count != 0) return null;
        switch (owner)
        {
            case "System.Collections.Generic.IEnumerable`1":
                if (name == "GetEnumerator")
                {
                    // BATCH4: an IEnumerable<IGrouping<TKey,TElement>> carries the
                    // grouping KEY family in its instantiation name; propagate it
                    // into the tracked enumerator type so get_Current -> get_Key
                    // can dispatch on the REAL key carrier (int32/int64/16-byte
                    // struct) instead of assuming the int32 bucket key.
                    var keyMarker = LinqGroupingKeyMarker(LinqGroupingKeyTypeName(instName));
                    return I("il2cpp::il2cpp_ienum_get_enumerator", 0, true, true, true,
                        returnTypeName: "System.Collections.Generic.IEnumerator`1_System.Linq.IGrouping" + keyMarker);
                }
                return null;
            case "System.Collections.Generic.IEnumerator`1":
                switch (name)
                {
                    case "get_Current":
                        // The generic IEnumerator<T>.get_Current carrier from
                        // the T instantiation (the Task instName pattern).
                        // impl-linq2 (C): a USER-STRUCT T has no runtime box
                        // descriptor at the call site -- LOUD whitelist (no
                        // runtime descriptor), never a silent mis-carrier.
                        if (instName?.Contains("_valuetype", StringComparison.Ordinal) == true)
                            throw new NotSupportedException(
                                "LOUD whitelist (no runtime descriptor for the user-struct box): " +
                                $"IEnumerator<T>.get_Current for VALUETYPE T (instName '{instName}') is " +
                                "not built -- a user struct has no generated box descriptor at this call " +
                                "site, so no get_Current carrier can read its payload " +
                                "[Reference Source System.Core/System/Linq/Enumerable.cs:776]");
                        // nb9 fix P0-3: a GROUPING element is ALWAYS a managed
                        // reference (the bucket object), whatever TElement is.
                        // This arm must run BEFORE the primitive-name probes:
                        // for IEnumerator<IGrouping<int,long>> the instantiation
                        // name carries the element family too ("..._long"), so
                        // the old order picked the int64 carrier and emitted
                        // get_key(int64) -- ill-typed C++.
                        if (instName?.Contains("IGrouping", StringComparison.Ordinal) == true)
                        {
                            // BATCH4: propagate the key-family marker carried by the
                            // IEnumerator<IGrouping<TKey,TElement>> instantiation
                            // name into the tracked grouping type so get_Key
                            // dispatches on the REAL key carrier.
                            var marker = LinqGroupingKeyMarker(LinqGroupingKeyTypeName(instName));
                            return I("il2cpp::il2cpp_ienum_get_current_ref", 0, true, true, true,
                                returnTypeName: "System.Linq.IGrouping" + marker);
                        }
                        // p0grp: a DECIMAL element carrier (IEnumerator<decimal>).
                        // It MUST come after the IGrouping arm above: the
                        // instantiation of IEnumerator<IGrouping<int,decimal>>
                        // also contains "System.Decimal". The 16-byte struct
                        // cannot ride a register return slot, so the runtime
                        // entry follows the decimal T3 result-slot contract
                        // (the slot is the FIRST C++ parameter).
                        if (instName?.EndsWith("_System.Decimal", StringComparison.Ordinal) == true
                            || instName?.EndsWith("System.Decimal", StringComparison.Ordinal) == true)
                            return I("il2cpp::il2cpp_ienum_get_current_dec", 0, true, false, true,
                                resultKind: "dec", returnTypeName: "System.Decimal");
                        // impl-linq2 (C): the System.DateTime / System.Guid
                        // carriers for the GroupBy bucket traversal (foreach
                        // over a bucket whose TElement is a value type). The
                        // old mapping fell through to the int32 carrier and the
                        // emitted C++ assigned an int32_t into an
                        // Il2CppDateTime/Il2CppGuid temp (a compile error).
                        if (instName?.EndsWith("_System.DateTime", StringComparison.Ordinal) == true)
                            return I("il2cpp::il2cpp_ienum_get_current_dt", 0, true, false, true,
                                resultKind: "dt", returnTypeName: "System.DateTime");
                        if (instName?.EndsWith("_System.Guid", StringComparison.Ordinal) == true)
                            return I("il2cpp::il2cpp_ienum_get_current_guid", 0, true, false, true,
                                resultKind: "guid", returnTypeName: "System.Guid");
                        if (instName?.Contains("_long", StringComparison.Ordinal) == true
                            || instName?.Contains("_ulong", StringComparison.Ordinal) == true)
                            return I("il2cpp::il2cpp_ienum_get_current_i8", 0, true, false, true, resultKind: "l");
                        // floatgrp: a System.Single carrier is its OWN entry.
                        // The double carrier reads a 4-byte cell as an int32
                        // (a silent wrong value) and cannot see the
                        // kElemKindF float bucket cells; the float carrier
                        // reads a boxed Single / 4-byte float cell / 8-byte
                        // F-stack cell correctly. The value still crosses the
                        // C++ slot as a double (the F-stack convention), so
                        // the result kind stays "d".
                        if (instName?.Contains("_float", StringComparison.Ordinal) == true)
                            return I("il2cpp::il2cpp_ienum_get_current_f", 0, true, false, true, resultKind: "d");
                        if (instName?.Contains("_double", StringComparison.Ordinal) == true)
                            return I("il2cpp::il2cpp_ienum_get_current_d", 0, true, false, true, resultKind: "d");
                        if (instName?.Contains("_string", StringComparison.Ordinal) == true
                            || instName?.Contains("_object", StringComparison.Ordinal) == true
                            || instName?.Contains("_class", StringComparison.Ordinal) == true
                            || instName?.Contains("_array", StringComparison.Ordinal) == true)
                            return I("il2cpp::il2cpp_ienum_get_current_ref", 0, true, true, true);
                        // B6 (ilistException): a dotted user-class element
                        // ("IEnumerator`1_System.Exception") rides the same
                        // reference arm (the DottedRefArg kind rule).
                        if (DottedRefArg(instName) != null)
                            return I("il2cpp::il2cpp_ienum_get_current_ref", 0, true, true, true);
                        // Value-type tuple element (a LINQ Select result): the
                        // snapshot array holds BOXED tuples; get_Current copies
                        // the box payload into the caller's struct slot.
                        if (instName != null
                            && instName.StartsWith("System.Collections.Generic.IEnumerator`1_System.ValueTuple`", StringComparison.Ordinal)
                            && ValueTupleSupport.KeyKinds(instName["System.Collections.Generic.IEnumerator`1_".Length..]) is { } enumKinds)
                        {
                            var tupleName = instName["System.Collections.Generic.IEnumerator`1_".Length..];
                            return I($"il2cpp::il2cpp_ienum_get_current_tuple_t<{ValueTupleSupport.StructName(tupleName)}>",
                                0, true, false, true, Array.Empty<string>(),
                                resultKind: "vt:" + tupleName, returnTypeName: tupleName,
                                appendLiterals: new[] { "\"" + enumKinds + "\"" });
                        }
                        // int32-slot primitives (int/bool/char/sbyte/byte/
                        // short/ushort/uint) and unknown instantiations.
                        return I("il2cpp::il2cpp_ienum_get_current_i4", 0, true, false, true);
                    case "MoveNext":
                        return I("il2cpp::il2cpp_ienum_move_next", 0, true, false, true);
                    case "Reset":
                        return I("il2cpp::il2cpp_ienum_reset", 0, false, false, true);
                    case "Dispose":
                        return I("il2cpp::il2cpp_ienum_dispose", 0, false, false, true);
                }
                return null;
            case "System.Collections.IEnumerable":
                if (name == "GetEnumerator")
                    return I("il2cpp::il2cpp_ienum_get_enumerator_nongeneric", 0, true, true, true,
                        returnTypeName: "System.Collections.IEnumerator");
                return null;
            case "System.Collections.IEnumerator":
                switch (name)
                {
                    case "get_Current":
                        return I("il2cpp::il2cpp_ienum_get_current_obj", 0, true, true, true);
                    case "MoveNext":
                        return I("il2cpp::il2cpp_ienum_move_next", 0, true, false, true);
                    case "Reset":
                        return I("il2cpp::il2cpp_ienum_reset", 0, false, false, true);
                    case "Dispose":
                        return I("il2cpp::il2cpp_ienum_dispose", 0, false, false, true);
                }
                return null;
        }
        return null;
    }

    private static ResolvedMethod I(string cpp, int pc, bool rv, bool rr, bool inst,
        string[]? casts = null, string? resultKind = null, bool prependCount = false, bool prependZero = false,
        bool isConsole = false, string? returnTypeName = null, bool resultIsReceiver = false,
        bool appendZero = false, string[]? appendLiterals = null,
        string[]? tupleReturnFields = null, bool providerCulture = false, int[]? argOrder = null,
        bool reresolveWithReceiver = false)
    {
        // exc001 (Task.Run): "run:i"/"run:r" ride the FromResult value slot
        // (int32-family "" / ref "" shape) -- the invoke wrapper consumes
        // the delegate object exactly where the plain/ref value would sit.
        var refs = casts == null
            ? Enumerable.Repeat(rr, pc).ToArray() // placeholder, replaced below
            : casts.Select(c => c.Length == 0 || c == "drop" || c is "run:i" or "run:r" || c.StartsWith("fcap", StringComparison.Ordinal)).ToArray();
        return new ResolvedMethod(cpp, pc, isConsole, rv, rr, refs, inst,
            ParamTypeNames: casts, ResultKind: resultKind,
            PrependCountArg: prependCount, PrependZeroArg: prependZero,
            ReturnTypeName: returnTypeName, ResultIsReceiver: resultIsReceiver,
            AppendZeroArg: appendZero, AppendLiterals: appendLiterals,
            TupleReturnFields: tupleReturnFields, ProviderCulture: providerCulture,
            ArgOrder: argOrder, ReresolveWithReceiver: reresolveWithReceiver);
    }

    private static bool[] ParamRefFlags(string paramTypes)
    {
        if (paramTypes.Length == 0) return Array.Empty<bool>();
        return CodeGenerator.SplitTopLevel(paramTypes).Select(p => p.StartsWith("r:", StringComparison.Ordinal)).ToArray();
    }

    // PARAMETER-level [MarshalAs(UnmanagedType.*)] on a `string` P/Invoke
    // parameter. net48's marshaler honors the per-parameter native type OVER
    // the import CharSet (MEASURED, net48 v4.0.30319, CP_ACP=936; see
    // docs/audit/b5-gaps.md section 35 and tests/cases/pinvoke-marshalas-string):
    //   LPStr (0x14)     -> CP_ACP byte string  ("a:System.String")
    //   LPWStr (0x15)    -> UTF-16              ("u16:System.String")
    //   LPTStr (0x16)    -> UTF-16 on Windows for BOTH import charsets (measured)
    //   LPUTF8Str (0x30) -> UTF-8               ("r:System.String")
    //   no blob (0)      -> the import CharSet (Unicode/Auto -> UTF-16, else CP_ACP)
    // NOTE: the LPTStr arm encodes a WINDOWS platform fact (TCHAR = WCHAR under
    // UNICODE). On POSIX TCHAR is `char`, so a POSIX target must revisit this
    // arm -- the same class of caveat as the "POSIX has no ANSI code page ->
    // fall back to UTF-8" registration for the `a:` arm (b5-gaps sections
    // 34/35). The 0x00 arm is platform-neutral.
    // BStr (0x13) is a DIFFERENT native shape (a length-prefixed SysAllocString
    // pointer) and is LOUD; every other native type on a `string` parameter is
    // LOUD too -- silently falling back to the import CharSet would corrupt the
    // value the callee reads.
    internal static string PInvokeStringEncoding(byte[]? nativeTypes, int index, bool utf16Import, string methodName)
    {
        var nativeType = nativeTypes != null && index >= 0 && index < nativeTypes.Length ? nativeTypes[index] : (byte)0;
        switch (nativeType)
        {
            case 0: return utf16Import ? "u16:System.String" : "a:System.String";
            case MetadataLoader.NativeTypeLPStr: return "a:System.String";
            case MetadataLoader.NativeTypeLPWStr: return "u16:System.String";
            case MetadataLoader.NativeTypeLPTStr: return "u16:System.String";
            case MetadataLoader.NativeTypeLPUTF8Str: return "r:System.String";
            case MetadataLoader.NativeTypeBStr:
                throw new NotSupportedException(
                    $"P/Invoke `string` parameter with [MarshalAs(UnmanagedType.BStr)] on {methodName} is not supported: net48 passes a BSTR (a length-prefixed SysAllocString pointer: 4-byte byte length before the UTF-16 payload, measured prefix `2D 4E 00 00 C8 EF F7 00`), not a NUL-terminated string; this transpiler has no SysAllocString/SysFreeString bridge (docs/audit/b5-gaps.md section 35)");
            default:
                throw new NotSupportedException(
                    $"P/Invoke `string` parameter with unsupported [MarshalAs(UnmanagedType=0x{nativeType:x2})] on {methodName}: only LPStr/LPWStr/LPTStr/LPUTF8Str (or no MarshalAs) are supported for `string` parameters; silently falling back to the import CharSet would hand the callee the wrong native encoding (docs/audit/b5-gaps.md section 35)");
        }
    }

    // WF-M2 (2026-08-07): P/Invoke param encoding -> the emitter cast code.
    // MethodSignatureCoder encodes a struct param as "V:<FullName>" (BYREF as
    // "B:V:<FullName>"); the emitter's cast switch (EmitIcallCallArgs) keys on
    // short STABLE codes. The three registered structs (il2cpp_pinvoke_struct.h
    // -- wfm2 report section 2: System.Drawing.Rectangle/Point + System.Windows.Forms.
    // Message) translate to "rect"/"point"/"msg"; the same code serves both the
    // by-value and by-ref shapes (the emitter distinguishes them by the arg
    // expression shape -- LocAddrExpr address vs value). Everything else keeps
    // its raw encoding: the emitter LOUD-rejects unknown cast codes (never a
    // silent emit), and "r:System.String" must stay untouched for StackFold's
    // string-arg marshalling detection.
    private static string PInvokeCastCode(string token) => token switch
    {
        "V:System.Drawing.Rectangle" or "B:V:System.Drawing.Rectangle" => "rect",
        "V:System.Drawing.Point" or "B:V:System.Drawing.Point" => "point",
        "V:System.Windows.Forms.Message" or "B:V:System.Windows.Forms.Message" => "msg",
        _ => token,
    };

    // GN-17 P0 (pinvokewide): the native C++ RETURN type of a P/Invoke method,
    // derived from the signature's return element type. Mirrors
    // CodeGenerator.PinvokeReturnTypeCpp (int64/uint64 -> int64_t/uint64_t,
    // float/double -> float/double, native int -> intptr_t/uintptr_t, fnptr ->
    // void*). null = not a full-width primitive (int32-family, struct, etc.) --
    // the emitter falls back to the ResultKind-derived carrier exactly as
    // before. This is the width the il2cpp_pinvoke_call<Ret> wrapper MUST use;
    // the old ResultKind-only mapping narrowed every non-"ptr" return to
    // int32_t (int64 4000000001 -> a truncated -294967295).
    private static string? PinvokeRetCpp(SignatureTypeCode returnType) => returnType switch
    {
        SignatureTypeCode.Int64 => "int64_t",
        SignatureTypeCode.UInt64 => "uint64_t",
        SignatureTypeCode.Single => "float",
        SignatureTypeCode.Double => "double",
        SignatureTypeCode.IntPtr => "intptr_t",
        SignatureTypeCode.UIntPtr => "uintptr_t",
        SignatureTypeCode.FunctionPointer => "void*",
        // ptr-pinvoke: an unsafe POINTER return (`int*`/`void*`) is the model's
        // "p" carrier too. Without this arm the il2cpp_pinvoke_call<Ret>
        // wrapper used the int32_t fallback and truncated the x64 address
        // (same defect class as the fnptr arm above; measured on net48).
        SignatureTypeCode.Pointer => "intptr_t",
        _ => null,
    };

    // Decode the signature blob -> (param count, return type byte, per-param raw
    // type bytes) -- overload dispatch needs the raw bytes (char/int/bool share
    // the int32 slot in the MethodSignatureCoder encoding, but Append(char) and
    // Append(int) are different icalls).
    private static (int Count, byte Ret, byte[] Params) RawSignature(MetadataReader md, BlobHandle sigHandle)
    {
        var sig = md.GetBlobReader(sigHandle);
        // randomcase (Join<byte>): a GENERIC method signature (calling
        // convention 0x10/0x18) carries a GenericParameterCount BETWEEN the
        // header and the real param count -- not consuming it misparses the
        // count as the generic param count and shifts every following byte
        // (ret reads the count, ps reads ret...). Same consumption as
        // MethodSignatureCoder.Decode (M2 generics precedent).
        var hdr = sig.ReadSignatureHeader();
        if (hdr.IsGeneric) _ = sig.ReadCompressedInteger(); // GenericParameterCount
        var count = sig.ReadCompressedInteger();
        // ECMA-335 II.23.1.16: strip custom modifiers (0x1F/0x20) on the
        // return type before dispatch (volatile-like modreq/IsReadOnly).
        var ret = MethodSignatureCoder.SkipCustomModifiers(ref sig, sig.ReadByte());
        // P5: GENERICINST (0x15) return types (e.g. Math.SinCos -> ValueTuple)
        // require full consumption of marker + TypeDefOrRef + arg count + elements
        // (ReadParamByte logic, line 1270-1280). ReadTypeHandle() does NOT consume
        // the GENERICINST arguments, so they leak into ps[0] and the mapping never
        // matches. Replicate the ReadParamByte GENERICINST logic here.
        if (ret is 0x15)
        {
            _ = sig.ReadByte(); // CLASS/VALUETYPE marker
            _ = sig.ReadTypeHandle();
            var n = sig.ReadCompressedInteger();
            for (var i = 0; i < n; i++) _ = ReadParamByte(md, ref sig);
        }
        else if (ret is 0x11 or 0x12 or 0x40) _ = sig.ReadTypeHandle();
        // e2e_ilgen: a GENERIC method's ret can be the method's own type
        // parameter -- Interlocked.Exchange<T>/CompareExchange<T> return T
        // (VAR 0x13 / MVAR 0x1E + compressed index). Not consuming the index
        // leaked it into ps[0] ([0x00,0x13] instead of [0x13,0x13]) and the
        // generic Interlocked gate (ps[0]==0x13) never matched. Same
        // consumption ReadParamByte applies to VAR/MVAR params.
        else if (ret is 0x13 or 0x1E) _ = sig.ReadCompressedInteger();
        // G2 (bitconvcase): an SZARRAY return (0x1D, e.g. BitConverter.GetBytes
        // -> byte[]) is followed by its element byte -- not consuming it leaks the
        // element byte into ps[0] and every GetBytes overload resolves to the same
        // indistinguishable shape. Consume recursively (the element itself may carry
        // trailing data).
        else if (ret is 0x1D) _ = ReadParamByte(md, ref sig);
        // 轮 212: a PTR return (void* -- e.g. IntPtr::op_Explicit(IntPtr)->void*)
        // carries its pointee element byte; not consuming it leaks the pointee
        // into ps[0] and the op_Explicit arm never matches (the same class of
        // misalignment as the SZARRAY/GenericInst returns above).
        else if (ret is 0x0F) _ = ReadParamByte(md, ref sig);
        var ps = new byte[count];
        for (var i = 0; i < count; i++) ps[i] = ReadParamByte(md, ref sig);
        return (count, ret, ps);
    }

    // DIAG (轮198): the RawSignature tuple is private to BclResolveCore; the
    // audit probe needs the SAME bytes it would dispatch on. Public wrapper so
    // a wiring diagnosis never re-implements the decoder and drifts.
    public static (int Count, byte Ret, byte[] Params) RawSignatureDiag(
        MetadataReader md, BlobHandle sigHandle) => RawSignature(md, sigHandle);

    // M7 linqcase: Sum/Min/Max are CONCRETE non-generic net48 overloads
    // (Sum(this IEnumerable<int32>), Min/Max likewise -- no MethodSpec, so
    // the generic-argument array is null at dispatch). The i4 aggregate gate
    // in TryMapLinq needs the ELEMENT byte; it lives inside the first
    // parameter's GENERICINST signature. Decode the header + param count +
    // return type, then read the first param -- a GenericInst (0x15) with the
    // CLASS/VALUETYPE marker + TypeDefOrRef + arg count + one element per
    // argument. Returns the first argument's element byte (int32 for the i4
    // family), or null when the signature does not have that shape.
    //
    // REACHABILITY (B1 review): Roslyn emits a MethodSpec for every
    // generic-instantiated LINQ aggregate, so genArgs is non-null for the
    // selector forms and this decoder never sees them. What actually reaches
    // it are the non-generic (header 0x00) Sum/Min/Max/Average MemberRefs.
    // The generic-header handling below is defensive hardening for
    // definition-shaped MemberRefs; no e2e case in this tree produces that
    // shape. It is covered by tests/unit/MethodRefResolverLinqAggregateTests.cs
    // (generic header + VALUETYPE/VAR/MVAR/GENERICINST + exact-end asserts).
    private static byte[]? LinqAggregateElementByte(MetadataReader md, BlobHandle sigHandle)
    {
        var sig = md.GetBlobReader(sigHandle);
        return DecodeLinqAggregateElementByte(md, ref sig);
    }

    // Test seam for the consumption contract: the caller owns the BlobReader so
    // it can assert the exact cursor position after decoding.
    internal static byte[]? DecodeLinqAggregateElementByte(MetadataReader md, ref BlobReader sig)
    {
        var hdr = sig.ReadSignatureHeader();
        // ECMA-335 II.23.2.1: a GENERIC method-definition signature carries the
        // GenericParamCount right after the header. Defensive only (see the
        // REACHABILITY note above): Roslyn call sites carry a MethodSpec, so
        // this shape is exercised by the resolver-level unit tests, not e2e.
        // Without consuming it, count/return/first-param reads drift by one
        // byte and the GenericInst source is never seen.
        if (hdr.IsGeneric) _ = sig.ReadCompressedInteger();
        var count = sig.ReadCompressedInteger();
        if (count < 1) return null;
        // Return type: consume its whole payload with the ECMA-335 table
        // (GENERICINST/SZARRAY/VAR/MVAR/...), not only its leading byte.
        _ = ReadParamByte(md, ref sig);
        var first = MethodSignatureCoder.SkipCustomModifiers(ref sig, sig.ReadByte());
        if (first != 0x15) return null; // not a GenericInst source parameter
        var marker = sig.ReadByte();    // 0x12 CLASS / 0x11 VALUETYPE
        if (marker is not (0x12 or 0x11)) return null;
        _ = sig.ReadTypeHandle();
        var argc = sig.ReadCompressedInteger();
        if (argc < 1) return null;
        // Element: ReadParamByte consumes the trailing payload of VAR/MVAR
        // (index), GENERICINST (marker+handle+args), SZARRAY, ... and returns
        // the dispatch code -- VAR/MVAR stay the 0x13/0x1E placeholders, never
        // a concrete element family.
        var elem = ReadParamByte(md, ref sig);
        for (var i = 1; i < argc; i++) _ = ReadParamByte(md, ref sig);
        // Walk every remaining METHOD parameter too, then require the cursor to
        // sit exactly at the blob end: a surplus/short read means the decoder
        // drifted and no hint may be returned.
        for (var i = 1; i < count; i++) _ = ReadParamByte(md, ref sig);
        if (sig.RemainingBytes != 0) return null;
        return new[] { elem };
    }

    // D-LT-2 (linqtake): Enumerable.TakeWhile/SkipWhile carry TWO net48
    // overloads with IDENTICAL arity and identical parameter bytes --
    // (source, Func<TSource,bool>) and (source, Func<TSource,int,bool>) --
    // so `count`/`ps` cannot distinguish them (both are 2 params, both
    // 0x15 GenericInst). The difference lives in the PREDICATE's GenericInst
    // argument count: Func<TSource,bool> = 2, Func<TSource,int,bool> = 3.
    // Decode the method signature blob up to the SECOND parameter and return
    // its GenericInst arg count (0 when it is not a GenericInst -- a shape
    // the LINQ predicate surface cannot wire anyway). Same consumption rules
    // as LinqAggregateElementByte.
    private static int LinqSecondParamGenericArgCount(MetadataReader md, BlobHandle sigHandle)
    {
        var sig = md.GetBlobReader(sigHandle);
        var hdr = sig.ReadSignatureHeader();
        if (hdr.IsGeneric) _ = sig.ReadCompressedInteger(); // GenericParameterCount
        var count = sig.ReadCompressedInteger();
        if (count < 2) return 0;
        var ret = MethodSignatureCoder.SkipCustomModifiers(ref sig, sig.ReadByte());
        // NOTE: the return type of the LINQ operators is IEnumerable<T> -- a
        // GenericInst (0x15) whose CLASS/VALUETYPE marker + type handle +
        // arg count + args follow the 0x15 byte. It MUST be consumed before
        // the params are read. ReadParamByte CANNOT be used for a GenericInst
        // ret: the 0x15 byte is already consumed as `ret`, so ReadParamByte
        // would read the CLASS marker (0x12) as a standalone type code and
        // misparse the payload (a SZARRAY 0x1D/0x1F ret works because its
        // payload IS an element type byte). Consume the payload manually --
        // the same shape LinqAggregateElementByte walks.
        if (ret is 0x11 or 0x12 or 0x40) _ = sig.ReadTypeHandle();
        else if (ret is 0x1D or 0x1F) _ = ReadParamByte(md, ref sig);
        else if (ret is 0x15)
        {
            _ = sig.ReadByte();              // CLASS/VALUETYPE marker
            _ = sig.ReadTypeHandle();
            var n = sig.ReadCompressedInteger();
            for (var i = 0; i < n; i++) _ = ReadParamByte(md, ref sig);
        }
        _ = ReadParamByte(md, ref sig);   // param 1 (the source array)
        var b = sig.ReadByte();           // param 2 (the predicate)
        if (b != 0x15) return 0;          // not a GenericInst predicate
        var marker = sig.ReadByte();      // 0x12 CLASS / 0x11 VALUETYPE
        if (marker is not (0x12 or 0x11)) return 0;
        _ = sig.ReadTypeHandle();
        return sig.ReadCompressedInteger();
    }

    // Consume one parameter type byte plus all of its trailing data; return the
    // dispatch byte.
    // BYREF (0x10): the element byte is the dispatch payload (ps carries the element
    // byte rather than the 0x10 marker -- Increment(ref int) and Increment(ref long)
    // are therefore distinguishable; the byref semantics at emission are carried by
    // the ldloca LocAddrExpr shape, unrelated to ps).
    private static byte ReadParamByte(MetadataReader md, ref BlobReader sig)
    {
        // ECMA-335 II.23.1.16: custom modifiers (0x1F CMOD_REQD / 0x20
        // CMOD_OPT) precede the modified type -- strip and dispatch on the
        // real byte (SZARRAY is 0x1D only).
        var b = MethodSignatureCoder.SkipCustomModifiers(ref sig, sig.ReadByte());
        switch (b)
        {
            case 0x10: return ReadParamByte(md, ref sig); // BYREF: element follows, ps carries it
            // PTR-SIG (2026-08-22): POINTER types -- the pointed-to element
            // follows and MUST be consumed, otherwise it leaks into the next
            // param slot and shifts every following mapping (the String
            // char*/sbyte* ctor family: (char*,int,int) misread as
            // [0F,03,08]). Returning the ELEMENT byte discriminates naturally:
            // char* -> 0x03, sbyte* -> 0x04 (no plain-char ctor shape collides).
            case 0x0F: return ReadParamByte(md, ref sig);
            case 0x11 or 0x12 or 0x40: _ = sig.ReadTypeHandle(); break;
            case 0x1D: _ = ReadParamByte(md, ref sig); break; // SZARRAY: element follows
            // GN-10 (i): multidim ARRAY (0x14) -- element type + rank +
            // sizes + lobounds must ALL be consumed, otherwise the payload
            // leaks into the next param/arg slot and shifts every following
            // mapping. Mirrors the GenericArgFullNames name table's rule.
            case 0x14: ConsumeMultidimPayload(md, ref sig); break;
            case 0x13 or 0x1E: _ = sig.ReadCompressedInteger(); break; // VAR/MVAR: index follows
            case 0x15:                                                // GenericInst
                // CLASS/VALUETYPE marker byte precedes the definition index
                // (MethodSignatureCoder.GenericInst precedent, delechain evidenced
                // `15 12 35 02 08 08`) -- without consuming the marker the
                // index reads the marker byte and the arg count reads the
                // index (read out of bounds for real generic params).
                sig.ReadByte();
                _ = sig.ReadTypeHandle();
                var n = sig.ReadCompressedInteger();
                for (var i = 0; i < n; i++) _ = ReadParamByte(md, ref sig);
                break;
        }
        return b;
    }

    // GN-10 (i): consume a multidim ARRAY (0x14) type payload -- element type
    // (through the full ReadParamByte table so nested shapes recurse), rank,
    // sizes and lobounds. Shared by ReadParamByte (the genArgs producer) and
    // GenericArgFullNames (the name table) so both stay byte-parallel.
    private static void ConsumeMultidimPayload(MetadataReader md, ref BlobReader sig)
    {
        _ = ReadParamByte(md, ref sig); // element type
        _ = sig.ReadCompressedInteger(); // rank
        var numSizes = sig.ReadCompressedInteger();
        for (var i = 0; i < numSizes; i++) _ = sig.ReadCompressedInteger();
        var numLoBounds = sig.ReadCompressedInteger();
        for (var i = 0; i < numLoBounds; i++) _ = sig.ReadCompressedInteger();
    }

    // D-MAR-1 + P-D2 #3: capture the FULL TYPE NAME of every nameful generic
    // argument in a MethodSpec signature -- VALUETYPE (0x11, the Marshal struct
    // family SizeOf<Rectangle>() needs "System.Drawing.Rectangle"), CLASS (0x12)
    // and TypeHandle (0x40, custom delegate types -- the GDFFP typeId source)
    // and GenericInst (0x15, Func`N/Action`N delegate instantiations). The blob
    // is re-read from the start with the SAME consumption rules as ReadParamByte,
    // so the returned array stays parallel to the caller's genArgs byte array.
    // Returns null when NO argument is nameful (the common case -- the callers
    // avoid the extra work).
    private static string[]? GenericArgFullNames(MetadataReader md, BlobHandle sigHandle, byte[] genArgs)
    {
        var sig = md.GetBlobReader(sigHandle);
        if (sig.ReadByte() != 0x0A) return null; // not GENERICINST(0x0A)
        var argc = sig.ReadCompressedInteger();
        // B4-1: the name table is indexed against the genArgs producer's
        // array; a count drift is a broken contract, not a "no names" case.
        if (argc != genArgs.Length)
        {
            throw new NotSupportedException(
                $"GenericArgFullNames: MethodSpec arg count {argc} != genArgs.Length {genArgs.Length}");
        }
        string?[] names = new string?[argc];
        var any = false;
        for (var i = 0; i < argc; i++)
        {
            var b = MethodSignatureCoder.SkipCustomModifiers(ref sig, sig.ReadByte());
            // B4-1: BYREF (0x10) / PTR (0x0F) dispatch on their ELEMENT in
            // ReadParamByte, so the consumer-visible genArgs byte is the
            // pointee's; consume with the same rule and compare against the
            // producer's byte.
            var canonical = b is 0x10 or 0x0F ? ReadParamByte(md, ref sig) : b;
            switch (b)
            {
                case 0x11 or 0x12 or 0x40:
                {
                    var n = ResolveGenericArgTypeName(md, sig.ReadTypeHandle());
                    names[i] = n;
                    any = true;
                    break;
                }
                // P-D2 #3: a GenericInst argument (GetDelegateForFunctionPointer
                // <Func`N/..>) -- named with the same canonical M3 instance name a
                // delegate newobj of that instantiation stamps (so the GDFFP
                // typeId matches a normally-created delegate's at Combine/Equals).
                case 0x15:
                {
                    names[i] = GenericInstArgName(md, ref sig);
                    any = true;
                    break;
                }
                case 0x1D or 0x1F:
                    // GN-10 (i): SZARRAY -- the element type follows and must be
                    // consumed through the SAME recursive rule as ReadParamByte
                    // (a bare ReadByte leaves a struct/array element's payload
                    // to be misread as the next argument).
                    _ = ReadParamByte(md, ref sig);
                    break;
                case 0x14:
                    // GN-10 (i): multidim ARRAY -- element + rank + sizes +
                    // lobounds (the ReadParamByte-parallel consumption).
                    ConsumeMultidimPayload(md, ref sig);
                    break;
                case 0x13 or 0x1E:
                    _ = sig.ReadCompressedInteger(); // VAR/MVAR: index follows
                    break;
            }
            // B4-1: slot-parallel contract with the genArgs producer (both
            // walk the same blob); a divergent byte means the consumer would
            // index the wrong slot.
            if (canonical != genArgs[i])
            {
                throw new NotSupportedException(
                    $"GenericArgFullNames: slot {i} decodes 0x{canonical:X2} != genArgs 0x{genArgs[i]:X2} (name table / producer drift)");
            }
        }
        // B4-1: both passes must consume the blob EXACTLY -- leftover bytes
        // mean a type's trailing payload leaked and every later slot is
        // suspect (the pre-fix silent-null behavior hid this).
        if (sig.RemainingBytes != 0)
        {
            throw new NotSupportedException(
                $"GenericArgFullNames: {sig.RemainingBytes} MethodSpec blob byte(s) unconsumed after {argc} generic argument(s)");
        }
        return any ? names.Select(n => n ?? "?").ToArray() : null;
    }

    private static string? ResolveGenericArgTypeName(MetadataReader md, EntityHandle th) =>
        th.Kind switch
        {
            HandleKind.TypeReference => md.GetFullName((TypeReferenceHandle)th),
            HandleKind.TypeDefinition => md.GetFullName((TypeDefinitionHandle)th),
            HandleKind.TypeSpecification => GenericDefinitionName(md, (TypeSpecificationHandle)th),
            _ => null,
        };

    // P-D2 #3: GenericInst generic-argument name -- the canonical M3 instance
    // name "{definition name}_{arg...}" (the EXACT form StackFold's
    // GenericInstantiationName produces for a delegate newobj typeId input),
    // decoded from the MethodSpec blob position (marker + definition handle +
    // count + one byte per arg).
    private static string GenericInstArgName(MetadataReader md, ref BlobReader sig)
    {
        sig.ReadByte(); // CLASS/VALUETYPE marker byte
        var defHandle = sig.ReadTypeHandle();
        string defName = defHandle.Kind switch
        {
            HandleKind.TypeReference => md.GetFullName((TypeReferenceHandle)defHandle),
            HandleKind.TypeDefinition => md.GetFullName((TypeDefinitionHandle)defHandle),
            HandleKind.TypeSpecification => GenericDefinitionName(md, (TypeSpecificationHandle)defHandle),
            _ => "?",
        };
        var n = sig.ReadCompressedInteger();
        var args = new string[n];
        for (var i = 0; i < n; i++)
        {
            var ab = MethodSignatureCoder.SkipCustomModifiers(ref sig, sig.ReadByte());
            args[i] = ab switch
            {
                // Mirrors StackFold.ReadM3Arg (the M3 generic-arg name table) --
                // kept in sync so a GDFFP<Func<..>> typeId equals a delegate
                // newobj's typeId.
                0x02 => "bool", 0x03 => "char", 0x04 => "sbyte", 0x05 => "byte",
                0x06 => "short", 0x07 => "ushort", 0x08 => "int", 0x09 => "uint",
                0x0A => "long", 0x0B => "ulong", 0x0C => "float", 0x0D => "double",
                0x0E => "string", 0x1C => "object", 0x1D => ReadM3ArrayArg(md, ref sig),
                0x14 => ReadM3MultidimArg(md, ref sig),
                0x11 or 0x12 or 0x40 => MethodSignatureCoder.ResolveM3ArgTypeName(md, ref sig),
                0x15 => GenericInstArgName(md, ref sig),
                // GN-14 (a-1): 0x13/0x1E VAR/MVAR. The compressed parameter
                // index MUST be consumed (the sibling GEN-12/GN-13 VAR arms --
                // StackFold/CodeGenerator ReadM3VarArg, MethodRefResolver
                // .ReadM3VarArg -- all consume it); the old literal "int" left
                // the index byte in the stream, misaligning the next argument
                // (the "byte 0x00 in P-D2 #3 GDFFP typeId naming" crash).
                // Outside a body pass ReadM3VarArg's hint is null -> "int".
                0x13 or 0x1E => ReadM3VarArg(ref sig),
                var other => throw new NotSupportedException($"generic argument byte 0x{other:X2} in P-D2 #3 GDFFP typeId naming"),
            };
        }
        return defName + "_" + string.Join("_", args);
    }

    //--------------------------------------------------------------------------
    // P-D2 #2: GetFunctionPointerForDelegate -> GfpS dispatch resolution.
    // The delegate argument's Invoke signature (full-width leaf-ABI C++ types,
    // the SAME mapping as the #1 multicast helper cast table) determines the
    // GfpS module (thunks + strong-root slots + dispatcher) the resolver
    // registers; the returned ResolvedMethod names the dispatcher so the
    // emitter emits `il2cpp_delegate_gfp_<hash>(d)` (void* / "ptr" result).
    //--------------------------------------------------------------------------
    private static ResolvedMethod? BuildDelegateGfpDispatch(MetadataReader md, string? delegateTypeName)
    {
        var name = DelegateGfpForPinvokeParam(md, delegateTypeName);
        if (name == null) return null;
        return I(name, 1, true, false, false, new[] { "" }, "ptr");
    }

    // P-D2 #2/#4 SHARED helper: resolve a delegate type name to its per-signature
    // GfpS dispatcher -- decodes the Invoke MethodDef signature (full-width
    // leaf-ABI C++ types), registers the GfpS module for the generated.h flush,
    // and returns the dispatcher name ("il2cpp_delegate_gfp_<hash>"). Null when
    // the name is not a resolvable delegate (absent from the input assembly
    // metadata / array / object / BCL generic types).
    internal static string? DelegateGfpForPinvokeParam(MetadataReader md, string? delegateTypeName)
    {
        if (string.IsNullOrEmpty(delegateTypeName)) return null;
        var sig = ResolveDelegateGfpSignature(md, delegateTypeName);
        if (sig == null) return null;
        var hash = SigHash.Hash(sig.Value.Ret + "(" + string.Join(",", sig.Value.Params) + ")");
        CodeGenerator.RegisterDelegateGfpModule(sig.Value.Ret, sig.Value.Params, hash);
        return $"il2cpp_delegate_gfp_{hash}";
    }

    // P-D2 #2: find the delegate TypeDef (full name match in the input
    // assembly metadata -- the SAME md.GetFullName form StackFold's tracked
    // arg0Type carries) and decode its Invoke MethodDef signature into the
    // leaf-ABI C++ types. Null when the type is absent / has no Invoke / has an
    // unsupported signature arm (the caller falls back to the conservative
    // icall_delegate_get_fn_ptr path).
    private static (string Ret, string[] Params)? ResolveDelegateGfpSignature(MetadataReader md, string? delegateTypeName)
    {
        if (string.IsNullOrEmpty(delegateTypeName)) return null;
        foreach (var th in md.TypeDefinitions)
        {
            if (md.GetFullName(th) != delegateTypeName) continue;
            // P2-HARDEN #2: the type must be a REAL delegate -- its base chain
            // reaches System.MulticastDelegate / System.Delegate. The old
            // name+Invoke heuristic misclassified a non-delegate class that
            // happens to declare an Invoke method (a GFPD generic argument),
            // and the runtime would flatten the non-delegate object's garbage
            // as invocation-list leaves. Corpus had zero such hits -- pure
            // defensive hardening (mirrors StackFold.IsDelegateType's chain).
            if (!IsDelegateSubclass(md, th)) return null;
            foreach (var mh in md.GetTypeDefinition(th).GetMethods())
            {
                var m = md.GetMethodDefinition(mh);
                if (md.GetString(m.Name) != "Invoke") continue;
                var (_, returnType, paramTypes, _) = MethodSignatureCoder.Decode(md, m.Signature);
                var retCpp = DelegateGfpReturnCpp(returnType);
                if (retCpp == null) return null;
                var parts = paramTypes.Length == 0
                    ? Array.Empty<string>()
                    : CodeGenerator.SplitTopLevel(paramTypes).ToArray();
                var paramCpp = new string[parts.Length];
                for (var i = 0; i < parts.Length; i++)
                {
                    var pc = DelegateGfpParamCpp(parts[i]);
                    if (pc == null) return null;
                    paramCpp[i] = pc;
                }
                return (retCpp, paramCpp);
            }
            return null; // the type is found but has no Invoke method
        }
        return null;
    }

    // P2-HARDEN #2: whether a TypeDef's base-class chain reaches
    // System.MulticastDelegate / System.Delegate (the metadata-only mirror of
    // StackFold.IsDelegateType's model walk -- the resolver has no TypeDef
    // list here). In-module user bases (HandleKind.TypeDefinition) are walked;
    // an out-of-module base (BCL / cross-assembly TypeReference) is terminal:
    // a real custom delegate's DIRECT base is the MulticastDelegate TypeRef,
    // so a terminal non-MulticastDelegate name (e.g. System.Object) proves it
    // is not a delegate.
    private static bool IsDelegateSubclass(MetadataReader md, TypeDefinitionHandle handle)
    {
        for (var cur = handle; !cur.IsNil;)
        {
            var baseHandle = md.GetTypeDefinition(cur).BaseType;
            if (baseHandle.IsNil) return false;
            string? name;
            TypeDefinitionHandle? next = null;
            if (baseHandle.Kind == HandleKind.TypeReference)
                name = md.GetFullName((TypeReferenceHandle)baseHandle);
            else if (baseHandle.Kind == HandleKind.TypeDefinition)
            {
                name = md.GetFullName((TypeDefinitionHandle)baseHandle);
                next = (TypeDefinitionHandle)baseHandle;
            }
            else
                return false; // TypeSpec base (generic) -- never a delegate
            if (name == "System.MulticastDelegate" || name == "System.Delegate") return true;
            if (next == null) return false;
            cur = next.Value;
        }
        return false;
    }

    // Return-type -> leaf-ABI C++ (ReturnTypeCpp-equivalent; float RETURN is
    // float -- the #1 asymmetry). Null = unsupported (value type / fnptr /
    // byref / ptr / typedref / generic params).
    private static string? DelegateGfpReturnCpp(SignatureTypeCode code) => code switch
    {
        SignatureTypeCode.Void => "void",
        SignatureTypeCode.Boolean or SignatureTypeCode.Char or SignatureTypeCode.SByte or
        SignatureTypeCode.Byte or SignatureTypeCode.Int16 or SignatureTypeCode.UInt16 or
        SignatureTypeCode.Int32 or SignatureTypeCode.UInt32 => "int32_t",
        SignatureTypeCode.Int64 or SignatureTypeCode.UInt64 => "int64_t",
        SignatureTypeCode.Single => "float",
        SignatureTypeCode.Double => "double",
        SignatureTypeCode.IntPtr or SignatureTypeCode.UIntPtr => "intptr_t",
        SignatureTypeCode.String or SignatureTypeCode.Object or SignatureTypeCode.SZArray or
        SignatureTypeCode.Array or SignatureTypeCode.GenericTypeInstance or SignatureTypeCode.TypeHandle => "Il2CppObject*",
        (SignatureTypeCode)0x12 => "Il2CppObject*", // CLASS return (raw byte convention)
        _ => null,
    };

    // Parameter part -> leaf-ABI C++ (ParamTypesCpp-equivalent; float PARAM is
    // double -- the #1 asymmetry). Null = unsupported (V:/F:/P:/B:/T:).
    private static string? DelegateGfpParamCpp(string part) => part switch
    {
        "i" or "b" or "c" or "i1" or "u1" or "i2" or "u2" or "tr" => "int32_t",
        "l" or "q" => "int64_t",
        "f" or "d" => "double",
        "n" => "intptr_t",
        // ELEMENT_TYPE_U (0x19): native unsigned int, full pointer width.
        "u" => "uintptr_t",
        var r when r.StartsWith("r:", StringComparison.Ordinal) => "Il2CppObject*",
        _ => null,
    };

    // Whether the return type is a managed reference. Note:
    // System.Reflection.Metadata.SignatureTypeCode has no Class member (0x12 CLASS
    // is remapped to TypeHandle(0x40)), so the decision is made on the raw byte:
    //   0x0E STRING / 0x12 CLASS / 0x1C OBJECT / 0x40 TypeHandle (nested class/ref)
    //   / 0x15 GENERICINST (delegate/List`N -- always a reference object in the
    //   reachable surface) -> ref;
    //   everything else (0x08 I4 etc.) -> value.
    // (0x15 matches ReturnTypeCpp's GenericTypeInstance arm in CodeGenerator.cs
    // -- delecb2 residual: MakeAdder returned Func<int,int> but IsRefType missed
    // 0x15, so the result temp/local degraded to int32_t.)
    private static bool IsRefType(SignatureTypeCode code)
    {
        var b = (byte)code;
        return b is 0x0E or 0x12 or 0x1C or 0x40 or 0x15 or 0x1D or 0x1F;
    }

    private static string ResolveOwnerFullName(MetadataReader md, EntityHandle parent) =>
        parent.Kind switch
        {
            HandleKind.TypeReference => md.GetFullName((TypeReferenceHandle)parent),
            HandleKind.TypeDefinition => md.GetFullName((TypeDefinitionHandle)parent),
            // M3 generics: a MemberRef on a generic instantiation carries a
            // TypeSpec parent. The METHOD NAME HASH uses the generic
            // DEFINITION's full name (the instantiation shares the definition
            // body); the instantiation suffix is dropped for the hash input.
            HandleKind.TypeSpecification => GenericDefinitionName(md, (TypeSpecificationHandle)parent),
            _ => "?",
        };

    // TypeSpec -> generic DEFINITION name ("Box`1<int>" -> "Box`1" -- the method
    // hash input uses the definition name).
    private static string GenericDefinitionName(MetadataReader md, TypeSpecificationHandle handle)
    {
        var spec = md.GetTypeSpecification(handle);
        var sig = md.GetBlobReader(spec.Signature);
        var header = sig.ReadByte();
        if (header != 0x15)
        {
            // G1 (C1): a multidim ARRAY (0x14) TypeSpec as the MemberRef OWNER
            // (`int32_t[0...,0...]::Get(int32,int32)` -- the multidim indexer
            // lower: Get/Set are runtime-synthesized array methods whose owner
            // is the multidim array type). The token is element- and
            // rank-aware "[<elem><rank>]" -- the SAME token the four-place
            // generic-arg rule emits, so the multidim owner's method hash
            // binds to the multidim icall the MethodMap emits.
            if (header == 0x14)
                return ReadM3MultidimArg(md, ref sig);
            throw new NotSupportedException($"TypeSpec signature byte 0x{header:X2} not GenericInst(0x15) in M3 (owner-resolution context)");
        }
        var defType = sig.ReadByte();
        _ = defType;
        var defHandle = sig.ReadTypeHandle();
        return defHandle.Kind switch
        {
            HandleKind.TypeReference => md.GetFullName((TypeReferenceHandle)defHandle),
            HandleKind.TypeDefinition => md.GetFullName((TypeDefinitionHandle)defHandle),
            HandleKind.TypeSpecification => GenericDefinitionName(md, (TypeSpecificationHandle)defHandle),
            _ => throw new NotSupportedException($"generic definition kind {defHandle.Kind} in M3"),
        };
    }

    private static string cppPrefixForTuple(MetadataReader md, EntityHandle parent, string ownerDef)
    {
        if (parent.Kind == HandleKind.TypeSpecification)
        {
            try { return GenericInstantiationName(md, (TypeSpecificationHandle)parent); }
            catch { return ownerDef; }
        }
        return ownerDef;
    }

    // Whether the SINGLE parameter of a ValueTuple`N::Equals member reference
    // is the same instantiation (the strongly-typed IEquatable overload) --
    // the object overload keeps the ValueType default path.
    private static bool SignatureArgIsSameTuple(MetadataReader md, BlobHandle sigHandle, string tupleInstanceName)
    {
        try
        {
            var sig = md.GetBlobReader(sigHandle);
            sig.ReadSignatureHeader();
            if (sig.ReadCompressedInteger() != 1) return false;
            var retByte = sig.ReadByte();
            if (retByte == 0x01) { } // void
            else if (retByte is 0x11 or 0x12) _ = sig.ReadTypeHandle();
            var pb = sig.ReadByte();
            if (pb != 0x15) return false;
            sig.ReadByte(); // CLASS/VALUETYPE marker
            var defHandle = sig.ReadTypeHandle();
            var defName = defHandle.Kind switch
            {
                HandleKind.TypeReference => md.GetFullName((TypeReferenceHandle)defHandle),
                HandleKind.TypeDefinition => md.GetFullName((TypeDefinitionHandle)defHandle),
                _ => null,
            };
            if (defName == null || !ValueTupleSupport.IsValueTupleName(defName)) return false;
            // Compare the ARITY only: csc emits Equals(ValueTuple`N<...>) with
            // the same instantiation, and the arity is what the helper shape
            // depends on (both sides are the receiver's own struct type).
            return ValueTupleSupport.Arity(defName) == ValueTupleSupport.Arity(tupleInstanceName);
        }
        catch { return false; }
    }

    // Whether the SINGLE parameter of a ValueTuple`N/Tuple`N::Equals member
    // reference is System.Object (the boxed-value overload of Equals(object)).
    // Signature shape: 20 01 02 <ret> <0x1C>   (instance, 1 param, bool ret,
    // param CLASS object). pc==1 is Equals (object); pc==0 is .ctor/too-few.
    private static bool SignatureArgIsObject(MetadataReader md, BlobHandle sigHandle)
    {
        try
        {
            var sig = md.GetBlobReader(sigHandle);
            sig.ReadSignatureHeader();
            if (sig.ReadCompressedInteger() != 1) return false;
            var retByte = sig.ReadByte();
            if (retByte == 0x01) { } // void (no payload)
            else if (retByte is 0x11 or 0x12) _ = sig.ReadTypeHandle(); // CLASS/VALUETYPE payload
            // primitive ret bytes (0x02 bool, 0x08 int32, ...) carry no payload
            return sig.ReadByte() == 0x1C; // CLASS object parameter
        }
        catch { return false; }
    }

    private static bool TupleItemIsReference(MetadataReader md, TypeSpecificationHandle parent, int itemK)
    {
        try
        {
            var spec = md.GetTypeSpecification(parent);
            var sig = md.GetBlobReader(spec.Signature);
            if (sig.ReadByte() != 0x15) return false;
            _ = sig.ReadByte();
            _ = sig.ReadTypeHandle();
            var argCount = sig.ReadCompressedInteger();
            if (itemK < 1 || itemK > argCount) return itemK > argCount;
            for (var i = 1; i <= argCount; i++)
            {
                var b = sig.ReadByte();
                // Nested generic-inst arg (0x15) carries extra bytes; skip via helper.
                if (b == 0x15)
                {
                    _ = sig.ReadByte();
                    _ = sig.ReadTypeHandle();
                    var nc = sig.ReadCompressedInteger();
                    for (var j = 0; j < nc; j++) _ = sig.ReadByte();
                    if (i == itemK) return true;
                    continue;
                }
                // SZARRAY/ARRAY carry an element byte.
                if (b is 0x1D or 0x1F)
                {
                    _ = sig.ReadByte();
                    if (i == itemK) return true;
                    continue;
                }
                // CLASS/VALUETYPE carry a coded index.
                if (b is 0x11 or 0x12)
                {
                    _ = sig.ReadCompressedInteger();
                    if (i == itemK) return true;
                    continue;
                }
                if (i == itemK)
                    return b is 0x0E or 0x1C or 0x12;
            }
        }
        catch { }
        return false;
    }

    // Object::ToString / Object::GetHashCode on a Tuple/ValueTuple receiver:
    // the receiver's tracked type is the generated tuple struct, so the call
    // lowers to the struct's member helper (the object icall would cast the
    // struct value to Il2CppObject* -- uncompilable). Equals stays on the
    // Object path (the boxed-equality icall).
    private static ResolvedMethod? TryMapTupleObjectMember(string receiverType, string name, int count)
    {
        if (!ValueTupleSupport.IsValueTupleName(receiverType)) return null;
        ValueTupleSupport.Require(receiverType);
        switch (name)
        {
            case "ToString" when count == 0:
                return new ResolvedMethod(ValueTupleSupport.ToStringFn(receiverType), 0, false, true, true,
                    new[] { true }, true, ParamTypeNames: new[] { "tupref" });
            case "GetHashCode" when count == 0:
                // GetHashCode returns int32 (a VALUE, not a managed reference) --
                // ReturnsRef must be false or the result slot is declared
                // Il2CppObject* and every int32 store fails.
                return new ResolvedMethod(ValueTupleSupport.GetHashCodeFn(receiverType), 0, false, true, false,
                    new[] { true }, true, ParamTypeNames: new[] { "tupref" });
            default:
                return null;
        }
    }

    // TypeSpec -> generic INSTANTIATION name (same encoding as StackFold:
    // "Box`1<int>" -> "Box`1_int").
    // R2b P2 (closed generic clone context): while a closed instantiation's
    // method body is folded/emitted, a VAR (0x13) generic argument in an
    // inner TypeSpec denotes THAT instantiation's T -- not the metadata
    // definition's M3 default ("int"). CodeGenerator sets this to the
    // current type's InstantiationSuffix (null for definitions) around the
    // body pass. Consumers: GenericInstantiationName's 0x13 arm (below) and
    // StackFold's ReadM3Arg (field owners / newobj type names). Callers
    // outside a body pass (load time, non-generic contexts) see null and
    // keep the historical "int" encoding.
    //
    // THREAD-AFFINE STORAGE IS LOAD-BEARING, not an optimization: this is
    // ambient "current body" context, not global configuration. Emission of a
    // body is synchronous on one thread, and the readers above are reached
    // deep in folding without a body parameter, so the value must be ambient
    // to that thread only. The call sites save the previous value, set the
    // current clone's suffix, and restore in `finally`; that save/set/restore
    // is sound exactly when the storage is per-thread. With a process-wide
    // static, two threads (xUnit parallel collections, or two parallel emit
    // passes) race on one slot: each may restore the other's `prev`, and a
    // body then silently resolves typeof(T) / generic clone field types with a
    // FOREIGN instantiation suffix (observed: "System.Int32" instead of
    // "System.String"). A global lock was rejected: it serializes a hot
    // single-threaded path and still cannot make interleaved save/restore
    // blocks on one thread correct. AsyncLocal was rejected as unnecessary
    // and misleading: there is no `await` between set and use (the pass is
    // synchronous), so async-flow capture buys nothing over thread affinity.
    [ThreadStatic] private static string? _instantiationSuffixHint;
    public static string? InstantiationSuffixHint
    {
        get => _instantiationSuffixHint;
        set => _instantiationSuffixHint = value;
    }

    // GN-13 fix4: the per-argument components of the current clone's
    // InstantiationSuffix (see TypeDef.InstantiationSuffixParts). Set in
    // lockstep with InstantiationSuffixHint around each body pass. A VAR
    // (0x13) argument inside an open self/owner TypeSpec is resolved by INDEX
    // through InstantiationVarSuffix so an arity>=2 clone does not echo the
    // whole joined suffix once per argument (the doubling this batch fixes).
    // Null for arity-1 / definition bodies (legacy path).
    // Same thread-affine reasoning as InstantiationSuffixHint above: this is
    // part of the ambient current-body context and must not cross threads.
    [ThreadStatic] private static string[]? _instantiationSuffixHintParts;
    public static string[]? InstantiationSuffixHintParts
    {
        get => _instantiationSuffixHintParts;
        set => _instantiationSuffixHintParts = value;
    }

    // GN-13 fix4: the clone argument at generic-parameter index `idx`, or null
    // when no per-argument array is active (arity-1 / definition / non-generic
    // pass -> the caller keeps the legacy whole-suffix behavior). Single
    // implementation shared by the four 0x13 arms (StackFold / CodeGenerator /
    // MethodRefResolver x2) so all producers name the same token.
    public static string? InstantiationVarSuffix(int idx)
        => InstantiationSuffixHintParts is { Length: > 1 } parts
           && (uint)idx < (uint)parts.Length
            ? parts[idx]
            : null;

    // P-G3/paircase Cmp: resolve a VAR (0x13) TypeSpec to the CONCRETE type
    // name through the enclosing clone's suffix (InstantiationSuffixHint --
    // the R2b P2 mechanism). "string_string" -> VAR:0 = "string" -> the
    // managed full name "System.String"; null when the token is not a VAR
    // TypeSpec or no suffix is active (a definition body / non-generic pass).
    public static string? SharedCloneVarTypeName(MetadataReader md, int token)
    {
        var h = MetadataTokens.Handle(token);
        if (h.Kind != HandleKind.TypeSpecification) return null;
        var sig = md.GetBlobReader(md.GetTypeSpecification((TypeSpecificationHandle)h).Signature);
        if (sig.ReadByte() != 0x13) return null;
        var vIdx = sig.ReadCompressedInteger();
        var hint = InstantiationSuffixHint;
        if (hint == null) return null;
        // GN-13 fix4: an arity>=2 clone resolves the index through the
        // per-argument array (a component may itself contain '_'); arity-1
        // keeps the legacy single-suffix split (StackFoldTests.Ldtoken).
        var part = InstantiationSuffixHintParts is { Length: > 1 }
            ? InstantiationVarSuffix(vIdx)
            : hint.Split('_') is { } pp && vIdx < pp.Length ? pp[vIdx] : null;
        if (part == null) return null;
        return SuffixToManagedTypeName(part);
    }

    // P-G3/paircase Cmp: true when the VAR TypeSpec's concrete clone arg is a
    // REFERENCE type (System.String / a user class). The boxed value types and
    // user structs are false. Used to (a) deref a constrained callvirt receiver
    // loaded by address (ldarga.s) back to the object, and (b) turn `box !0`
    // into identity for a reference-typed T.
    public static bool SharedCloneVarTypeIsRef(MetadataReader md, int token, IReadOnlyList<TypeDef>? types)
    {
        var concrete = SharedCloneVarTypeName(md, token);
        if (concrete == null) return false;
        var t = types == null ? null : TypeLookup.Find(types, concrete);
        if (t != null) return !t.IsValueType;
        return concrete is not ("System.Int32" or "System.Int64" or "System.UInt64"
            or "System.Double" or "System.Single" or "System.Boolean" or "System.Char"
            or "System.Byte" or "System.SByte" or "System.Int16" or "System.UInt16"
            or "System.UInt32" or "System.Decimal");
    }

    // Map one clone-suffix generic argument (the M3 short encoding) to the
    // managed TYPE FULL NAME. Shared with StackFold's constrained-marker decode.
    internal static string SuffixToManagedTypeName(string suffix) => suffix switch
    {
        "int" => "System.Int32",
        "uint" => "System.UInt32",
        "long" => "System.Int64",
        "ulong" => "System.UInt64",
        "double" => "System.Double",
        "float" => "System.Single",
        "bool" => "System.Boolean",
        "char" => "System.Char",
        "byte" => "System.Byte",
        "sbyte" => "System.SByte",
        "short" => "System.Int16",
        "ushort" => "System.UInt16",
        "string" => "System.String",
        "object" => "System.Object",
        "array" => "System.Array",
        // G1 (C1): an array-argument token "[<elementSuffix>]" decodes to the
        // managed ARRAY type name (recursion maps the element).
        var t when t.Length >= 2 && t[0] == '[' && t[^1] == ']'
            => SuffixToManagedTypeName(t[1..^1]) + "[]",
        _ => suffix, // user class args already carry their full name
    };

    private static string GenericInstantiationName(MetadataReader md, TypeSpecificationHandle handle)
    {
        var spec = md.GetTypeSpecification(handle);
        var sig = md.GetBlobReader(spec.Signature);
        var header = sig.ReadByte();
        if (header != 0x15)
        {
            // G1 (C1): a multidim ARRAY (0x14) TypeSpec -- the element- and
            // rank-aware token (the same four-place multidim rule).
            if (header == 0x14)
                return ReadM3MultidimArg(md, ref sig);
            throw new NotSupportedException($"TypeSpec signature byte 0x{header:X2} not GenericInst(0x15) in M3");
        }
        // GenericInst definition: ELEMENT_TYPE_CLASS(0x12)/VALUETYPE(0x11)/
        // TypeSpec(0x1B) + TypeDefOrRef coded index (Roslyn references the
        // generic definition via CLASS).
        var defType = sig.ReadByte();
        _ = defType; // consumed; M3 accepts CLASS/VALUETYPE
        EntityHandle defHandle = sig.ReadTypeHandle();
        string defName = defHandle.Kind switch
        {
            HandleKind.TypeReference => md.GetFullName((TypeReferenceHandle)defHandle),
            HandleKind.TypeDefinition => md.GetFullName((TypeDefinitionHandle)defHandle),
            HandleKind.TypeSpecification => GenericInstantiationName(md, (TypeSpecificationHandle)defHandle),
            _ => throw new NotSupportedException($"generic definition kind {defHandle.Kind} in M3"),
        };
        var argCount = sig.ReadCompressedInteger();
        var args = new string[argCount];
        for (var i = 0; i < argCount; ++i)
        {
            // ECMA-335 II.23.1.16: strip custom modifiers (0x1F/0x20) first.
            var b = MethodSignatureCoder.SkipCustomModifiers(ref sig, sig.ReadByte());
            args[i] = ReadM3GenericArgName(md, ref sig, b);
        }
        GenericUsageAnalyzer.CollapseInstantiation(defName, args); // P-G2 shared collapse
        // GN-N5: disambiguate colliding generic-instance names (Sanitize maps
        // '.' and '_' identically -- "Box<Cases.A_B>" vs "Box<Cases.A.B").
        return defName + "_" + string.Join("_", args)
            + TypeEmitter.GenericInstanceCppNameSuffix(defName, args);
    }

    // The generic-ARGUMENT names of a TypeSpec parent (the decode
    // GenericInstantiationName performs, minus the name join) -- the
    // Dictionary`2 mapper needs the KEY type to derive a tuple-key shape.
    // null when the TypeSpec is not a GenericInst.
    private static string[]? GenericInstantiationArgs(MetadataReader md, TypeSpecificationHandle handle)
    {
        try
        {
            var spec = md.GetTypeSpecification(handle);
            var sig = md.GetBlobReader(spec.Signature);
            if (sig.ReadByte() != 0x15) return null;
            sig.ReadByte(); // CLASS/VALUETYPE marker
            _ = sig.ReadTypeHandle();
            var argCount = sig.ReadCompressedInteger();
            var args = new string[argCount];
            for (var i = 0; i < argCount; ++i)
                args[i] = ReadM3GenericArgName(md, ref sig,
                    MethodSignatureCoder.SkipCustomModifiers(ref sig, sig.ReadByte()));
            return args;
        }
        catch (NotSupportedException) { return null; }
    }

    // ONE generic-argument byte -> its M3 name token (shared by
    // GenericInstantiationName and GenericInstantiationArgs).
    private static string ReadM3GenericArgName(MetadataReader md, ref BlobReader sig, byte b)
    {
        // M6 generic-argument expansion (the same byte table as
        // StackFold.cs GenericInstantiationName / CodeGenerator.cs
        // GenericInstantiationName): dictcase hit 0x0E
        // (Dictionary<string,int>), linqcase hit 0x02 (Func<int,bool>)
        // -- before the expansion every non-int32 arg threw here and
        // the transpile died before codegen. The suffix feeds the
        // generic-instance C++ name ({def}_<arg>_...), matching
        // TypeEmitter's {TypeCppName}_int encoding.
        return b switch
        {
            0x02 => "bool",
            0x03 => "char",
            0x04 => "sbyte",
            0x05 => "byte",
            0x06 => "short",
            0x07 => "ushort",
            0x08 => "int", // int32 argument
            0x09 => "uint",
            0x0A => "long",
            0x0B => "ulong",
            0x0C => "float",
            0x0D => "double",
            0x0E => "string",
             0x11 => MethodSignatureCoder.ResolveM3ArgTypeName(md, ref sig),
             0x12 => MethodSignatureCoder.ResolveM3ArgTypeName(md, ref sig),
            0x1C => "object",
            0x1D => ReadM3ArrayArg(md, ref sig),
            0x14 => ReadM3MultidimArg(md, ref sig),
            0x15 => ReadM3GenericArgNested(md, ref sig),
            // B2/B5 family (boxunbox/generics; MyList<T> definition
            // bodies): an OPEN TypeSpec arg (VAR 0x13 + index) denotes
            // the enclosing closed clone's T -- the R2b P2
            // InstantiationSuffixHint mechanism (the nested arm above is
            // the precedent; the 2031-2039 comment documents this arm as
            // intended). Outside a body pass the hint is null and the
            // historical "int" encoding holds.
            0x13 => ReadM3VarArg(ref sig),
            var other => throw new NotSupportedException($"generic argument byte 0x{other:X2} in M3"),
        };
    }

    // VAR (0x13) generic-argument consumption: the index byte follows.
    private static string ReadM3VarArg(ref BlobReader sig)
    {
        // GN-13 fix4: per-argument resolution when the clone carries a
        // per-argument array (arity>=2); legacy whole-suffix otherwise.
        var i = sig.ReadCompressedInteger();
        return InstantiationVarSuffix(i) ?? InstantiationSuffixHint ?? "int";
    }

    // G1 (C1): an SZARRAY (0x1D) generic argument -- element-aware
    // "[<elementSuffix>]" token (the MethodRefResolver mirror of the four-place
    // ReadM3ArrayArg rule; MethodBodyReader.SimpleGenericArgSuffix is the
    // local-kind naming authority). Simple element shapes (primitives / string
    // / object / user class / user struct) decode through the shared arg table.
    // GN-10 (ii): a COMPLEX element that is itself an ARRAY (SZARRAY 0x1D /
    // multidim 0x14) is decoded RECURSIVELY so the token matches
    // MethodBodyReader.ArrayGenericArgSuffix ("int[][]" -> "[[int]]",
    // "int[][,]" -> "[[int2]]"); a nested GenericInst (0x15) / VAR (0x13)
    // element keeps the historical "array" token (the local-kind scan's own
    // 0x15 special case agrees).
    private static string ReadM3ArrayArg(MetadataReader md, ref BlobReader sig)
    {
        var elem = MethodSignatureCoder.SkipCustomModifiers(ref sig, sig.ReadByte());
        var elemSuffix = elem switch
        {
            0x02 => "bool",
            0x03 => "char",
            0x04 => "sbyte",
            0x05 => "byte",
            0x06 => "short",
            0x07 => "ushort",
            0x08 => "int",
            0x09 => "uint",
            0x0A => "long",
            0x0B => "ulong",
            0x0C => "float",
            0x0D => "double",
            0x0E => "string",
            0x1C => "object",
            0x11 or 0x12 => MethodSignatureCoder.ResolveM3ArgTypeName(md, ref sig),
            _ => null,
        };
        if (elemSuffix != null) return "[" + elemSuffix + "]";
        // Complex element: consume the payload so the next arg stays aligned.
        switch (elem)
        {
            case 0x1D: return "[" + ReadM3ArrayArg(md, ref sig) + "]";
            case 0x14: return "[" + ReadM3MultidimArg(md, ref sig) + "]";
            case 0x15: _ = ReadM3GenericArgNested(md, ref sig); return "array";
            case 0x13: _ = ReadM3VarArg(ref sig); return "array";
            default:
                throw new NotSupportedException($"generic argument byte 0x{elem:X2} in M3 (SZARRAY element)");
        }
    }

    // G1 (C1): a multidim ARRAY (0x14) generic argument -- element- AND
    // rank-aware "[<elementSuffix><rank>]" token (the MethodRefResolver mirror
    // of the four-place rule; the SZARRAY sibling above is the precedent). The
    // blob is ELEMENT_TYPE_ARRAY: <element type> <rank:compressed> <numSizes:
    // compressed> [sizes...] <numLoBounds:compressed> [lobounds...].
    // GN-10 (ii): a COMPLEX element that is itself an ARRAY (0x1D/0x14) is
    // decoded recursively so the token matches MethodBodyReader.
    // MultidimArrayArgSuffix ("int[,][,]" -> "[[int2]2]", "int[,][]" ->
    // "[[int]2]").
    private static string ReadM3MultidimArg(MetadataReader md, ref BlobReader sig)
    {
        var elem = MethodSignatureCoder.SkipCustomModifiers(ref sig, sig.ReadByte());
        var elemSuffix = elem switch
        {
            0x02 => "bool",
            0x03 => "char",
            0x04 => "sbyte",
            0x05 => "byte",
            0x06 => "short",
            0x07 => "ushort",
            0x08 => "int",
            0x09 => "uint",
            0x0A => "long",
            0x0B => "ulong",
            0x0C => "float",
            0x0D => "double",
            0x0E => "string",
            0x1C => "object",
            0x11 or 0x12 => MethodSignatureCoder.ResolveM3ArgTypeName(md, ref sig),
            // Complex element (nested generic / SZARRAY element / multidim
            // element / VAR): consume the payload so the next arg stays aligned.
            var ce => ConsumeComplexM3ArgPayload(md, ref sig, ce),
        };
        var rank = sig.ReadCompressedInteger();
        var numSizes = sig.ReadCompressedInteger();
        for (var i = 0; i < numSizes; i++) _ = sig.ReadCompressedInteger();
        var numLoBounds = sig.ReadCompressedInteger();
        for (var i = 0; i < numLoBounds; i++) _ = sig.ReadCompressedInteger();
        return "[" + elemSuffix + rank + "]";
    }

    private static string ConsumeComplexM3ArgPayload(MetadataReader md, ref BlobReader sig, byte elem)
    {
        switch (elem)
        {
            // GN-10 (ii): an ARRAY element (SZARRAY/multidim) decodes
            // recursively to the element-aware token; nested GenericInst / VAR
            // keep the shared fallback token.
            case 0x1D: return ReadM3ArrayArg(md, ref sig);
            case 0x14: return ReadM3MultidimArg(md, ref sig);
            case 0x15: _ = ReadM3GenericArgNested(md, ref sig); return "array";
            case 0x13: _ = ReadM3VarArg(ref sig); return "int";
            default:
                throw new NotSupportedException($"generic argument byte 0x{elem:X2} in M3 (multidim ARRAY element)");
        }
    }

    // A generic-argument that is ITSELF a generic instantiation
    // (ELEMENT_TYPE_GENERICINST 0x15 -- e.g. IEnumerable`1<KeyValuePair`2
    // <string,int>>). The nested GenericInst encoding follows the same shape
    // as the outer one (defCLASS/VALUETYPE marker + TypeHandle + argCount +
    // args); encode it recursively so the outer instance name carries the
    // fully nested suffix, mirroring MetadataLoader.ReadTypeName 0x15.
    private static string ReadM3GenericArgNested(MetadataReader md, ref BlobReader sig)
    {
        _ = sig.ReadByte(); // CLASS(0x12)/VALUETYPE(0x11) marker
        EntityHandle nestedDef = sig.ReadTypeHandle();
        string nestedName = nestedDef.Kind switch
        {
            HandleKind.TypeReference => md.GetFullName((TypeReferenceHandle)nestedDef),
            HandleKind.TypeDefinition => md.GetFullName((TypeDefinitionHandle)nestedDef),
            HandleKind.TypeSpecification => GenericInstantiationName(md, (TypeSpecificationHandle)nestedDef),
            _ => throw new NotSupportedException($"nested generic definition kind {nestedDef.Kind} in M3"),
        };
        var nestedCount = sig.ReadCompressedInteger();
        var nestedArgs = new string[nestedCount];
        for (var j = 0; j < nestedCount; ++j)
        {
            var b = MethodSignatureCoder.SkipCustomModifiers(ref sig, sig.ReadByte());
            nestedArgs[j] = b switch
            {
                0x02 => "bool",
                0x03 => "char",
                0x04 => "sbyte",
                0x05 => "byte",
                0x06 => "short",
                0x07 => "ushort",
                0x08 => "int",
                0x09 => "uint",
                0x0A => "long",
                0x0B => "ulong",
                0x0C => "float",
                0x0D => "double",
                0x0E => "string",
                 0x11 => MethodSignatureCoder.ResolveM3ArgTypeName(md, ref sig),
                 0x12 => MethodSignatureCoder.ResolveM3ArgTypeName(md, ref sig),
                 // GN-12 diagnostic: a nested VAR (0x13) / MVAR (0x1E) -- the
                 // compressed parameter index MUST be consumed (the sibling
                 // StackFold/CodeGenerator ReadM3NestedGeneric go through
                 // ReadM3Arg which consumes it) or every later nested byte
                 // misaligns. Name mirrors StackFold.ReadM3Arg's 0x13 arm.
                 0x13 or 0x1E => ReadNestedVarArgName(ref sig),
                 0x1C => "object",
                 0x1D => ReadM3ArrayArg(md, ref sig),
                 0x14 => ReadM3MultidimArg(md, ref sig),
                 0x15 => ReadM3GenericArgNested(md, ref sig),
                var other => throw new NotSupportedException($"nested generic argument byte 0x{other:X2} in M3"),
            };
        }
        return nestedName + "_" + string.Join("_", nestedArgs);
    }

    // GN-12 diagnostic: consume a nested VAR (0x13) / MVAR (0x1E) compressed
    // parameter index and return the enclosing clone's closed suffix name.
    // GN-13 fix4: for an arity>=2 clone resolve the index through the
    // per-argument array (the 0x1E MVAR shape does not occur in a TypeSpec).
    private static string ReadNestedVarArgName(ref BlobReader sig)
    {
        var i = sig.ReadCompressedInteger();
        return InstantiationVarSuffix(i) ?? InstantiationSuffixHint ?? "int";
    }

    // Same rule set as TypeEmitter.Sanitize EXCEPT the V_ prefix strip (this
    // copy has never stripped it, and changing that would rename existing
    // symbols). The whitelist tail step IS shared: a metadata name carrying
    // any character outside [A-Za-z0-9_] (e.g. the '|' of a local function's
    // "<Add>g__Local|1_0") must never reach a C++ identifier.
    private static string Sanitize(string s)
        => TypeEmitter.SanitizeIdentChars(string.Join("_", s.Split('.', '+', '`', '<', '>', ',', '[', ']')));

    // Dotted reference-element rule (A5/B1/B6 myIList/baudit2/
    // ilistException; A1 Task<Point>): the suffix after the LAST "`1_" of a
    // generic instantiation name. A dotted full name with no arity marker
    // (e.g. "System.Exception", "Cases.Baudit2+P") names a
    // namespace-qualified type and rides the family reference domain (the
    // Queue queueDottedAlloc precedent). BCL value-type full names and
    // nested generic instantiations (backtick) are excluded and stay LOUD.
    // Returns the element suffix, or null when the rule does not apply.
    // Residual hazard: user STRUCTS also match (the 0x11/0x12 marker is
    // dropped by the M3 full-name encoding); they fail loudly at g++ with
    // a C++ type mismatch -- the same visibility as today's
    // transpile-LOUD. The pool carries no List/Task<user-struct> case
    // (verified 2026-09-19).
    internal static string? DottedRefArg(string? instTag) =>
        DottedSuffix(instTag) is string s && !IsKnownValueTypeName(s) ? s : null;

    // Raw dotted suffix (dot, no backtick) after the last "`1_", or null.
    internal static string? DottedSuffix(string? instTag)
    {
        if (instTag == null) return null;
        var li = instTag.LastIndexOf("`1_", StringComparison.Ordinal);
        if (li < 0) return null;
        var suffix = instTag[(li + 3)..];
        if (!suffix.Contains('.') || suffix.Contains('`')) return null;
        return suffix;
    }

    // Closed BCL struct full names: must never ride a reference domain
    // (no per-type box domain exists). User structs are NOT listed (open
    // set -- the documented residual hazard above).
    internal static bool IsKnownValueTypeName(string suffix) => suffix switch
    {
        "System.DateTime" => true,
        "System.Guid" => true,
        "System.Decimal" => true,
        "System.TimeSpan" => true,
        "System.DateTimeOffset" => true,
        "System.IntPtr" => true,
        "System.UIntPtr" => true,
        _ => false,
    };
}


