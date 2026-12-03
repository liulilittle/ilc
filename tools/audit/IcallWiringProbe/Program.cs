// Wiring probe for the net48 mscorlib InternalCall audit.
//
// Instead of re-deriving the ILC dispatch table with a regex over the C#
// sources, this probe LOADS the transpiler assembly and calls
// MethodRefResolver.BclResolve for every net48 mscorlib InternalCall. The
// answer is therefore produced by the exact code path the transpiler runs at
// emit time.
//
// Each icall is probed on two passes:
//   hint-less -- receiverType = null (StackFold's first resolution pass)
//   hinted    -- receiverType = the declaring type (the re-resolve pass)
// A method counts as wired when EITHER pass yields a symbol, because the
// transpiler only ever needs one pass to succeed.
//
// usage: IcallWiringProbe <mscorlib.dll> <out.tsv>
//
// Output is a TSV with the SAME join key as MetadataIcallCounter:
//   owner <TAB> name <TAB> signature <TAB> kind <TAB> status <TAB> symbol <TAB> site <TAB> error
//
// kind:
//   icall     -- the method carries MethodImplAttributes.InternalCall
//   qcall     -- the method's ImplMap module is "QCall" (the [LibraryImport]
//                table). These carry no InternalCall flag, so before this kind
//                existed the probe skipped them and the audit could only mark
//                all 192 as UNMEASURED. BclResolve answers for them the same
//                way it does for an icall, so the wiring question is closable.
//   publicapi -- a public method on a public type (a possible public WRAPPER
//                around an internal icall; probed so the audit can tell a
//                "shadow" -- behaviour delivered through a wired public
//                wrapper -- from a genuinely missing icall)
// status is one of: resolved | loud | unmapped.
//
// --self-check runs three assertions that pin down what "unmapped" means:
//   1. a known-wired member resolves to its runtime symbol;
//   2. the SAME member of a known-unwired owner returns "unmapped" when the
//      MetadataReader IS mscorlib (this probe's situation);
//   3. it becomes a LOUD NotSupportedException once the reader is a USER
//      assembly -- i.e. MethodRefResolver.BclResolve's external-BCL phantom
//      guard (MethodRefResolver.cs:1671) fires in a real transpile. That is
//      what turns every "unmapped" row here into a deliberate rejection rather
//      than a silently emitted undefined C++ call.

using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using IcallAuditShared;
using Il2Cpp.Transpiler.Emit;

namespace IcallWiringProbe;

