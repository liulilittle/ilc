using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 207: 异常 HResult ctor 族 (errorCode 覆盖实例 _HResult)。
//
// net48 语义依据 (reference/netcore .../System.Private.CoreLib):
//   IOException(string message, int hresult)          : base(message); HResult = hresult
//   InvalidCastException(string message, int errorCode): base(message ?? default); HResult = errorCode
//   COMException(string message, int errorCode)        : base(...); HResult = errorCode
//   ExternalException(string message, int errorCode)   : base(...); HResult = errorCode
//   CryptographicException(int hr)                     : base(default text); HResult = hr
//   XmlSyntaxException(int errorCode[, string resId])   : base(default text); HResult = errorCode
//
// 统一槽位约定同轮206: icall ParamCount 为槽位数，形状差异由 ArgOrder 表达:
//   (string,int) -> (self, message, hresult)
//   (int)        -> (self, null-message, hresult)
// runtime 侧 il2cpp_exception_ctor_hresult(self,message,hresult,typeName)：
//   message 原样存储; hresult != 0 时写入实例 _HResult(否则保留类型默认)。
public class MethodMapTestsExceptionHResult207
{
    private const string Entry = "il2cpp::runtime::icall_exception_ctor_hresult";

    [Theory]
    [InlineData("System.IO.IOException")]
    [InlineData("System.InvalidCastException")]
    [InlineData("System.Runtime.InteropServices.COMException")]
    [InlineData("System.Runtime.InteropServices.ExternalException")]
    public void Resolve_MessageAndErrorCode_MapsToHResultEntry(string owner)
    {
        var r = Bcl(owner, Sig(2, 0x0E, 0x08));
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(3, r.ParamCount);
        // (self, message, hresult): 实参 1->message, 2->hresult。
        Assert.Equal(new[] { "", "s", "i" }, r.ParamTypeNames);
        Assert.Equal(new[] { 0, 1, 2 }, r.ArgOrder);
        Assert.NotNull(r.AppendLiterals);
        Assert.Equal(owner, r.AppendLiterals![0]);
    }

    [Fact]
    public void Resolve_CryptographicException_Int_MapsToHResultEntry()
    {
        // (int hr): 无消息参数 -> message 槽 -1(nullptr), hresult 收 IL[0]。
        var r = Bcl("System.Security.Cryptography.CryptographicException", Sig(1, 0x08));
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(3, r.ParamCount);
        Assert.Equal(new[] { "", "s", "i" }, r.ParamTypeNames);
        Assert.Equal(new[] { 0, -1, 1 }, r.ArgOrder);
        Assert.NotNull(r.AppendLiterals);
        Assert.Equal("System.Security.Cryptography.CryptographicException", r.AppendLiterals![0]);
    }

    [Fact]
    public void Resolve_XmlSyntaxException_Int_MapsToHResultEntry()
    {
        var r = Bcl("System.Security.XmlSyntaxException", Sig(1, 0x08));
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(new[] { 0, -1, 1 }, r.ArgOrder);
    }

    [Fact]
    public void Resolve_XmlSyntaxException_IntString_MapsToHResultEntry()
    {
        // (int errorCode, string resId): resId 无实例字段 -> 丢弃(已声明偏离);
        // message 槽仍无源 -> -1; hresult 收 IL[0]。
        var r = Bcl("System.Security.XmlSyntaxException", Sig(2, 0x08, 0x0E));
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(3, r.ParamCount);
        Assert.Equal(new[] { 0, -1, 1 }, r.ArgOrder);
    }

    // 反证: (string,string) 形状不得被本臂捕获 (轮206 的 second-arg 臂已收)。
    [Fact]
    public void Resolve_TwoStringCtor_KeepsSecondArgArm()
    {
        var r = Bcl("System.IO.FileNotFoundException", Sig(2, 0x0E, 0x0E));
        Assert.Equal("il2cpp::runtime::icall_exception_ctor_second_arg", r.CppName);
    }

    // 反证: (string, Exception) 保持既有 message_inner 臂。
    [Fact]
    public void Resolve_StringInnerCtor_KeepsMessageInnerArm()
    {
        var r = Bcl("System.IO.IOException", Sig(2, 0x0E).Concat(ClassParam()).ToArray());
        Assert.Equal("il2cpp::runtime::icall_exception_ctor_message_inner", r.CppName);
    }

    // 反证: 非异常 owner 同签名不得捕获。
    [Fact]
    public void Resolve_NonExceptionOwner_SameShape_IsNotCaptured()
    {
        using var pe = new PEReader(Synthesize(Sig(2, 0x0E, 0x08), "System.IO", "BinaryReader"));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == ".ctor");
        var r = MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>())!;
        Assert.NotEqual(Entry, r.CppName);
    }

    private static ResolvedMethod Bcl(string owner, byte[] signature)
    {
        using var pe = new PEReader(Synthesize(signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == ".ctor");
        return MethodRefResolver.BclResolve(md, owner, ".ctor",
            md.GetMemberReference(handle).Signature, null, null, false, null, null)!;
    }

    private static byte[] Sig(int count, params byte[] ps)
    {
        var bytes = new byte[3 + ps.Length];
        bytes[0] = 0x20;   // DEFAULT|HAS_THIS
        bytes[1] = (byte)count;
        bytes[2] = 0x01;   // VOID
        Array.Copy(ps, 0, bytes, 3, ps.Length);
        return bytes;
    }

    private static byte[] ClassParam() => new byte[] { 0x12, 0x05 };

    private static MemoryStream Synthesize(byte[] signature, string? ns = null, string? typeName = null)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        _ = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Exception"));
        var typeRef = mdb.AddTypeReference(asmRef,
            mdb.GetOrAddString(ns ?? "System.IO"),
            mdb.GetOrAddString(typeName ?? "FileNotFoundException"));
        mdb.AddMemberReference(typeRef, mdb.GetOrAddString(".ctor"), mdb.GetOrAddBlob(signature));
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
