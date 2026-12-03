namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.Guid -- System.Guid icall mappings (src/runtime/include/internal/guid.h).
// Owners: System.Guid
//
// VALUE-TYPE MODEL: a Guid is a 16-byte value; the runtime icalls take RAW
// POINTERS to those 16 bytes (const uint8_t* -- the array parameter decays
// to a pointer) and new_guid/parse WRITE through the pointer. The receiver
// (an ldloca ADDRESS of the value slot) and Guid arguments carry the "g"
// cast code -- the emitter renders it as `(uint8_t*)(...)` (the slot is
// `uint8_t loc[16]`, so the pointer-to-array address does NOT decay). The
// parse input string gets the "s" cast (Il2CppString* -- the IR carries it
// as Il2CppObject*).
//
// WHY "g" AND NOT "" (interlockedcase regression, 2026-08-05): "" is the
// RAW-PASSTHROUGH code -- Interlocked's int32_t*/int64_t* location params,
// value-type ctor Point* receivers etc. pass their addresses through
// UNCAST. Commit b59c6d9 blanket-cast every ""-cast LocAddrExpr arg to
// (uint8_t*) because Guid's ldloca addresses need it, and broke every other
// address-taking domain (interlockedcase/valuetypes both regressed in the
// matrix4 cmake_build stage). The emitter no longer blanket-casts: the
// Guid byte-slot cast is carried explicitly by this "g" code.
//
// SLOT MODEL (wired): a Guid value slot is the 16-byte
// il2cpp::Il2CppGuid VALUE struct (guid.h) -- the same type the method
// signature and fields name. NewGuid/Parse/ctor write through the slot
// ADDRESS (the "g" cast renders `(uint8_t*)`), so a "guid"-kind call
// reaching an expression position rejects LOUDLY (the CodeGenerator guard).
//
// The full net48 surface is wired: NewGuid / Parse / TryParse / the
// byte[] + string + 11-component ctors / ToString(format) /
// ToString(format, provider) / ToByteArray() / Equals(Guid) /
// CompareTo(Guid) / op_Equality / op_Inequality / GetHashCode. The
// boxed-value members
// (Equals(object) / CompareTo(object)) route through the value-vs-object
// helpers il2cpp_guid_equals_object / il2cpp_guid_compare_object (the
// System_Guid_class box exists -- metadata.cpp + icall_box_guid).
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapGuid(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (name)
        {
            // static Guid NewGuid(): the icall writes the 16 fresh bytes
            // into the result slot; "guid" is the value-type result marker.
            case "NewGuid":
                return I("il2cpp::il2cpp_guid_new_guid", 0, true, false, false, null, "guid");
            // instance string ToString(): the receiver address is the
            // icall's const uint8_t[16] input ("g" = byte-pointer cast).
            case "ToString":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_guid_to_string", 0, true, true, true, new[] { "g" });
                // ToString(string format): the full family (N/D/B/P/X,
                // case-insensitive, FormatException otherwise) lives in
                // il2cpp_guid_to_string_format -- the format crosses as a
                // managed string ("s" cast), null behaves as "D".
                if (ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::il2cpp_guid_to_string_format", 1, true, true, true, new[] { "g", "s" });
                // net48 Guid.ToString(string format, IFormatProvider provider):
                // the provider is dropped at emission (the runtime format
                // family is invariant-culture only -- the DateTime/
                // ParseExact provider-drop precedent).
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x12)
                    return I("il2cpp::il2cpp_guid_to_string_format", 2, true, true, true, new[] { "g", "s", "drop" });
                throw new NotSupportedException(
                    $"LOUD whitelist (net48 has no such overload): Guid.ToString arity {ps.Length} -- net48 has only ToString(), " +
                    "ToString(string) and ToString(string, IFormatProvider) " +
                    "[Reference Source guid.cs:1156,1194]");
            // static Guid Parse(string): the runtime STRICT parse wrapper
            // (il2cpp_guid_parse_strict) throws ArgumentNullException on a
            // null string and FormatException on any other invalid input --
            // net48 Parse semantics recovered on top of the TryParse-shaped
            // core. The result carries the "guid" value-type marker, exactly
            // like NewGuid.
            case "Parse":
                if (ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::il2cpp_guid_parse_strict", 1, true, false, false, new[] { "s" }, "guid");
                return null;
            // static bool TryParse(string, out Guid): the out param is the
            // BYREF (0x10) ldloca address of the result slot -- exactly the
            // icall's output buffer (uint8_t bytes[16]). ps[1] carries the
            // BYREF ELEMENT byte (0x11 VALUETYPE -- ReadParamByte surfaces
            // the element, not the 0x10 marker).
            case "TryParse":
                return ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x11
                    ? I("il2cpp::il2cpp_guid_parse", 2, true, false, false, new[] { "s", "g" })
                    : null;
            // static Guid ParseExact(string input, string format) -> Guid
            // (轮 111). The runtime core validates the single-character
            // format (D/N/B/P/X, case-insensitive) against the input's exact
            // shape; the X form removes every whitespace code unit first
            // (net48 probe). Failure throws FormatException / ANE; the result
            // carries the "guid" value-type marker.
            case "ParseExact":
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x0E)
                    return I("il2cpp::il2cpp_guid_parse_exact_strict", 2, true, false, false,
                        new[] { "s", "s" }, "guid");
                throw new NotSupportedException(
                    $"LOUD whitelist (net48 has no such overload): Guid.ParseExact arity {ps.Length} -- net48 has only " +
                    "ParseExact(string, string) [Reference Source guid.cs:1207]");
            // static bool TryParseExact(string input, string format, out Guid)
            // (轮 111). The out slot is the managed local's ADDRESS (the ""
            // passthrough, the TryParse out-slot precedent); a failure returns
            // false and leaves the slot untouched (verify-then-mutate).
            case "TryParseExact":
                if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x0E && ps[2] == 0x11)
                    return I("il2cpp::il2cpp_guid_try_parse_exact", 3, true, false, false,
                        new[] { "s", "s", "g" });
                throw new NotSupportedException(
                    $"LOUD whitelist (net48 has no such overload): Guid.TryParseExact arity {ps.Length} -- net48 has only " +
                    "TryParseExact(string, string, out Guid) [Reference Source guid.cs:1431]");
            // static bool op_Equality(Guid, Guid): the C# == operator. Both
            // Guid operands carry the "g" cast like the Equals receiver
            // (each is the address expression of a 16-byte value slot --
            // exactly the icall's const uint8_t* pair).
            case "op_Equality":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::il2cpp_guid_equals", 2, true, false, false, new[] { "g", "g" });
                return null;
            // static bool op_Inequality(Guid, Guid): no inequality icall on
            // the guid.h surface, so the mapping emits the equality icall
            // under a C++ logical-NOT -- "!f(a, b)" parses as "!(f(a, b))"
            // (call binds tighter than unary !), exactly the net48 !=
            // contract over the byte-wise equals. The "!" prefix is safe for
            // the same reason as String.op_Inequality: the fold's
            // il2cpp:: classification gates only inspect CALLVIRT receivers,
            // and op_* are always static calls.
            case "op_Inequality":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("!il2cpp::il2cpp_guid_equals", 2, true, false, false, new[] { "g", "g" });
                return null;
            // Guid.ToByteArray() (net48): the 16-byte .NET storage image as a
            // FRESH managed byte[16] (a new array per call -- mutating one
            // return value never corrupts the Guid slot). The receiver is the
            // Guid value slot ("g" byte-slot cast); the result is a managed
            // byte[] ref -- exactly the IPAddress.GetAddressBytes shape
            // (MethodMap.Net.cs, ipaddr.h
            // il2cpp_ipaddress_get_address_bytes). Without this arm the call
            // fell through to the generated-name fallback
            // (System_Guid_ToByteArray_<sig>, never declared -- the
            // guid-tobytes RED).
            case "ToByteArray":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_guid_to_byte_array", 0, true, true, true,
                        new[] { "g" }, returnTypeName: "System.Byte[]");
                return null;
            case "Equals":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::il2cpp_guid_equals", 1, true, false, true, new[] { "g", "g" });
                // boxwire: net48 Guid.Equals(object) (guid.cs:930) -- the value
                // slot against a boxed Guid (the System_Guid_class box exists).
                // null -> false, a non-Guid object -> false, a Guid box ->
                // 16-byte equality.
                if (ps.Length == 1 && ps[0] == 0x1C)
                    return I("il2cpp::il2cpp_guid_equals_object", 1, true, false, true, new[] { "g", "" });
                return null;
            // boxwire (nullable GN-2 follow-up): Guid.GetHashCode -- the value
            // hash icall (guid.h il2cpp_guid_get_hash_code, the ORACLE-probed
            // net48 fold). Without this arm the call fell through to
            // Object::GetHashCode's default and passed the VALUE ADDRESS as an
            // Il2CppObject* (probe: `g.GetHashCode()` emitted
            // icall_object_get_hash_code((&loc2)) -> a garbage/address hash).
            case "GetHashCode":
                return I("il2cpp::il2cpp_guid_get_hash_code", 0, true, false, true, new[] { "g" });
            case "CompareTo":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::il2cpp_guid_compare", 1, true, false, true, new[] { "g", "g" });
                // boxwire: net48 Guid.CompareTo(object) (guid.cs:1001) -- the
                // value slot against a boxed Guid. null -> 1, a non-Guid
                // object throws ArgumentException, a Guid box -> the
                // field-wise compare.
                if (ps.Length == 1 && ps[0] == 0x1C)
                    return I("il2cpp::il2cpp_guid_compare_object", 1, true, false, true, new[] { "g", "" });
                return null;
            case ".ctor":
                if (ps.Length == 1 && ps[0] == 0x1D)
                    // Guid(byte[] b) -- the net48 from-bytes ctor. The runtime
                    // kernel il2cpp_guid_ctor_bytes validates the input (null ->
                    // ArgumentNullException, length != 16 -> ArgumentException)
                    // and copies the 16 bytes into the value slot.
                    return I("il2cpp::il2cpp_guid_ctor_bytes", 1, false, false, true, new[] { "g", "a" });
                // LOUD P0-02/03: new Guid(string) is GUID.Parse semantics
                // (ArgumentNullException on null, FormatException on invalid).
                // The wrapper places the 16-byte output slot first to match the
                // transpiler's in-place vctor call shape (slot, string).
                // rv=false: the wrapper is `void il2cpp_guid_ctor_string(
                // uint8_t[16], Il2CppString*)` (guid.h) -- a VOID output-slot
                // writer, exactly the ctor_bytes ABI. rv=true used to push a
                // stray fold value onto the shadow stack for the Roslyn
                // `ldloca; ldstr; call .ctor(string)` shape (pop2/push0 in IL),
                // so every later join died with "fall-through stack height 1
                // != join slots 2" (guid-ctor-string / b5-gaps 13).
                if (ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::il2cpp_guid_ctor_string", 1, false, false, true, new[] { "g", "s" });
                // net48 Guid(int a, short b, short c, byte d..k) (guid.cs:115)
                // and Guid(uint a, ushort b, ushort c, byte d..k) (guid.cs:72)
                // -- the 11-component ctors. The runtime kernel
                // il2cpp_guid_ctor_components writes the 16-byte value slot;
                // the emitter's vctor_ path addresses the slot through
                // GuidValueBytePtr (the il2cpp_guid_ctor* precedent) and passes
                // the 11 component values straight through (the kernel takes
                // int32_t for every field, masking each to a byte).
                if (ps.Length == 11 && ps[3] == 0x05 && ps[4] == 0x05 && ps[5] == 0x05
                    && ps[6] == 0x05 && ps[7] == 0x05 && ps[8] == 0x05 && ps[9] == 0x05
                    && ps[10] == 0x05
                    && ((ps[0] == 0x08 && ps[1] == 0x06 && ps[2] == 0x06)
                        || (ps[0] == 0x09 && ps[1] == 0x07 && ps[2] == 0x07)))
                    return I("il2cpp::il2cpp_guid_ctor_components", 11, false, false, true,
                        new[] { "g", "i", "i", "i", "i", "i", "i", "i", "i", "i", "i", "i" });
                // net48 Guid(int a, short b, short c, byte[] d) (guid.cs:115)
                // -- the 4-argument component ctor (轮 111). 'd' must hold
                // EXACTLY 8 bytes (null -> ArgumentNullException "d", other
                // lengths -> ArgumentException). Distinct from the 11-argument
                // form above (ps.Length 4 vs 11) and from the byte[16] ctor
                // (ps[3] 0x05 vs 0x1D).
                if (ps.Length == 4 && ps[0] == 0x08 && ps[1] == 0x06 && ps[2] == 0x06 && ps[3] == 0x1D)
                    return I("il2cpp::il2cpp_guid_ctor_components8", 4, false, false, true,
                        new[] { "g", "i", "i", "i", "a" });
                return null;
            default: return null;
        }
    }
}