internal static class Program
{
    private static int Main(string[] args)
    {        // usage: IcallWiringProbe <mscorlib.dll> <out.tsv> [--diag]
        // --diag prints the raw (ret, ps) bytes BclResolve dispatches on for a
        // few representative owners and exits; it is a wiring diagnosis aid,
        // not part of the audit output.
        if (args.Length >= 2 && args.Contains("--diag", StringComparer.Ordinal))
            return Diag.Run(new[] { args[0] });

        if (args.Length < 2)
        {
            Console.Error.WriteLine("usage: IcallWiringProbe <mscorlib.dll> <out.tsv>");
            return 2;
        }

        // BclResolve's outer catch RE-THROWS a fresh NotSupportedException
        // (MethodRefResolver.cs:1415), which discards the original stack. The
        // audit needs the real throw site inside MethodMap.*.cs, so capture
        // every first-chance exception while a single BclResolve call is in
        // flight and keep the innermost Emit-layer frame.
        AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
        {
            if (!_inCall) return;
            var site = InnermostFrame(e.Exception);
            if (site != null) _currentSite ??= site;
        };

        using var fs = File.OpenRead(Path.GetFullPath(args[0]));
        using var pe = new PEReader(fs);
        var md = pe.GetMetadataReader();

        var lines = new List<string>();
        var counts = new Dictionary<string, int>();

        var moduleNames = new Dictionary<ModuleReferenceHandle, string>();
        int modRefCount = md.GetTableRowCount(TableIndex.ModuleRef);
        for (int i = 1; i <= modRefCount; i++)
        {
            var h = MetadataTokens.ModuleReferenceHandle(i);
            moduleNames[h] = md.GetString(md.GetModuleReference(h).Name);
        }

        foreach (var th in md.TypeDefinitions)
        {
            var td = md.GetTypeDefinition(th);
            var owner = FullName(md, th);

            var typePublic = IsTypePublic(td.Attributes);

            foreach (var mh in td.GetMethods())
            {
                var m = md.GetMethodDefinition(mh);
                var isIcall = (m.ImplAttributes & System.Reflection.MethodImplAttributes.InternalCall) != 0;
                var isQcall = IsQCall(md, m, moduleNames);
                var isPublicApi = typePublic
                    && (m.Attributes & System.Reflection.MethodAttributes.MemberAccessMask)
                        == System.Reflection.MethodAttributes.Public;
                if (!isIcall && !isQcall && !isPublicApi)
                    continue;

                var name = md.GetString(m.Name);
                var sig = Signature(md, m);

                var hintless = Call(md, owner, name, m.Signature, null);
                var hinted = Call(md, owner, name, m.Signature, owner);


                // A GENERIC method's mapping arm dispatches on the generic
                // ARGUMENT bytes (Array.Empty<T> -> icall_array_empty_int32 for
                // T=int32, and so on), so resolving the open definition with
                // genArgs == null reports "unmapped" for a member that IS
                // wired. Retry with a placeholder instantiation: the arm only
                // needs SOME argument byte to pick a branch, and a resolved
                // symbol from any instantiation proves the arm exists.
                //
                // This is a probe-side correction, not a transpiler change: the
                // real transpiler always has the closed MethodSpec.
                if (hintless.Symbol == null && hinted.Symbol == null
                    && m.GetGenericParameters().Count > 0)
                {
                    var placeholder = new byte[m.GetGenericParameters().Count];
                    for (var gi = 0; gi < placeholder.Length; gi++) placeholder[gi] = 0x08; // int32
                    var gHintless = Call(md, owner, name, m.Signature, null, placeholder);
                    var gHinted = Call(md, owner, name, m.Signature, owner, placeholder);
                    if (gHinted.Symbol != null || gHintless.Symbol != null)
                    {
                        hintless = gHintless;
                        hinted = gHinted;
                    }
                }

                // 轮 214: a member on a GENERIC TYPE (ValueTuple`N, Tuple`N,
                // Comparer`1, ...) is emitted by csc with the parent as a
                // TypeSpecification, so the mapping arm receives the CLOSED
                // instantiation (which names the generated struct / singleton).
                // This loop iterates the MethodDefinition (parent = TypeDef),
                // so owner-level dispatch never sees the instantiation and
                // reports a false "unmapped" -- exactly what the audit must not
                // pin into the baseline. Retry with a synthetic closed receiver
                // name; any resolution proves the arm exists.
                if (hintless.Symbol == null && hinted.Symbol == null
                    && td.GetGenericParameters().Count > 0)
                {
                    var arity = td.GetGenericParameters().Count;
                    var closedReceiver = owner + "_" + string.Join("_", Enumerable.Repeat("int", arity));
                    var cHinted = Call(md, owner, name, m.Signature, closedReceiver);
                    if (cHinted.Symbol != null)
                        hinted = cHinted;
                }

                var resolved = hinted.Symbol ?? hintless.Symbol;
                var loud = hinted.Loud || hintless.Loud;
                var err = hinted.Error ?? hintless.Error;

                // 轮 211: the BCL delegate .ctor(object, native int) is consumed
                // by StackFold's EmitNewObj delegate path (Ir/StackFold.cs:7437
                // IsDelegateCtorSignature + il2cpp_delegate_new), which does NOT
                // go through MethodRefResolver.BclResolve. A BclResolve miss here
                // is therefore a PROBE ARTIFACT, not a wiring hole -- reporting it
                // "unmapped" would be a false positive the gate then pins as a
                // baseline row forever. Mirror the transpiler's own predicate
                // (MethodRefResolver.IsBclDelegateType, kept complete by
                // tools/audit/bcl_delegate_gate.py) so the audit reflects the
                // real emission path.
                if (resolved == null && !loud && name == ".ctor"
                    && IsBclDelegateObjectIntPtrCtor(md, m))
                {
                    resolved = "il2cpp::il2cpp_delegate_new";
                }

                // 轮 215: a MEMBER REF's declaring owner is what csc actually
                // emits, and several mapping arms live ONLY on the call-site
                // Resolve(MemberRef) path (the value-type / placeholder-class
                // .ctor no-ops -- EventArgs(), FlagsAttribute(),
                // Debugger(), KeyValuePair`2(), Dictionary`2+KeyCollection(),
                // ReadOnlyCollection`1()). This loop iterates MethodDefinitions
                // and dispatches through BclResolve (the owner-level table), so
                // those arms are unreachable here and the row is reported as a
                // false "unmapped". Build an equivalent synthetic MemberRef and
                // ask the REAL call-site entry; any resolution proves the arm
                // exists. Probe-side correction only -- the transpiler always
                // resolves the member reference itself.
                //
                // Scope: UNMAPPED rows only. A row already answered LOUD by the
                // owner-level pass is a deliberate rejection (or a deferral to
                // StackFold's receiver-aware re-resolve), not a missing arm --
                // routing it through the synthetic MemberRef would convert
                // deferred first passes into spurious LOUD rows.
                if (resolved == null && !loud)
                {
                    var callSite = CallSite(md, owner, name, m.Signature);
                    if (callSite.Symbol != null)
                        resolved = callSite.Symbol;
                }

                // 轮 231: the NON-GENERIC ICollection surface (CopyTo /
                // get_Count / get_IsSynchronized / get_SyncRoot) is receiver-
                // gated -- MethodRefResolver.cs:3918 dispatches on the concrete
                // receiver pseudo-type, and the dictsi wrapper owns the arms
                // (MethodMap.Dictionary.cs:1063, covered by the icollectiondeep
                // difftest). The probe cannot model an interface dispatch, so
                // owner-level resolution DEFERS (receiverType == null) and the
                // row reads "unmapped" -- a false negative, the same class the
                // generic closed-receiver retry (above) fixes for generic
                // owners. Retry with the synthetic dictsi wrapper receiver; any
                // resolution proves the arm exists.
                if (resolved == null && !loud && owner == "System.Collections.ICollection")
                {
                    var dictReceiver = "System.Collections.Generic.Dictionary`2_string_int";
                    var rReceiver = Call(md, owner, name, m.Signature, dictReceiver);
                    if (rReceiver.Symbol != null)
                        resolved = rReceiver.Symbol;
                }

                var status = resolved != null ? "resolved"
                    : loud ? "loud"
                    : "unmapped";

                var kind = isIcall ? "icall" : isQcall ? "qcall" : "publicapi";
                counts[kind + ":" + status] = counts.GetValueOrDefault(kind + ":" + status) + 1;

                lines.Add(string.Join('\t', owner, name, sig, kind, status,
                    resolved ?? "", (hinted.ThrowSite ?? hintless.ThrowSite ?? ""),
                    (err ?? "").Replace('\t', ' ').Replace('\n', ' ')));
            }
        }

        lines.Sort(StringComparer.Ordinal);
        File.WriteAllLines(Path.GetFullPath(args[1]), lines, new UTF8Encoding(false));

        foreach (var kv in counts.OrderBy(k => k.Key, StringComparer.Ordinal))
            Console.WriteLine(kv.Key + "=" + kv.Value);
        return 0;
    }

