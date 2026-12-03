using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 213: PTR/BYREF 返回解码全量审查 + 空参 ctor 小簇 + 基类型虚表面。
//
// 依据 (mscorlib v4.0.30319 实测签名 blob, .opencode/tmp/sigdump):
//   UIntPtr.op_Explicit -> void*    blob=00010F0119   (ret PTR(0x0F)+pointee void, param UIntPtr)
//   System.Diagnostics.Debugger .ctor/Launch/NotifyOfCrossThreadDependency (静态类私有 ctor)
//   EventArgs/FlagsAttribute .ctor (无参)
//   UTF8Encoding .ctor() / UnicodeEncoding .ctor() / .ctor(bool,bool,bool)
//   ValueType.ToString()/Equals(object) (无参覆写)
//   Version.CompareTo(object)/Equals(object)
//   RuntimeHelpers.PrepareConstrainedRegions/NoOP + get_OffsetToStringData
//   Nullable.Compare/Equals/GetUnderlyingType
public class MethodMapTestsResidual213
{
    //----------------------------------------------------------------------
    // UIntPtr: (void*)uintPtr -- 与 IntPtr 轮212 同型；RawSignature 把 PTR 返回的
    // pointee 消费掉后 ret==0x0F、param UIntPtr 解码为 0x19。
    //----------------------------------------------------------------------
    [Fact]
    public void Resolve_UIntPtr_op_Explicit_ToVoidPtr_MapsToUIntPtrToPointer()
    {
        var r = Bcl("System.UIntPtr", "op_Explicit",
            new byte[] { 0x00, 0x01, 0x0F, 0x01, 0x19 });
        Assert.Equal("il2cpp::runtime::il2cpp_uintptr_to_pointer", r.CppName);
        Assert.Equal("p", r.ResultKind);

        // (UIntPtr)void* -- ret = native uint 0x19，param PTR -> 0x01。
        var ctor = Bcl("System.UIntPtr", "op_Explicit",
            new byte[] { 0x00, 0x01, 0x19, 0x0F, 0x01 });
        Assert.Equal("il2cpp::runtime::il2cpp_intptr_ctor", ctor.CppName);
        Assert.Equal("ptr", ctor.ResultKind);
    }

    //----------------------------------------------------------------------
    // 无参 ctor: 属性/事件占位类的 .ctor 是无载体 nop(EventArgs/FlagsAttribute);
    // Debugger 是静态类(仅私有 .ctor), 其成员全部 static。
    //----------------------------------------------------------------------
    [Theory]
    [InlineData("System.EventArgs")]
    [InlineData("System.FlagsAttribute")]
    public void Resolve_ParameterlessCtor_MapsToObjectCtorNop(string owner)
    {
        var r = BclCallSite(owner, ".ctor", new byte[] { 0x20, 0x00, 0x01 });
        Assert.Equal("il2cpp::runtime::il2cpp_object_ctor_nop", r.CppName);
        Assert.True(r.IsInstance);
    }

    [Fact]
    public void Resolve_Debugger_Ctor_Launch_Notify_MapToDebuggerIcalls()
    {
        var ctor = BclCallSite("System.Diagnostics.Debugger", ".ctor", new byte[] { 0x20, 0x00, 0x01 });
        Assert.Equal("il2cpp::runtime::il2cpp_object_ctor_nop", ctor.CppName);

        var launch = Bcl("System.Diagnostics.Debugger", "Launch", new byte[] { 0x00, 0x00, 0x02 });
        Assert.Equal("il2cpp::runtime::il2cpp_debugger_launch", launch.CppName);
        Assert.False(launch.IsInstance);

        var notify = Bcl("System.Diagnostics.Debugger", "NotifyOfCrossThreadDependency",
            new byte[] { 0x00, 0x00, 0x01 });
        Assert.Equal("il2cpp::runtime::il2cpp_debugger_notify_cross_thread_dependency", notify.CppName);
    }

