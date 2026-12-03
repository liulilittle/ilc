namespace Il2Cpp.Transpiler.Emit;

using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

//------------------------------------------------------------------------------
// MethodMap.Exception -- System.Exception -- the callvirt surface inherited
// from System.Object (GetType) and the get_Message carrier read.
// Owners: System.Exception
//
// MESSAGE CARRIER (excext, 2026-08-07): the M3 exception transport
// (il2cpp_exception.h) DOES carry the message -- DotNetException holds
// { m_typeName, m_message } with message_text() accessor. A catch-variable
// receiver (the fold tracks the catch entry as "System.Type") therefore maps
// get_Message to the carrier read: the generated catch parameter __il2cpp_ex
// is in scope wherever the catch variable is, so the mapping emits
//   il2cpp::il2cpp_string_intern_literal(__il2cpp_ex.message_text())
// with the receiver DROPPED (the same intern-literal expression the
// ExceptionEntryExpr emission uses for the type name; the nested call is
// expressed in the CppName -- the op_Inequality prefix precedent). A NON-catch
// receiver (a plain `new Exception(...)` object -- the BCL exception ctor is
// a no-op carrier in M3) has no reachable message -> LOUD.
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    //--------------------------------------------------------------------------
    // excmsg: the Argument*Exception ctor SHAPE table (net48, verified against
    // the reference runtime -- see the notes in StackFold/EmitThrowCall).
    //
    // The overloads share parameter-type BYTES (string vs Exception), so the
    // decoded ParamTypes text is the only reliable discriminator:
    //   ArgumentException                (msg) | (msg,inner) | (msg,param) | (msg,param,inner)
    //   ArgumentNullException            (param) | (msg,inner) | (param,msg)     [1 string = PARAM]
    //   ArgumentOutOfRangeException      (param) | (msg,inner) | (param,msg) | (param,actual,msg)
    // A 2-arg (string, Exception) form is ALWAYS (message, innerException) --
    // net48 has no (paramName, Exception) ctor, so ParamName stays null.
    //
    // Returns the IL argument index of each semantic slot (-1 = "no argument":
    // the runtime then substitutes the default/generic text, or omits the line).
    // kind: 0 ArgumentException / 1 ArgumentNullException / 2 AOOR.
    //--------------------------------------------------------------------------
    public static bool IsArgExceptionType(string typeName) =>
        typeName is "System.ArgumentException" or "System.ArgumentNullException"
            or "System.ArgumentOutOfRangeException";

    // Any receiver whose managed type is a System.Exception subclass -- these
    // are the CONSTRUCTED-instance shapes backed by the runtime side table
    // (message / paramName / inner keyed by object pointer).
    //
    // The test is structural, not a name list. A list of the modelled types
    // rejected every OTHER exception -- `new InvalidOperationException("boom")
    // .Message` was a LOUD compile-time gap even though the runtime has carried
    // such messages all along (the side table is keyed by object identity, so
    // the concrete type never mattered). Any System.*Exception now resolves;
    // an unrelated type whose name merely ends in "Exception" cannot appear
    // under the System namespace.
    public static bool IsExceptionReceiverType(string? typeName) =>
        typeName != null
        && (typeName == "System.Exception"
            || (typeName.StartsWith("System.", StringComparison.Ordinal)
                && typeName.EndsWith("Exception", StringComparison.Ordinal)));

    public static int ArgExceptionKind(string typeName) => typeName switch
    {
        "System.ArgumentNullException" => 1,
        "System.ArgumentOutOfRangeException" => 2,
        _ => 0,
    };

    // 'paramTypes' is the MethodSignatureCoder encoding ("r:System.String,...").
    public static bool TryArgExceptionCtorShape(string typeName, string? paramTypes,
        out int kind, out int messageArg, out int paramArg, out int innerArg, out int actualArg, out bool hasText)
    {
        kind = ArgExceptionKind(typeName);
        messageArg = -1; paramArg = -1; innerArg = -1; actualArg = -1; hasText = false;
        if (!IsArgExceptionType(typeName)) return false;
        var ps = string.IsNullOrEmpty(paramTypes) ? Array.Empty<string>() : paramTypes.Split(',');
        bool IsStr(int i) => i < ps.Length && ps[i] == "r:System.String";
        bool IsEx(int i) => i < ps.Length && ps[i] == "r:System.Exception";
        bool IsObj(int i) => i < ps.Length && (ps[i] == "r:System.Object" || ps[i].StartsWith("r:", StringComparison.Ordinal));
        switch (ps.Length)
        {
            case 0:
                return true;
            case 1 when IsStr(0):
                // ArgumentException / ArgumentNullException / AOOR single string:
                // ArgumentException treats it as the MESSAGE; the other two as the
                // PARAMETER NAME (their 1-arg ctor is (paramName)).
                if (kind == 0) { messageArg = 0; hasText = true; }
                else { paramArg = 0; }
                return true;
            case 2 when IsStr(0) && IsEx(1):
                messageArg = 0; innerArg = 1; hasText = true;
                return true;
            case 2 when kind == 0 && IsStr(0) && IsStr(1):
                messageArg = 0; paramArg = 1; hasText = true;
                return true;
            case 2 when kind != 0 && IsStr(0) && IsStr(1):
                paramArg = 0; messageArg = 1; hasText = true;
                return true;
            case 3 when kind == 0 && IsStr(0) && IsStr(1) && IsEx(2):
                messageArg = 0; paramArg = 1; innerArg = 2; hasText = true;
                return true;
            case 3 when kind == 2 && IsStr(0) && IsObj(1) && IsStr(2):
                paramArg = 0; actualArg = 1; messageArg = 2; hasText = true;
                return true;
            case 4 when kind == 2 && IsStr(0) && IsObj(1) && IsStr(2) && IsEx(3):
                paramArg = 0; actualArg = 1; messageArg = 2; innerArg = 3; hasText = true;
                return true;
            default:
                return false;
        }
    }

    // 轮 205: the CultureNotFoundException ctor shapes (net48 mscorlib).
    // 'paramTypes' is the decoded MethodSignatureCoder text ("r:System.String,...").
    // Returns the IL argument index of each semantic slot (-1 = "no argument"),
    // with the SAME slot convention as TryArgExceptionCtorShape:
    //   message | paramName | inner.
    //
    // The shared (string) / (string, Exception) shapes are handled by the arms
    // above; this table covers the five culture-specific overloads:
    //   (paramName, invalidCultureName)                 -> param=0
    //   (message, id, inner)                            -> msg=0, inner=2
    //   (paramName, id, message)                        -> param=0, msg=2
    //   (message, name, inner)                          -> msg=0, inner=2
    //   (message, id, message)   [same ps as (p,id,m)]  -> msg=0
    // The (paramName, id, message) and (message, id, message) forms share the
    // raw bytes AND the decoded text; netcore's type declares only the latter,
    // so the shape is interpreted as (message, id, message) -- the first string
    // rides the message slot (documented).
    public static bool TryCultureNotFoundCtorShape(string? paramTypes,
        out int messageArg, out int paramArg, out int innerArg)
    {
        messageArg = -1; paramArg = -1; innerArg = -1;
        var ps = string.IsNullOrEmpty(paramTypes) ? Array.Empty<string>() : paramTypes.Split(',');
        if (ps.Length < 2 || ps[0] != "r:System.String") return false;
        switch (ps.Length)
        {
            case 2 when ps[1] == "r:System.String":
                paramArg = 0;              // (paramName, invalidCultureName)
                return true;
            case 3:
                // (message, id, inner) / (message, name, inner): the message is
                // slot 0 and the inner slot 2; the middle operand (int id or
                // string name) is dropped.
                if (ps[2] == "r:System.Exception")
                {
                    messageArg = 0; innerArg = 2;
                    return true;
                }
                // (paramName, id, message) / (message, id, message) /
                // (message, name, message): ps[1] is the int32 identifier or a
                // string. netcore declares (message, id, message), so the FIRST
                // string rides the message slot and the trailing one ParamName.
                if (ps[1] == "i"
                    || (ps[1] == "r:System.String" && ps[2] == "r:System.String"))
                {
                    messageArg = 0; paramArg = 2;
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    // 轮 206: the (string message, string second[, Exception inner]) ctor family.
    //
    // net48 declares this shape on eleven exception owners whose second operand is
    // a NAME the modelled instance does not carry (FileNotFoundException/
    // FileLoadException/BadImageFormatException's fileName; MissingField/Member/
    // MethodException's className/memberName; ObjectDisposedException's objectName;
    // DuplicateWaitObjectException's parameterName; CryptographicException's
    // format-insert; CryptographicUnexpectedOperationException; and
    // MissingSatelliteAssemblyException's cultureName). Every one calls
    // base(message) or base(message ?? default) and stores the second string in a
    // private field (see reference/netcore .../System.Private.CoreLib), so the
    // MESSAGE + INNER chain + the type's default _HResult are all that survives
    // here. The second string is a DECLARED deviation (no field on the instance).
    //
    // 'paramTypes' is the decoded MethodSignatureCoder text ("r:System.String,...").
    // Returns the IL argument index of each semantic slot (-1 = "no argument"),
    // SAME slot convention as TryCultureNotFoundCtorShape:
    //   message | second | inner.
    public static bool TryExceptionSecondArgCtorShape(string owner, string? paramTypes,
        out int messageArg, out int secondArg, out int innerArg)
    {
        messageArg = -1; secondArg = -1; innerArg = -1;
        if (!IsExceptionReceiverType(owner)) return false;
        var ps = string.IsNullOrEmpty(paramTypes) ? Array.Empty<string>() : paramTypes.Split(',');
        switch (ps.Length)
        {
            case 2 when ps[0] == "r:System.String" && ps[1] == "r:System.String":
                messageArg = 0; secondArg = 1;
                return true;
            case 3 when ps[0] == "r:System.String" && ps[1] == "r:System.String"
                && ps[2] == "r:System.Exception":
                messageArg = 0; secondArg = 1; innerArg = 2;
                return true;
            default:
                return false;
        }
    }

    // 轮 207: the HResult ctor family (errorCode overrides the instance _HResult).
    //
    // net48 declares an (int errorCode) or (string message, int errorCode) ctor on
    // these owners; every one stores base(message ?? default) and assigns
    // _HResult = errorCode (IOException/InvalidCastException/COMException/
    // ExternalException take (message, hresult); CryptographicException and
    // XmlSyntaxException take (errorCode[, resId])). The second string of
    // XmlSyntaxException has no field here -- a DECLARED deviation.
    //
    // 'paramTypes' is the decoded MethodSignatureCoder text ("r:System.String,i").
    // Returns the IL argument index of each semantic slot (-1 = "no argument"):
    //   message | hresult.
    public static bool TryExceptionHResultCtorShape(string owner, string? paramTypes,
        out int messageArg, out int hresultArg)
    {
        messageArg = -1; hresultArg = -1;
        if (!IsExceptionReceiverType(owner)) return false;
        var ps = string.IsNullOrEmpty(paramTypes) ? Array.Empty<string>() : paramTypes.Split(',');
        switch (ps.Length)
        {
            case 1 when ps[0] == "i":
                hresultArg = 0;
                return true;
            case 2 when ps[0] == "r:System.String" && ps[1] == "i":
                messageArg = 0; hresultArg = 1;
                return true;
            case 2 when ps[0] == "i" && ps[1] == "r:System.String":
                // XmlSyntaxException(errorCode, resId): the resId is dropped.
                hresultArg = 0;
                return true;
            default:
                return false;
        }
    }

    // 轮 208: the "extra operand" ctor family -- a message (and sometimes an
    // inner exception) plus one operand this runtime models no field for.
    //
    // net48 declares these shapes on nine owners (reference/netcore
    // .../System.Private.CoreLib):
    //   NotFiniteNumberException      (double) / (string,double)
    //                                / (string,double,Exception)
    //   OperationCanceledException    (CancellationToken) / (string,CT)
    //                                / (string,Exception,CT)
    //   AbandonedMutexException       (int,WaitHandle) / (string,int,WaitHandle)
    //                                / (string,Exception,int,WaitHandle)
    //   ReflectionTypeLoadException   (Type[],Exception[]) / (Type[],Exception[],string)
    //   TargetInvocationException     (Exception)          [inner; default message]
    //   TaskSchedulerException        (Exception)          [inner; default message]
    //   DecoderFallbackException      (string,byte[],int)
    //   HostProtectionException       (string,HostProtectionResource,HostProtectionResource)
    //
    // Every one stores base(message ?? default[, inner]) and keeps the extra
    // operand in a private field (_offendingNumber / CancellationToken /
    // _mutex+_mutexIndex / Types+LoaderExceptions / BytesUnknown+Index /
    // DemandedResources+ProtectedResources). None of those fields exist on this
    // model's exception instance -- a DECLARED deviation (the same rule as the
    // second-arg name of 轮206). What IS preserved: Message, InnerException and
    // the type's default _HResult (LookupExceptionHResult via the owner literal,
    // which icall_exception_ctor_message_inner derives from the object's own
    // descriptor -- no literal needed here).
    //
    // The single-Exception forms (TargetInvocation/TaskScheduler) take the
    // INNER slot with NO message argument: net48 routes them to
    // base(SR.Arg_TargetInvocationException, inner), so get_Message answers the
    // type's default text. The (Type[],Exception[]) form's Exception[] is
    // LoaderExceptions (an ARRAY field), NOT the inner chain -- both arrays are
    // dropped; only the optional trailing string rides the message slot.
    //
    // 'paramTypes' is the decoded MethodSignatureCoder text. Returns the IL
    // argument index of each semantic slot (-1 = "no argument"):
    //   message | inner.
    public static bool TryExceptionExtraArgCtorShape(string owner, string? paramTypes,
        out int messageArg, out int innerArg)
    {
        messageArg = -1; innerArg = -1;
        var ps = string.IsNullOrEmpty(paramTypes) ? Array.Empty<string>() : paramTypes.Split(',');
        const string Str = "r:System.String";
        const string Ex = "r:System.Exception";
        // The operand shapes below are not unique across the exception family
        // (any System.*Exception whose name ends in "Exception" passes the
        // structural test), so each arm is gated on the owner that declares it.
        switch (owner)
        {
            case "System.NotFiniteNumberException":
                switch (ps.Length)
                {
                    case 1 when ps[0] == "d":
                        return true;
                    case 2 when ps[0] == Str && ps[1] == "d":
                        messageArg = 0;
                        return true;
                    case 3 when ps[0] == Str && ps[1] == "d" && ps[2] == Ex:
                        messageArg = 0; innerArg = 2;
                        return true;
                    default: return false;
                }
            case "System.OperationCanceledException":
                switch (ps.Length)
                {
                    case 1 when ps[0].StartsWith("V:", StringComparison.Ordinal):
                        return true;
                    case 2 when ps[0] == Str && ps[1].StartsWith("V:", StringComparison.Ordinal):
                        messageArg = 0;
                        return true;
                    case 3 when ps[0] == Str && ps[1] == Ex && ps[2].StartsWith("V:", StringComparison.Ordinal):
                        messageArg = 0; innerArg = 1;
                        return true;
                    default: return false;
                }
            case "System.Threading.AbandonedMutexException":
                switch (ps.Length)
                {
                    case 2 when ps[0] == "i" && ps[1] == "r:System.Threading.WaitHandle":
                        return true;
                    case 3 when ps[0] == Str && ps[1] == "i" && ps[2] == "r:System.Threading.WaitHandle":
                        messageArg = 0;
                        return true;
                    case 4 when ps[0] == Str && ps[1] == Ex && ps[2] == "i"
                        && ps[3] == "r:System.Threading.WaitHandle":
                        messageArg = 0; innerArg = 1;
                        return true;
                    default: return false;
                }
            case "System.Reflection.ReflectionTypeLoadException":
                switch (ps.Length)
                {
                    case 2 when ps[0] == "r:System.Type[]" && ps[1] == "r:System.Exception[]":
                        return true;
                    case 3 when ps[0] == "r:System.Type[]" && ps[1] == "r:System.Exception[]" && ps[2] == Str:
                        messageArg = 2;
                        return true;
                    default: return false;
                }
            // TargetInvocation(Exception inner) / TaskScheduler(Exception inner)
            case "System.Reflection.TargetInvocationException" or "System.Threading.Tasks.TaskSchedulerException":
                if (ps.Length == 1 && ps[0] == Ex)
                {
                    innerArg = 0;
                    return true;
                }
                return false;
            // TaskCanceledException(Task task): base(defaultMessage, task?.
            // CancellationToken ?? None). This model carries neither _canceledTask
            // nor the CT, so the operand rides no slot and Message is default.
            case "System.Threading.Tasks.TaskCanceledException":
                if (ps.Length == 1 && ps[0] == "r:System.Threading.Tasks.Task")
                {
                    return true;
                }
                return false;
            case "System.Text.DecoderFallbackException":
                // 'r:u1[]' -- the SZARRAY encoder keeps the primitive element code
                if (ps.Length == 3 && ps[0] == Str && ps[1] == "r:u1[]" && ps[2] == "i")
                {
                    messageArg = 0;
                    return true;
                }
                return false;
            case "System.Security.HostProtectionException":
                if (ps.Length == 3 && ps[0] == Str
                    && ps[1] == "V:System.Security.Permissions.HostProtectionResource"
                    && ps[2] == "V:System.Security.Permissions.HostProtectionResource")
                {
                    messageArg = 0;
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    // 轮 209: the collection-arg ctor family -- AggregateException's
    // IEnumerable<Exception>/Exception[] forms plus SecurityException(string,
    // Type, string).
    //
    // net48 (reference/netcore .../System.Private.CoreLib):
    //   AggregateException(IEnumerable<Exception>)   : this(default, inner ?? throw ANE)
    //   AggregateException(params Exception[])       : this(default, inner ?? throw ANE)
    //   AggregateException(string, IEnumerable<Exc>) : this(message, new List<>(...).ToArray(), false)
    //   AggregateException(string, params Exception[]): this(message, ..., true)
    //   private AggregateException(string message, Exception[] inner, bool clone)
    //       : base(message ?? defaultMessage, inner.Length > 0 ? inner[0] : null)
    //       { _innerExceptions = ... }
    //   SecurityException(string message, Type type, string state)
    //       : base(message ?? SR.Arg_SecurityException)   [PermissionType = type]
    //
    // This runtime carries NEITHER _innerExceptions nor the InnerExceptions
    // read-only view NOR PermissionType, and it cannot enumerate an arbitrary
    // IEnumerable on the side table -- a DECLARED deviation. Only Message
    // survives (the AggregateException forms with no message argument get the
    // type's default text; the inner chain is NOT modelled, so the base
    // `inner[0]` rule is dropped rather than guessed from an unenumerable
    // source). SecurityException(string,Type,string) keeps its message and
    // drops Type/state.
    //
    // 'paramTypes' is the decoded MethodSignatureCoder text. Returns the IL
    // argument index of the message slot (-1 = "no argument"); inner stays -1.
    public static bool TryExceptionCollectionArgCtorShape(string owner, string? paramTypes,
        out int messageArg, out int innerArg)
    {
        messageArg = -1; innerArg = -1;
        var ps = string.IsNullOrEmpty(paramTypes) ? Array.Empty<string>() : paramTypes.Split(',');
        const string Str = "r:System.String";
        // GENERICINST encodes as "r:{Def}<{args}>"; IEnumerable<Exception> is the
        // exact BCL declaration (IEnumerable`1<System.Exception>).
        const string EnumEx = "r:System.Collections.Generic.IEnumerable`1<r:System.Exception>";
        switch (owner)
        {
            case "System.AggregateException":
                switch (ps.Length)
                {
                    case 1 when ps[0] == "r:System.Exception[]" || ps[0] == EnumEx:
                        return true;
                    case 2 when ps[0] == Str && (ps[1] == "r:System.Exception[]" || ps[1] == EnumEx):
                        messageArg = 0;
                        return true;
                    default: return false;
                }
            case "System.Security.SecurityException":
                if (ps.Length == 3 && ps[0] == Str && ps[1] == "r:System.Type" && ps[2] == Str)
                {
                    messageArg = 0;
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    private static ResolvedMethod? TryMapException(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type, string? paramTypes)
    {
        switch (name)
        {
            case "GetType":
                // M5 wiring: GetType() on a catch-variable entry (tracked as
                // "System.Type" -- the entry IS the exception type-name
                // string) is an identity -- the fold pushes the receiver.
                if (receiverType == "System.Type")
                    return new ResolvedMethod(ResolvedMethod.IdentityMarker, 0, false, true, true, Array.Empty<bool>(), true);
                // excmsg: GetType() on a CONSTRUCTED exception instance -- the
                // runtime descriptor stamped at allocation answers the real
                // type name (net48 GetType().Name == the concrete class).
                // A hint-less first pass DEFERS (null) so the receiver-aware
                // re-resolve below selects this arm.
                if (receiverType != null)
                    return I("il2cpp::runtime::icall_object_get_type", 0, true, true, true,
                        returnTypeName: "System.Type");
                return null;
            case "get_Message":
                // The callvirt FIRST resolution (StackFold.cs:1365) has no
                // receiver hint -- defer (null) so the receiver-aware
                // re-resolve below dispatches the catch-variable shape.
                if (receiverType == null) return null;
                // The catch-variable CARRIER is the exception type-name string
                // (in scope with the DotNetException __il2cpp_ex).
                if (receiverType == "System.Type")
                    return I("il2cpp::il2cpp_string_intern_literal(__il2cpp_ex.message_text()",
                        0, true, true, true, new[] { "drop" }, returnTypeName: "System.String");
                // ilistException/excmsg: get_Message on a CONSTRUCTED exception
                // receiver (a tracked Exception / Argument* instance, e.g. an
                // element read from List<Exception> or `new ArgumentException`).
                // The message was composed and captured at ctor time into the
                // runtime side table; read it back through the runtime icall.
                if (IsExceptionReceiverType(receiverType))
                    return I("il2cpp::runtime::icall_exception_get_message", 0, true, true, true, new[] { "" }, returnTypeName: "System.String");
                throw new NotSupportedException(
                    $"LOUD whitelist (no runtime descriptor/model): Exception.get_Message on receiver '{receiverType}' -- only catch " +
                    "variables (tracked as the exception entry, in scope with the DotNetException carrier __il2cpp_ex) and the " +
                    "modelled exception hierarchy (Exception/SystemException/Argument*) carry a message in the M3 carrier model " +
                    "[Reference Source: net48 mscorlib System.Exception.get_Message]");
            case ".ctor":
                // excmsg: the Argument*Exception ctors capture the net48
                // Message/ParamName semantics into the runtime side table so a
                // CONSTRUCTED instance answers .Message / .ParamName exactly
                // like the reference runtime (no thread-local involved).
                // Slots: (self, message, paramName, inner, actual, kind, hasText);
                // ArgOrder maps each slot to the ctor's IL argument and the two
                // trailing literals carry the type kind + the has-message flag.
                if (IsArgExceptionType(owner) && TryArgExceptionCtorShape(owner, paramTypes, out var kind,
                        out var msgArg, out var paramArg, out var innerArg, out var actualArg, out var hasText))
                {
                    // The ctor call carries the receiver at IL slot 0, so every
                    // semantic slot shifts by one (-1 = "no argument").
                    static int Shift(int i) => i < 0 ? -1 : i + 1;
                    return new ResolvedMethod("il2cpp::runtime::icall_exception_ctor_arg", count, false, false, false,
                        Enumerable.Repeat(false, count).ToArray(), true,
                        ParamTypeNames: new[] { "", "s", "s", "", "" },
                        ArgOrder: new[] { 0, Shift(msgArg), Shift(paramArg), Shift(innerArg), Shift(actualArg) },
                        AppendLiterals: new[] { kind.ToString(), hasText ? "1" : "0" });
                }
                // ilistException: System.Exception::.ctor(string) -- the BCL
                // exception ctor is a no-op carrier in M3, but the message
                // must be captured into the runtime side table so
                // get_Message can answer it later. Map the string-ctor to
                // the runtime icall that does both (nop + capture).
                if (count == 1 && ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::runtime::icall_exception_ctor_message", 1, false, false, true, new[] { "", "s" });
                // nb1 EXC-CHAIN (p-nb-exc RED fix): System.Exception::.ctor
                // (string, Exception) -- capture BOTH the message and the
                // INNER OBJECT into the runtime side table (previously the
                // 2-arg ctor folded to nothing and the message was silently
                // lost -- the exploration p-nextbatch diff [exc.list.msg]
                // expected=outer actual=). The 2-arg ps: string (0x0E) +
                // Exception CLASS (0x12). The inner arg passes through "".
                if (count == 2 && ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x12)
                    return I("il2cpp::runtime::icall_exception_ctor_message_inner", 2, false, false, true, new[] { "", "s", "" });
                // 轮 120: the parameterless System.Exception::.ctor() -- the
                // base exception has no message/inner to capture, so the same
                // carrier no-op as System.Object::.ctor serves it (M2/M3 +
                // audit H8). Without this arm the owner-level publicapi query
                // answered "unmapped" and the generated-name fallback would
                // have been a phantom.
                if (count == 0 && ps.Length == 0)
                    return new ResolvedMethod("il2cpp::runtime::il2cpp_object_ctor_nop", 0, false, false, false,
                        Array.Empty<bool>(), true);
                // 轮 205: the CultureNotFoundException ctor family. net48
                // (CultureNotFoundException.cs) declares five shapes beyond the
                // shared (string) / (string, Exception) ones:
                //   (paramName, invalidCultureName)
                //   (message, invalidCultureId, innerException)
                //   (paramName, invalidCultureId, message)
                //   (message, invalidCultureName, innerException)
                //   (message, invalidCultureId, message)   [netcore]
                // They share the raw ps bytes of those two shared shapes
                // ([0x0E,0x0E] / [0x0E,0x08,*] / [0x0E,0x0E,0x12]), so the
                // DECODED parameter-type text is the discriminator -- the
                // DateTimeOverflow/DateTime precedent. The runtime entry stores
                // message/paramName/inner in the SAME side table; the culture
                // identifier (name or id) has no field on the modelled instance,
                // so it is dropped (documented deviation).
                if (owner == "System.Globalization.CultureNotFoundException"
                    && TryCultureNotFoundCtorShape(paramTypes, out var cnMsgArg, out var cnParamArg, out var cnInnerArg))
                {
                    // ParamCount counts the ICALL's parameters: the receiver
                    // plus the three semantic slots the runtime entry takes.
                    static int ShiftCn(int i) => i < 0 ? -1 : i + 1;
                    return new ResolvedMethod("il2cpp::runtime::icall_exception_ctor_culture_not_found",
                        4, false, false, false,
                        Enumerable.Repeat(false, 4).ToArray(), true,
                        ParamTypeNames: new[] { "", "s", "s", "" },
                        ArgOrder: new[] { 0, ShiftCn(cnMsgArg), ShiftCn(cnParamArg), ShiftCn(cnInnerArg) });
                }
                // 轮 206: the (string message, string second[, Exception inner])
                // family -- eleven owners whose second operand is a name the
                // modelled instance does not carry (documented deviation). The
                // runtime entry takes (self, message, second, inner) and derives
                // the type's default _HResult from the owner-name literal.
                if (TryExceptionSecondArgCtorShape(owner, paramTypes, out var secMsgArg,
                        out var secSecondArg, out var secInnerArg))
                {
                    static int ShiftSec(int i) => i < 0 ? -1 : i + 1;
                    return new ResolvedMethod("il2cpp::runtime::icall_exception_ctor_second_arg",
                        4, false, false, false,
                        Enumerable.Repeat(false, 4).ToArray(), true,
                        ParamTypeNames: new[] { "", "s", "s", "" },
                        ArgOrder: new[] { 0, ShiftSec(secMsgArg), ShiftSec(secSecondArg), ShiftSec(secInnerArg) },
                        AppendLiterals: new[] { owner });
                }
                // 轮 207: the HResult ctor family -- (string message, int errorCode)
                // and (int errorCode[, string resId]). The runtime entry stores the
                // message and overrides the instance _HResult with the code; a null
                // code slot keeps the type's default.
                if (TryExceptionHResultCtorShape(owner, paramTypes, out var hrMsgArg, out var hrArg))
                {
                    static int ShiftHr(int i) => i < 0 ? -1 : i + 1;
                    return new ResolvedMethod("il2cpp::runtime::icall_exception_ctor_hresult",
                        3, false, false, false,
                        Enumerable.Repeat(false, 3).ToArray(), true,
                        ParamTypeNames: new[] { "", "s", "i" },
                        ArgOrder: new[] { 0, ShiftHr(hrMsgArg), ShiftHr(hrArg) },
                        AppendLiterals: new[] { owner });
                }
                // 轮 208: the extra-operand ctor family -- message(+inner) plus a
                // value/array operand with no field here. Same runtime entry as
                // the shared (string[, Exception]) shapes; only the ArgOrder
                // differs (the dropped operands ride no slot).
                if (TryExceptionExtraArgCtorShape(owner, paramTypes, out var exMsgArg, out var exInnerArg))
                {
                    static int ShiftEx(int i) => i < 0 ? -1 : i + 1;
                    return new ResolvedMethod("il2cpp::runtime::icall_exception_ctor_message_inner",
                        2, false, false, true,
                        Enumerable.Repeat(false, 2).ToArray(), true,
                        ParamTypeNames: new[] { "", "s", "" },
                        ArgOrder: new[] { 0, ShiftEx(exMsgArg), ShiftEx(exInnerArg) });
                }
                // 轮 209: the collection-arg family -- AggregateException's
                // IEnumerable<Exception>/Exception[] forms and
                // SecurityException(string,Type,string). Same runtime entry as
                // the shared (string[, Exception]) shapes; only the message slot
                // is fed (the collection/type/state operands ride no slot).
                if (TryExceptionCollectionArgCtorShape(owner, paramTypes, out var colMsgArg, out var colInnerArg))
                {
                    static int ShiftCol(int i) => i < 0 ? -1 : i + 1;
                    return new ResolvedMethod("il2cpp::runtime::icall_exception_ctor_message_inner",
                        2, false, false, true,
                        Enumerable.Repeat(false, 2).ToArray(), true,
                        ParamTypeNames: new[] { "", "s", "" },
                        ArgOrder: new[] { 0, ShiftCol(colMsgArg), ShiftCol(colInnerArg) });
                }
                // SecurityException .ctor(string, Object, Object, MethodInfo, Object, IPermission)
                // and .ctor(string, AssemblyName, PermissionSet, PermissionSet, MethodInfo,
                // SecurityAction, Object, IPermission, Evidence) -- permission-based
                // ctors with no runtime surface. LOUD rather than returning null.
                if (owner == "System.Security.SecurityException")
                    throw new NotSupportedException(
                        $"LOUD whitelist (no runtime surface): System.Security.SecurityException.{name} -- " +
                        "permission-based SecurityException ctors are not modeled by the AOT runtime " +
                        "[Reference Source mscorlib/system/security/securityexception.cs]");
                return null;
            // nb1 EXC-CHAIN: get_InnerException on a CONSTRUCTED-exception
            // receiver (tracked as "System.Exception") -- read the inner
            // object from the side table (null when the chain has none).
            // ReturnTypeName "System.Exception" keeps downstream
            // get_Message/GetBaseException folds resolving on the returned
            // object. The catch-variable carrier ("System.Type") has no
            // inner model -- best-effort null (the honest answer).
            case "get_ParamName":
                // excmsg: the INSTANCE value stored by the ctor. A receiver
                // without a side-table entry (the catch CARRIER -- the
                // type-name string) falls back to the throw-time snapshot
                // inside the runtime icall, so every receiver shape answers
                // without a silent wrong value.
                return I("il2cpp::runtime::icall_exception_get_param_name", 0, true, true, true, new[] { "" }, returnTypeName: "System.String");
            // excapi1 (2026-10-24): Exception.HResult -- the net48 default
            // _HResult stored per constructed instance (the runtime side table
            // entry set by the ctor icalls; COR_E_EXCEPTION 0x80131500 for the
            // base, COR_E_ARGUMENT 0x80070057 for ArgumentException). A receiver
            // with no entry (the catch carrier / a ctor-noop instance) falls
            // back to the base default inside the runtime icall.
            case "get_HResult":
                return I("il2cpp::runtime::icall_exception_get_hresult", 0, true, false, true, new[] { "" });
            // excapi1 (2026-10-24): Exception.Data -- the per-exception
            // IDictionary store (a Hashtable object created/cached by the
            // runtime icall). The declared return type keeps the indexer
            // (System.Collections.IDictionary.this[object]) resolving on the
            // returned object.
            case "get_Data":
                return I("il2cpp::runtime::icall_exception_get_data", 0, true, true, true, new[] { "" },
                    returnTypeName: "System.Collections.IDictionary");
            case "get_InnerException":
                if (IsExceptionReceiverType(receiverType))
                    return I("il2cpp::runtime::icall_exception_get_inner_exception", 0, true, true, true,
                        new[] { "" }, returnTypeName: "System.Exception");
                if (receiverType == "System.Type")
                    return I("il2cpp::runtime::icall_exception_get_null_ref", 0, true, true, true,
                        new[] { "" }, returnTypeName: "System.Exception");
                return null;
            // nb1 EXC-CHAIN: GetBaseException() -- the root of the inner
            // chain (the receiver itself when it has no inner; net48
            // semantics). Same receiver-shape handling as get_InnerException.
            case "GetBaseException":
                if (IsExceptionReceiverType(receiverType))
                    return I("il2cpp::runtime::icall_exception_get_base_exception", 0, true, true, true,
                        new[] { "" }, returnTypeName: "System.Exception");
                if (receiverType == "System.Type")
                    return I("il2cpp::runtime::icall_exception_get_null_ref", 0, true, true, true,
                        new[] { "" }, returnTypeName: "System.Exception");
                return null;
            // nb1 EXC-CHAIN: constant-null property surface (net48 returns
            // null for a constructed, never-thrown exception). TargetSite is a
            // MethodBase (still null); StackTrace is a string but the carrier
            // has no frame stack. The receiver passes through "" (dropped by
            // the runtime icall -- icall_exception_get_null_ref).
            // 轮 129: get_Source / get_HelpLink MOVED OFF this arm -- a
            // constructed exception defaults to String.Empty and the instance
            // stores the set value (see the setter arms below).
            case "get_StackTrace":
                return I("il2cpp::runtime::icall_exception_get_null_ref", 0, true, true, true,
                    new[] { "" }, returnTypeName: "System.String");
            // 轮 129: Exception.Source / HelpLink -- the INSTANCE strings. A
            // constructed exception defaults to String.Empty (net48-probed),
            // and set_Source / set_HelpLink store the value on the instance.
            case "get_Source":
                return I("il2cpp::runtime::icall_exception_get_source", 0, true, true, true,
                    new[] { "" }, returnTypeName: "System.String");
            case "get_HelpLink":
                return I("il2cpp::runtime::icall_exception_get_help_link", 0, true, true, true,
                    new[] { "" }, returnTypeName: "System.String");
            case "get_TargetSite":
                return I("il2cpp::runtime::icall_exception_get_null_ref", 0, true, true, true,
                    new[] { "" }, returnTypeName: "System.Reflection.MethodBase");
            // 轮 129: the instance setters. net48: a null receiver throws
            // NullReferenceException (the runtime icall's ThrowIfNullReceiver);
            // the value crosses as Il2CppString* ("s").
            case "set_Source":
                return I("il2cpp::runtime::icall_exception_set_source", 1, false, false, true, new[] { "", "s" });
            case "set_HelpLink":
                return I("il2cpp::runtime::icall_exception_set_help_link", 1, false, false, true, new[] { "", "s" });
            // 轮 130: GetObjectData(SerializationInfo, StreamingContext) -- a
            // no-op with a documented deviation (the runtime has no
            // serialization stack, so net48's 12 written entries are dropped).
            // The icall takes the two arguments as unmanaged references; the
            // StreamingContext VALUE argument crosses through its address
            // ("deref:v" -- the value-type parameter precedent), the
            // SerializationInfo reference as "".
            case "GetObjectData":
                return I("il2cpp::runtime::icall_exception_get_object_data", 2, false, false, true,
                    new[] { "", "", "" });
            case "ToString":
                // excapi1 (2026-10-24): Exception.ToString() on a CONSTRUCTED
                // exception -- the runtime icall renders "<TypeName>: <Message>"
                // (the composed message / the type-based default text). The
                // catch-variable carrier ("System.Type") keeps the vtable path
                // (loud downstream failure) as before.
                if (IsExceptionReceiverType(receiverType))
                    return I("il2cpp::runtime::icall_exception_to_string", 0, true, true, true, new[] { "" },
                        returnTypeName: "System.String");
                return null;
            // P6: Exception internal helpers (stubs).
            case "SaveStackTracesFromDeepCopy": return I("il2cpp::runtime::icall_exception_save_stack_traces_from_deep_copy", 0, false, false, true);
            case "GetExceptionCount": return I("il2cpp::runtime::icall_exception_get_exception_count", 0, true, false, false);
            // ---- corelib-p0: the CoreLib-internal exception helpers ----------
            // Measured against the SHIPPED 8.0.31/9.0.20 CoreLib (both declare
            // these with impl=0x1000/0x0080 -- see
            // docs/audit/corelib-p0-reachability.md).
            case "IsImmutableAgileException":
                // private static bool IsImmutableAgileException(Exception):
                // true only for CoreCLR's preallocated immutable/agile
                // singletons (OutOfMemoryException, StackOverflowException,
                // AccessViolationException, ThreadAbortException). This
                // runtime allocates no such singletons, so no exception is
                // immutable-agile -- the runtime answers false.
                if (count == 1)
                    return I("il2cpp::runtime::icall_exception_is_immutable_agile_exception", 1, true, false, false,
                        new[] { "" });
                return null;
            case "PrepareForForeignExceptionRaise":
                // private static void PrepareForForeignExceptionRaise(): stage
                // the thread's exception state before raising a
                // native/foreign exception. There is no foreign-exception
                // staging state in this runtime, so the call is a no-op.
                if (count == 0)
                    return I("il2cpp::runtime::icall_exception_prepare_for_foreign_exception_raise", 0, false, false, false);
                return null;
            case "GetMessageFromNativeResources":
                // private static void GetMessageFromNativeResources(
                // ExceptionMessageKind kind, ref string retMesg) QCall. Its
                // return channel is a runtime-compiler StringHandleOnStack
                // (a CoreLib-internal byref handle struct) that the
                // transpiler has no C++ model for; the only caller is
                // CoreLib's own wrapper IL, which is never transpiled (the
                // public surface is mapped instead). Registered as a gap in
                // docs/audit/b5-gaps.md rather than silently faked.
                throw new NotSupportedException(
                    "LOUD whitelist (corelib-p0 gap): Exception.GetMessageFromNativeResources is a QCall whose " +
                    "out channel is a CoreLib-internal StringHandleOnStack struct with no C++ value model -- see " +
                    "docs/audit/b5-gaps.md");
            default: throw new NotSupportedException(
                $"LOUD whitelist (no exception surface): {owner}::{name} -- " +
                "the AOT synchronous-completion model has no exception property/member icalls " +
                "[Reference Source mscorlib/system/security/permissions/securityexception.cs]");
        }
    }


    //--------------------------------------------------------------------------
    // excapi1: System.Collections.IDictionary (System.Exception.Data). The
    // runtime's per-exception store is a Hashtable object, so the interface's
    // surface maps to the Hashtable icalls over that receiver:
    //   get_Count       -> icall_hashtable_get_count
    //   get_Item(object)-> icall_hashtable_get   (returns the boxed value)
    //   set_Item(object)-> icall_hashtable_set   (stores the boxed value)
    //--------------------------------------------------------------------------
    private static ResolvedMethod? TryMapExceptionData(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (name)
        {
            case "get_Count":
                return I("il2cpp::runtime::icall_hashtable_get_count", 0, true, false, true, new[] { "" });
            case "get_Item":
                if (ps.Length == 1 && ps[0] == 0x1C)
                    return I("il2cpp::runtime::icall_hashtable_get", 1, true, true, true, new[] { "", "" });
                return null;
            case "set_Item":
                if (ps.Length == 2 && ps[0] == 0x1C && ps[1] == 0x1C)
                    return I("il2cpp::runtime::icall_hashtable_set", 2, false, false, true, new[] { "", "", "" });
                return null;
            default: throw new NotSupportedException(
                $"LOUD whitelist (no IDictionary surface): IDictionary::{name} -- " +
                "the AOT synchronous-completion model has no IDictionary icall beyond get_Count/get_Item/set_Item " +
                "[Reference Source mscorlib/system/collections/idictionary.cs]");
        }
    }
}