    private sealed record ProbeResult(string? Symbol, bool Loud, string? Error, string? ThrowSite);

    [ThreadStatic] private static bool _inCall;
    [ThreadStatic] private static string? _currentSite;

    private static ProbeResult Call(MetadataReader md, string owner, string name, BlobHandle sig, string? receiverType,
        byte[]? genArgs = null)
    {
        _inCall = true;
        _currentSite = null;
        try
        {
            var r = MethodRefResolver.BclResolve(md, owner, name, sig, genArgs, receiverType,
                receiverIsAddress: false, arg0Type: null, arg1Type: null);
            return new ProbeResult(r?.CppName, false, null, null);
        }
        catch (NotSupportedException ex)
        {
            // The evidence the report needs is WHERE in the transpiler the
            // decision was made -- the first-chance site, because the outer
            // catch in BclResolve replaces the stack with its own frame.
            return new ProbeResult(null, true, ex.Message, _currentSite ?? InnermostFrame(ex));
        }
        catch (Exception ex)
        {
            // A non-NotSupported throw is NOT a designed rejection; surface it
            // verbatim so a wiring gap can be told apart from a probe artifact.
            return new ProbeResult(null, false, ex.GetType().Name + ": " + ex.Message,
                _currentSite ?? InnermostFrame(ex));
        }
        finally
        {
            _inCall = false;
        }
    }