    //----------------------------------------------------------------------
    // Encoding 无参/三参 ctor: net48 `new UTF8Encoding()` == UTF8Encoding(true)
    // (singleton getter page=65001 emitBom=1); UnicodeEncoding() == (false,true)。
    //----------------------------------------------------------------------
    [Fact]
    public void Resolve_UTF8Encoding_CtorDefault_MapsToUtf8CtorWithEmitBom()
    {
        var r = BclCallSite("System.Text.UTF8Encoding", ".ctor", new byte[] { 0x20, 0x00, 0x01 },
            "System.Text.UTF8Encoding");
        Assert.Equal("il2cpp::runtime::icall_encoding_ctor_utf8", r.CppName);
        Assert.Equal(new[] { "", "i" }, r.ParamTypeNames);
        Assert.Equal(new[] { "1" }, r.AppendLiterals);
    }

    [Fact]
    public void Resolve_UnicodeEncoding_CtorDefault_MapsToUnicodeCtorDefaults()
    {
        var r = BclCallSite("System.Text.UnicodeEncoding", ".ctor", new byte[] { 0x20, 0x00, 0x01 },
            "System.Text.UnicodeEncoding");
        Assert.Equal("il2cpp::runtime::icall_encoding_ctor_unicode", r.CppName);
        Assert.Equal(new[] { "", "i", "i" }, r.ParamTypeNames);
        Assert.Equal(new[] { "0", "1" }, r.AppendLiterals);
    }

    [Fact]
    public void Resolve_UnicodeEncoding_Ctor3_MapsToUnicodeCtorWithThrowOnInvalidDropped()
    {
        var r = BclCallSite("System.Text.UnicodeEncoding", ".ctor",
            new byte[] { 0x20, 0x03, 0x01, 0x02, 0x02, 0x02 },
            "System.Text.UnicodeEncoding");
        Assert.Equal("il2cpp::runtime::icall_encoding_ctor_unicode", r.CppName);
        Assert.Equal(new[] { "", "i", "i", "drop" }, r.ParamTypeNames);
    }

