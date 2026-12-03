using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 206: 异常 (string,string[,Exception]) ctor 族的通用载体臂。
//
// 基线 450 中最大可解析簇: 11 个 System.*Exception owner 的
//   .ctor(string message, string second)
//   .ctor(string message, string second, Exception inner)
// 共 14 行 (FileNotFoundException/FileLoadException/BadImageFormatException/
// MissingField/MissingMember/MissingMethod/ObjectDisposed/DuplicateWaitObject/
// CryptographicException/CryptographicUnexpectedOperationException/
// MissingSatelliteAssembly)。
//
// net48 语义依据 (reference/netcore .../System.Private.CoreLib):
//   FileNotFoundException(string message, string fileName)      -> base(message); FileName = fileName
//   FileLoadException(string message, string fileName)         -> base(message); FileName = fileName
//   BadImageFormatException(string message, string fileName)   -> base(message); _fileName = fileName
//   MissingFieldException(string className, string fieldName)  -> base(message ?? default)
//   MissingMemberException(string className, string memberName)-> base(message ?? default)
//   MissingMethodException(string className, string methodName)-> base(message ?? default)
//   ObjectDisposedException(string objectName, string message) -> base(message ?? default)
//   DuplicateWaitObjectException(string parameterName, string message)
//   CryptographicException(string format, string insert)       -> base(string.Format(format, insert))
//   CryptographicUnexpectedOperationException(string message, string insert) [net48]
//   MissingSatelliteAssemblyException(string message, string cultureName)
//
// 本模型不携带第二个字符串字段 (FileName/className/cultureName/format-insert)，
// 按已声明偏离丢弃；保留 Message + InnerException + 该类型的默认 _HResult
// (il2cpp_exception_default_hresult_for_type(owner))。槽位约定与轮205 相同:
//   icall ParamCount=4, 槽 (self, message, second, inner), ArgOrder 放 IL 实参,
//   末位字面量携带类型名常量供 runtime 查表 HResult。
public class MethodMapTestsExceptionSecondArg206
{
    private const string Entry = "il2cpp::runtime::icall_exception_ctor_second_arg";

    [Theory]
    [InlineData("System.IO.FileNotFoundException")]
    [InlineData("System.IO.FileLoadException")]
    [InlineData("System.BadImageFormatException")]
    [InlineData("System.MissingFieldException")]
    [InlineData("System.MissingMemberException")]
    [InlineData("System.MissingMethodException")]
    [InlineData("System.ObjectDisposedException")]
    [InlineData("System.DuplicateWaitObjectException")]
    [InlineData("System.Security.Cryptography.CryptographicException")]
    [InlineData("System.Security.Cryptography.CryptographicUnexpectedOperationException")]
    [InlineData("System.Resources.MissingSatelliteAssemblyException")]
    public void Resolve_TwoStringCtor_MapsToSecondArgEntry(string owner)
    {
        var r = Bcl(owner, Sig(2, 0x0E, 0x0E));
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(4, r.ParamCount);
        // (self, message, second, inner): second 槽收第二个字符串;inner 无 IL 源 -> -1。
        Assert.Equal(new[] { "", "s", "s", "" }, r.ParamTypeNames);
        Assert.Equal(new[] { 0, 1, 2, -1 }, r.ArgOrder);
        // 末位字面量 = owner 全名 (runtime 查类型默认 HResult)。
        Assert.NotNull(r.AppendLiterals);
        Assert.Equal(owner, r.AppendLiterals![0]);
    }

    [Theory]
    [InlineData("System.IO.FileNotFoundException")]
    [InlineData("System.IO.FileLoadException")]
    [InlineData("System.BadImageFormatException")]
    public void Resolve_TwoStringInnerCtor_MapsToSecondArgEntry(string owner)
    {
        var r = Bcl(owner, Sig(3, 0x0E, 0x0E).Concat(ClassParam()).ToArray());
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(4, r.ParamCount);
        Assert.Equal(new[] { "", "s", "s", "" }, r.ParamTypeNames);
        Assert.Equal(new[] { 0, 1, 2, 3 }, r.ArgOrder);
        Assert.NotNull(r.AppendLiterals);
        Assert.Equal(owner, r.AppendLiterals![0]);
    }

    // 反证: 非异常 owner 的同签名 ctor 不得被本臂捕获 (仍走 generated-name 路径)。
    [Fact]
    public void Resolve_NonExceptionOwner_SameShape_IsNotCaptured()
    {
        using var pe = new PEReader(Synthesize(Sig(2, 0x0E, 0x0E), "System.IO", "BinaryReader"));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == ".ctor");
        var r = MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>())!;
        Assert.NotEqual(Entry, r.CppName);
    }

    // 反证: 异常 owner 的 (string) 单参 ctor 保持既有 icall_exception_ctor_message。
    [Fact]
    public void Resolve_SingleStringCtor_KeepsMessageArm()
    {
        var r = Bcl("System.IO.FileNotFoundException", Sig(1, 0x0E));
        Assert.Equal("il2cpp::runtime::icall_exception_ctor_message", r.CppName);
    }

    // 反证: 异常 owner 的 (string, Exception) ctor 保持既有 message_inner 臂。
    [Fact]
    public void Resolve_StringInnerCtor_KeepsMessageInnerArm()
    {
        var r = Bcl("System.IO.FileNotFoundException", Sig(2, 0x0E).Concat(ClassParam()).ToArray());
        Assert.Equal("il2cpp::runtime::icall_exception_ctor_message_inner", r.CppName);
    }

    private static ResolvedMethod Bcl(string owner, byte[] signature)
    {
        using var pe = new PEReader(Synthesize(signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == ".ctor");
        return MethodRefResolver.BclResolve(md, owner, ".ctor",
            md.GetMemberReference(handle).Signature, null, null, false, null, null)!;
    }

    // instance void .ctor(...) -- header 0x20 (DEFAULT|HAS_THIS), count, ret.
    private static byte[] Sig(int count, params byte[] ps)
    {
        var bytes = new byte[3 + ps.Length];
        bytes[0] = 0x20;
        bytes[1] = (byte)count;
        bytes[2] = 0x01; // ELEMENT_TYPE_VOID
        Array.Copy(ps, 0, bytes, 3, ps.Length);
        return bytes;
    }

    // CLASS(0x12) + TypeDefOrRef coded index of the FIRST TypeRef row == 0x05。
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