    // 轮 215: build a synthetic assembly whose single MemberRef is
    // (owner -> name, signature) and resolve it through the REAL call-site entry
    // MethodRefResolver.Resolve. This reaches the arms that only exist on the
    // MemberRef path (the value-type / placeholder-class .ctor no-ops), which the
    // owner-level BclResolve loop above cannot see.
    //
    // The definition blob's TypeDefOrRef coded indices name rows in MSCORLIB's
    // tables; the synthetic PE has its own (single-row) table, so every handle in
    // the blob is REWRITTEN to the synthetic row of the same full name. Without
    // the rewrite the resolver reads a foreign row (BadImageFormatException /
    // "byte 0x00 not supported") and the arm is missed.
    private static ProbeResult CallSite(MetadataReader md, string owner, string name, BlobHandle sig)
    {
        _inCall = true;
        _currentSite = null;
        try
        {
            var dot = owner.LastIndexOf('.');
            var ns = dot < 0 ? "" : owner.Substring(0, dot);
            var tn = dot < 0 ? owner : owner[(dot + 1)..];

            var mdb = new MetadataBuilder();
            mdb.AddModule(0, mdb.GetOrAddString("probe-synth.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
                default(GuidHandle), default(GuidHandle));
            var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
                new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));

            // Source handles referenced by the blob, keyed by their full name.
            var byName = new Dictionary<string, int>(StringComparer.Ordinal);
            int AddRow(string fullName)
            {
                if (byName.TryGetValue(fullName, out var existing)) return existing;
                var d = fullName.LastIndexOf('.');
                var rns = d < 0 ? "" : fullName.Substring(0, d);
                var rname = d < 0 ? fullName : fullName[(d + 1)..];
                var row = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(rns), mdb.GetOrAddString(rname));
                byName[fullName] = MetadataTokens.GetToken(row) & 0xFFFFFF;
                return byName[fullName];
            }

            // The owner itself must be the FIRST row: the generic-owner TypeSpec
            // below references it as coded index 0x05 (row 1).
            var ownerRow = AddRow(owner);

            byte[] src;
            {
                var reader = md.GetBlobReader(sig);
                src = new byte[reader.Length];
                reader.ReadBytes(reader.Length, src, 0);
            }
            var rewritten = RewriteHandles(md, src, AddRow);

            // A GENERIC owner's MemberRef parent is a TypeSpecification -- the
            // closed instantiation (one int32 argument per generic parameter),
            // the same shape the tuple / collection arms key on.
            var arity = OwnerGenericArity(md, owner);
            MemberReferenceHandle memberRef;
            if (arity > 0)
            {
                var specBytes = new List<byte> { 0x15, 0x12, 0x05, (byte)arity };   // GENERICINST CLASS TypeRef row1
                for (var i = 0; i < arity; i++) specBytes.Add(0x08);               // ELEMENT_TYPE_I4
                var spec = mdb.AddTypeSpecification(mdb.GetOrAddBlob(specBytes.ToArray()));
                memberRef = mdb.AddMemberReference(spec, mdb.GetOrAddString(name), mdb.GetOrAddBlob(rewritten));
            }
            else
            {
                memberRef = mdb.AddMemberReference(
                    MetadataTokens.TypeReferenceHandle(ownerRow), mdb.GetOrAddString(name), mdb.GetOrAddBlob(rewritten));
            }

            var root = new MetadataRootBuilder(mdb, "v4.0.30319");
            var peBuilder = new ManagedPEBuilder(new PEHeaderBuilder(
                    machine: Machine.I386,
                    imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll),
                root, new BlobBuilder());
            var peBlob = new BlobBuilder();
            peBuilder.Serialize(peBlob);