    //----------------------------------------------------------------------
    // ValueType 虚覆写: ToString()/Equals(object) 声明在 System.ValueType;
    // 值类型接收者走 constrained callvirt, 运行时未建模对象模型。
    //----------------------------------------------------------------------
    [Fact]
    public void Resolve_ValueType_ToString_MapsToUserStructToString()
    {
        using var pe = new PEReader(SynthesizeStructWithMember("Cases", "Pt",
            new byte[] { 0x06, 0x08 }, "ToString", new byte[] { 0x20, 0x00, 0x0E }));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h =>
            md.GetString(md.GetMemberReference(h).Name) == "ToString");
        var r = MethodRefResolver.BclResolve(md, "System.ValueType", "ToString",
            md.GetMemberReference(handle).Signature, null, "Cases.Pt", true, null, null)!;
        Assert.Equal("il2cpp::runtime::il2cpp_user_struct_to_string", r.CppName);
        Assert.Equal("System.String", r.ReturnTypeName);
        Assert.Equal(new[] { "&Cases_Pt_class" }, r.AppendLiterals);
    }

    // 一个顶层用户结构（int32 字段）+ System.ValueType::ToString 的 MemberRef。
    private static MemoryStream SynthesizeStructWithMember(string ns, string name,
        byte[] fieldSig, string memberName, byte[] memberSig)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var vtRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("ValueType"));
        var firstField = mdb.AddFieldDefinition(FieldAttributes.Public,
            mdb.GetOrAddString("f0"), mdb.GetOrAddBlob(fieldSig));
        mdb.AddTypeDefinition(TypeAttributes.Public | TypeAttributes.SequentialLayout,
            mdb.GetOrAddString(ns), mdb.GetOrAddString(name),
            vtRef, firstField, default(MethodDefinitionHandle));
        mdb.AddMemberReference(vtRef, mdb.GetOrAddString(memberName), mdb.GetOrAddBlob(memberSig));
        var root = new MetadataRootBuilder(mdb, "v4.0.30319");
        var peBuilder = new ManagedPEBuilder(new PEHeaderBuilder(
                machine: Machine.I386,
                imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll),
            root, new BlobBuilder());
        var blob = new BlobBuilder();
        peBuilder.Serialize(blob);
        return new MemoryStream(blob.ToArray());
    }

    [Fact]
    public void Resolve_ValueType_ToString_UntrackedReceiver_IsLoud()
    {
        // 未跟踪接收者无法命名 <T>_class -> LOUD（不静默回落到错误符号）。
        Assert.Throws<NotSupportedException>(() =>
            BclAddr("System.ValueType", "ToString", new byte[] { 0x20, 0x00, 0x0E }));
    }

    [Fact]
    public void Resolve_ValueType_EqualsObject_MapsToLoudRejection()
    {
        Assert.Throws<NotSupportedException>(() =>
            BclAddr("System.ValueType", "Equals", new byte[] { 0x20, 0x01, 0x02, 0x1C }));
    }

    //----------------------------------------------------------------------
    // Version: CompareTo(object)/Equals(object) 与 (Version) 重载同 icall。
    //----------------------------------------------------------------------
    [Fact]
    public void Resolve_Version_CompareToObject_MapsToVersionCompare()
    {
        var r = Bcl("System.Version", "CompareTo", new byte[] { 0x20, 0x01, 0x08, 0x1C },
            receiverType: "System.Version");
        Assert.Equal("il2cpp::runtime::icall_version_compare", r.CppName);
    }

    [Fact]
    public void Resolve_Version_EqualsObject_MapsToVersionEquals()
    {
        var r = Bcl("System.Version", "Equals", new byte[] { 0x20, 0x01, 0x02, 0x1C },
            receiverType: "System.Version");
        Assert.Equal("il2cpp::runtime::icall_version_equals", r.CppName);
    }

    //----------------------------------------------------------------------
    // RuntimeHelpers: PrepareConstrainedRegions/NoOP 是 CER 提示(AOT 无需),
    // get_OffsetToStringData == offsetof(Il2CppString, chars) == 12 (x64)。
    //----------------------------------------------------------------------
    [Theory]
    [InlineData("PrepareConstrainedRegions", "il2cpp::runtime::icall_runtime_helpers_prepare_constrained_regions")]
    [InlineData("PrepareConstrainedRegionsNoOP", "il2cpp::runtime::icall_runtime_helpers_prepare_constrained_regions_noop")]
    public void Resolve_RuntimeHelpers_PrepareConstrainedRegions_IsNoOp(string name, string cpp)
    {
        var r = Bcl("System.Runtime.CompilerServices.RuntimeHelpers", name, new byte[] { 0x00, 0x00, 0x01 });
        Assert.Equal(cpp, r.CppName);
        Assert.False(r.IsInstance);
    }

    [Fact]
    public void Resolve_RuntimeHelpers_get_OffsetToStringData_MapsToStringDataOffset()
    {
        var r = Bcl("System.Runtime.CompilerServices.RuntimeHelpers", "get_OffsetToStringData",
            new byte[] { 0x00, 0x00, 0x08 });
        Assert.Equal("il2cpp::runtime::icall_runtime_helpers_get_offset_to_string_data", r.CppName);
    }

    //----------------------------------------------------------------------
    // Nullable 静态工具: Compare/Equals 与实例同 helper; GetUnderlyingType
    // 经 Enum.GetUnderlyingType_by_type_name。
    //----------------------------------------------------------------------
    [Fact]
    public void Resolve_Nullable_Compare_MapsToNullableCompare()
    {
        // static int Compare<T>(T? n1, T? n2): header 0x10 (GENERIC) + genParamCount 1.
        var r = BclGeneric("System.Nullable", "Compare", 1,
            new byte[] { 0x10, 0x01, 0x02, 0x02, 0x15, 0x11, 0x85, 0x88, 0x01, 0x1E, 0x00,
                         0x15, 0x11, 0x85, 0x88, 0x01, 0x1E, 0x00 });
        Assert.Equal("il2cpp::runtime::il2cpp_nullable_compare", r.CppName);
    }

    [Fact]
    public void Resolve_Nullable_Equals_MapsToNullableEquals()
    {
        var r = BclGeneric("System.Nullable", "Equals", 1,
            new byte[] { 0x10, 0x01, 0x02, 0x02, 0x15, 0x11, 0x85, 0x88, 0x01, 0x1E, 0x00,
                         0x15, 0x11, 0x85, 0x88, 0x01, 0x1E, 0x00 });
        Assert.Equal("il2cpp::runtime::il2cpp_nullable_equals", r.CppName);
    }

    [Fact]
    public void Resolve_Nullable_GetUnderlyingType_MapsToEnumByTypeName()
    {
        // static Type GetUnderlyingType(Type): 参数 Type(CLASS 0x12) 折叠为类型名字符串。
        // owner-level BclResolve（与 probe 同一入口）。签名取自 mscorlib 实测 blob
        // （.opencode/tmp/sigdump）：0001 12 8520 12 8520 = header/count + ret CLASS+TypeRef
        // + param CLASS+TypeRef；合成 PE 用单个 TypeRef（行 1 -> coded index 0x05）。
        var r = Bcl("System.Nullable", "GetUnderlyingType",
            new byte[] { 0x00, 0x01, 0x12, 0x05, 0x12, 0x05 });
        Assert.NotNull(r);
        Assert.Equal("il2cpp::runtime::il2cpp_enum_get_underlying_type_by_type_name", r.CppName);
        Assert.Equal(new[] { "" }, r.ParamTypeNames);
    }

    private static ResolvedMethod Bcl(string owner, string name, byte[] signature,
        string? receiverType = null, string? arg0Type = null)
    {
        using var pe = new PEReader(Synthesize(owner, name, signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == name);
        return MethodRefResolver.BclResolve(md, owner, name,
            md.GetMemberReference(handle).Signature, null, receiverType, false, arg0Type, null)!;
    }

    // .ctor shapes go through ResolveMemberReference (the call-site path), the
    // same entry a transpiled `new T(...)` uses -- the owner-level BclResolve
    // table has no ctor arm (see MethodRefResolver.cs:1420).
    private static ResolvedMethod BclCallSite(string owner, string name, byte[] signature,
        string? receiverType = null, bool receiverIsAddress = false)
    {
        using var pe = new PEReader(Synthesize(owner, name, signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == name);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            receiverType, receiverIsAddress, null, null);
    }

    private static ResolvedMethod BclAddr(string owner, string name, byte[] signature,
        string? receiverType = null)
    {
        using var pe = new PEReader(Synthesize(owner, name, signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == name);
        return MethodRefResolver.BclResolve(md, owner, name,
            md.GetMemberReference(handle).Signature, null, receiverType, true, null, null)!;
    }

    private static ResolvedMethod BclGeneric(string owner, string name, int genArgCount, byte[] signature,
        string? receiverType = null)
    {
        using var pe = new PEReader(Synthesize(owner, name, signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == name);
        var genArgs = Enumerable.Repeat((byte)0x08, genArgCount).ToArray();
        return MethodRefResolver.BclResolve(md, owner, name,
            md.GetMemberReference(handle).Signature, genArgs, receiverType, false, null, null)!;
    }

    private static MemoryStream Synthesize(string owner, string name, byte[] signature)
    {
        var ns = owner.Substring(0, owner.LastIndexOf('.'));
        var typeName = owner[(owner.LastIndexOf('.') + 1)..];
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(ns), mdb.GetOrAddString(typeName));
        mdb.AddMemberReference(typeRef, mdb.GetOrAddString(name), mdb.GetOrAddBlob(signature));
        var root = new MetadataRootBuilder(mdb, "v4.0.30319");
        var peBuilder = new ManagedPEBuilder(new PEHeaderBuilder(
                machine: Machine.I386,
                imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll),
            root, new BlobBuilder());
        var blob = new BlobBuilder();
        peBuilder.Serialize(blob);
        return new MemoryStream(blob.ToArray());
    }
}