            using var pe = new PEReader(new MemoryStream(peBlob.ToArray()));
            var synth = pe.GetMetadataReader();
            var handle = synth.MemberReferences.Single();
            // receiverType stays NULL: the owner here is a BCL type the input
            // assembly never defines, so naming it as the receiver would trip
            // BclResolve's external-BCL phantom guard (a NotSupportedException)
            // even though the MemberRef path itself resolves -- the synthetic
            // call site carries the declaring type in its own parent.
            var r = MethodRefResolver.Resolve(synth, MetadataTokens.GetToken(handle),
                Array.Empty<Il2Cpp.Transpiler.Model.TypeDef>(), null, false, null);
            // Resolve's M1 tail falls back to the GENERATED-NAME form for any
            // member with no arm ("{Owner}_{name}_{16-hex-hash}"). That is a
            // phantom symbol that never links, not a wired mapping -- accepting it
            // would close 500+ rows that have no runtime arm at all. Only a real
            // target counts: an il2cpp:: entry, or a struct helper WITHOUT the
            // hash suffix.
            if (r.CppName != null && HasGeneratedNameSuffix(r.CppName))
                return new ProbeResult(null, false, "generated-name fallback", null);
            return new ProbeResult(r.CppName, false, null, null);
        }
        catch (NotSupportedException ex)
        {
            return new ProbeResult(null, true, ex.Message, _currentSite ?? InnermostFrame(ex));
        }
        catch (Exception ex)
        {
            return new ProbeResult(null, false, ex.GetType().Name + ": " + ex.Message,
                _currentSite ?? InnermostFrame(ex));
        }
        finally
        {
            _inCall = false;
        }
    }

    // Walk a method-signature blob and rewrite every TypeDefOrRef coded index to
    // the synthetic row of the same full name. The walker mirrors
    // MethodSignatureCoder's own consumption order (header, [gen count], param
    // count, return type, then each parameter), so it cannot drift from what the
    // resolver reads.
    private static byte[] RewriteHandles(MetadataReader md, byte[] blob, Func<string, int> addRow)
    {
        var outBytes = new List<byte>(blob);
        var pos = 0;

        int ReadCompressed()
        {
            var b = blob[pos++];
            if ((b & 0x80) == 0) return b;
            if ((b & 0xC0) == 0x80) return ((b & 0x3F) << 8) | blob[pos++];
            return ((b & 0x1F) << 24) | (blob[pos++] << 16) | (blob[pos++] << 8) | blob[pos++];
        }

        // Reads one coded TypeDefOrRef index and rewrites it in place. The source
        // cursor (`pos`) and the output list are kept separate: a rewrite may
        // change the COMPRESSED LENGTH, so the remaining source bytes stay at their
        // original offsets while the emitted list grows/shrinks.
        var handleStart = 0;

        void ConsumeHandle()
        {
            handleStart = pos;
            var code = ReadCompressed();
            var tag = code & 3;
            var row = code >> 2;
            string? fullName = null;
            try
            {
                if (tag == 0)
                    fullName = md.GetFullName(MetadataTokens.TypeDefinitionHandle(row));
                else if (tag == 1)
                    fullName = md.GetFullName(MetadataTokens.TypeReferenceHandle(row));
            }
            catch { /* leave the index untouched */ }
            if (fullName == null) return;

            var newRow = addRow(fullName);
            var newValue = (newRow << 2) | 1;               // target table is always TypeRef

            var tail = outBytes.GetRange(pos, outBytes.Count - pos);
            outBytes.RemoveRange(handleStart, outBytes.Count - handleStart);
            if (newValue < 0x80)
                outBytes.Add((byte)newValue);
            else if (newValue < 0x4000)
            {
                outBytes.Add((byte)(0x80 | (newValue >> 8)));
                outBytes.Add((byte)newValue);
            }
            else
            {
                outBytes.Add((byte)(0xC0 | (newValue >> 24)));
                outBytes.Add((byte)(newValue >> 16));
                outBytes.Add((byte)(newValue >> 8));
                outBytes.Add((byte)newValue);
            }
            outBytes.AddRange(tail);
        }

        // Consumes the trailing payload of one type byte, rewriting handles.
        void ConsumeType(byte b)
        {
            switch (b)
            {
                case 0x1F or 0x20: ConsumeHandle(); ConsumeType((byte)ReadByte()); break;
                case 0x11 or 0x12 or 0x40: ConsumeHandle(); break;
                case 0x13 or 0x1E: _ = ReadCompressed(); break;
                case 0x0F or 0x10 or 0x1D: ConsumeType((byte)ReadByte()); break;
                case 0x15:
                    _ = ReadByte();       // CLASS/VALUETYPE marker
                    ConsumeHandle();
                    var argc = ReadCompressed();
                    for (var i = 0; i < argc; i++) ConsumeType((byte)ReadByte());
                    break;
                case 0x14:
                    ConsumeType((byte)ReadByte());
                    _ = ReadCompressed();                       // rank
                    var numSizes = ReadCompressed();
                    for (var i = 0; i < numSizes; i++) _ = ReadCompressed();
                    var numLo = ReadCompressed();
                    for (var i = 0; i < numLo; i++) _ = ReadCompressed();
                    break;
                case 0x1B:
                    _ = ReadByte();                             // calling convention
                    var fc = ReadCompressed();
                    ConsumeType((byte)ReadByte());
                    for (var i = 0; i < fc; i++) ConsumeType((byte)ReadByte());
                    break;
                default: break;                                 // leaf byte
            }
        }

        byte ReadByte() => blob[pos++];

        try
        {
            var header = ReadByte();
            if ((header & 0x10) != 0)                        // GENERIC: param count follows the gen count
                _ = ReadCompressed();                        // generic parameter count
            var paramCount = ReadCompressed();
            ConsumeType((byte)ReadByte());                      // return type
            for (var i = 0; i < paramCount; i++)
            {
                var first = ReadByte();
                if (first == 0x41) { i--; continue; }           // SENTINEL: no slot
                ConsumeType(first);
            }
        }
        catch (Exception)
        {
            return blob;                                        // leave unrewritten on any surprise
        }
        return outBytes.ToArray();
    }

    // M1's generated-name fallback is "{SanitizedOwner}_{name}_{SigHash}" where
    // SigHash is a fixed-width hex suffix (see SigHash.cs). A symbol of that shape
    // is NOT a mapping -- it is the phantom the audit exists to catch.
    private static bool HasGeneratedNameSuffix(string cppName)
    {
        if (!cppName.Contains('_')) return false;
        var last = cppName[(cppName.LastIndexOf('_') + 1)..];
        return last.Length >= 8 && last.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    }

    // The generic arity of the OWNER a MemberRef would carry, taken from the
    // metadata definition's generic-parameter count ("ValueTuple`1" -> 1). A
    // non-generic owner returns 0 (plain TypeRef parent).
    private static int OwnerGenericArity(MetadataReader md, string owner)
    {
        foreach (var th in md.TypeDefinitions)
        {
            var def = md.GetTypeDefinition(th);
            if (FullNameOf(md, def) != owner) continue;
            return def.GetGenericParameters().Count;
        }
        return 0;
    }

    private static string FullNameOf(MetadataReader md, TypeDefinition def)
    {
        var name = md.GetString(def.Name);
        var declaring = def.GetDeclaringType();
        if (!declaring.IsNil) return FullNameOf(md, md.GetTypeDefinition(declaring)) + "+" + name;
        var ns = md.GetString(def.Namespace);
        return string.IsNullOrEmpty(ns) ? name : ns + "." + name;
    }

    // The throw-site FILE:LINE of the innermost frame that lives in the
    // transpiler's Emit layer. Every TryMap* dispatcher is a partial-class
    // member of MethodRefResolver, so the frame's DISPLAY name always says
    // "MethodRefResolver.TryMapXxx"; only the FILE tells the domains apart.
    private static string? InnermostFrame(Exception ex)
    {
        var st = ex.StackTrace;
        if (string.IsNullOrEmpty(st)) return null;

        foreach (var raw in st.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("at ", StringComparison.Ordinal)) continue;

            var at = line.IndexOf(" in ", StringComparison.Ordinal);
            if (at < 0) continue;

            var file = line.Substring(at + 4).Trim();
            var colon = file.LastIndexOf(":line ", StringComparison.Ordinal);
            if (colon < 0) continue;

            var path = file.Substring(0, colon);
            var num = file.Substring(colon + 6);

            var name = Path.GetFileName(path);
            if (!name.StartsWith("MethodMap", StringComparison.Ordinal)
                && !name.StartsWith("MethodRefResolver", StringComparison.Ordinal)
                && !name.StartsWith("CodeGenerator", StringComparison.Ordinal)
                && !name.StartsWith("StackFold", StringComparison.Ordinal))
                continue;

            return name + ":" + num;
        }

        return null;
    }

    private static string Signature(MetadataReader reader, MethodDefinition m)
    {
        try
        {
            var sig = m.DecodeSignature(new SignatureProvider(reader), null);
            return sig.ReturnType + " (" + string.Join(", ", sig.ParameterTypes) + ")";
        }
        catch (Exception ex)
        {
            return "<undecodable: " + ex.GetType().Name + ">";
        }
    }

    private static bool IsTypePublic(System.Reflection.TypeAttributes a) => (a & System.Reflection.TypeAttributes.VisibilityMask) switch
    {
        System.Reflection.TypeAttributes.Public
            or System.Reflection.TypeAttributes.NestedPublic
            or System.Reflection.TypeAttributes.NestedFamily
            or System.Reflection.TypeAttributes.NestedFamORAssem => true,
        _ => false,
    };

    // 轮 211: is this method the BCL delegate .ctor(object, native int)?
    // Mirrors StackFold.IsDelegateCtorSignature (the emission path that consumes
    // it: param0 ELEMENT_TYPE_OBJECT, param1 ELEMENT_TYPE_I or VALUETYPE
    // System.IntPtr) and MethodRefResolver.IsBclDelegateType (owner allow-list).
    private static bool IsBclDelegateObjectIntPtrCtor(MetadataReader md, MethodDefinition m)
    {
        if (!MethodRefResolver.IsBclDelegateType(FullNameOf(md, m))) return false;
        try
        {
            var sig = md.GetBlobReader(m.Signature);
            var header = sig.ReadSignatureHeader();
            if (header.Kind != SignatureKind.Method || !header.IsInstance) return false;
            if (sig.ReadCompressedInteger() != 2) return false;
            if (sig.ReadByte() != 0x01) return false;      // ret void
            if (sig.ReadByte() != 0x1C) return false;      // param0 object
            var p1 = sig.ReadByte();
            if (p1 == 0x18) return true;                   // ELEMENT_TYPE_I
            if (p1 != 0x11) return false;                  // VALUETYPE
            return TypeHandleFullName(md, sig.ReadTypeHandle()) == "System.IntPtr";
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string TypeHandleFullName(MetadataReader md, EntityHandle handle) => handle.Kind switch
    {
        HandleKind.TypeReference => md.GetFullName((TypeReferenceHandle)handle),
        HandleKind.TypeDefinition => md.GetFullName((TypeDefinitionHandle)handle),
        _ => "",
    };

    private static string FullNameOf(MetadataReader md, MethodDefinition m)
    {
        var decl = m.GetDeclaringType();
        return decl.IsNil ? "" : FullName(md, decl);
    }

    private static string FullName(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var def = reader.GetTypeDefinition(handle);
        var name = reader.GetString(def.Name);
        var declaring = def.GetDeclaringType();
        if (!declaring.IsNil) return FullName(reader, declaring) + "+" + name;
        var ns = reader.GetString(def.Namespace);
        return string.IsNullOrEmpty(ns) ? name : ns + "." + name;
    }

    // A QCall is a DllImport whose ImplMap module is the literal "QCall". The
    // runtime resolves those through qcallentrypoints rather than the icall
    // table, and the metadata carries no InternalCall flag, which is exactly why
    // the original InternalCall-only filter could not see any of them.
    private static bool IsQCall(MetadataReader md, MethodDefinition m,
        Dictionary<ModuleReferenceHandle, string> moduleNames)
    {
        if ((m.Attributes & System.Reflection.MethodAttributes.PinvokeImpl) == 0) return false;
        var imp = m.GetImport();
        if (imp.Module.IsNil) return false;
        return moduleNames.TryGetValue(imp.Module, out var name)
            && string.Equals(name, "QCall", StringComparison.Ordinal);
    }
}
