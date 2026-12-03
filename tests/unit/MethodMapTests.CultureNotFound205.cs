using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 205: System.Globalization.CultureNotFoundException 的构造函数形状。
//
// net48 (mscorlib) 声明的五个未映射重载:
//   .ctor(string paramName, string invalidCultureName)
//   .ctor(string message, int invalidCultureId, Exception innerException)
//   .ctor(string paramName, int invalidCultureId, string message)
//   .ctor(string message, string invalidCultureName, Exception innerException)
//   .ctor(string message, int invalidCultureId, string message)   [netcore 名]
// 语义依据: reference/netcore .../System/Globalization/CultureNotFoundException.cs
//   * (paramName, invalidCultureName): base(message ?? DefaultMessage, paramName)
//     + _invalidCultureName; Message 再追加 CRLF + "{name} 是无效的区域性标识符。"
//   * (message, invalidCultureId, inner): _invalidCultureId; FormattedInvalidCultureId
//     = "{id} (0x{id:x4})"
//   * (paramName, invalidCultureId, message): base(message ?? Default, paramName)
//     + _invalidCultureId
//
// 探针 --diag (BclResolve, mscorlib 4.0.30319) 实测五条缺口的 RawSignature:
//   ps=[0x0E,0x0E]        -> (paramName, invalidCultureName)
//   ps=[0x0E,0x08,0x0E]   -> (paramName, id, message)
//   ps=[0x0E,0x08,0x12]   -> (message, id, inner)
//   ps=[0x0E,0x0E,0x12]   -> (message, name, inner)
//   ps=[0x0E,0x0E,0x0E]   -> (message, name, message)  [id 版同 ps 时靠 paramTypes 区分]
public class MethodMapTestsCultureNotFound205
{
    private const string Entry = "il2cpp::runtime::icall_exception_ctor_culture_not_found";

    [Fact]
    public void Resolve_ParamNameAndCultureName_MapsToCultureNotFoundEntry()
    {
        var r = Bcl(Sig(2, 0x0E, 0x0E));
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(4, r.ParamCount);
        // 侧表槽位顺序 (self, message, paramName, inner) -- (paramName, name)
        // 把参数名放 paramName 槽（net48 的 base(message ?? default, paramName)），
        // 文化名丢弃。
        Assert.Equal(new[] { "", "s", "s", "" }, r.ParamTypeNames);
        Assert.Equal(new[] { 0, -1, 1, -1 }, r.ArgOrder);
    }

    [Fact]
    public void Resolve_MessageIdInner_MapsToCultureNotFoundEntry()
    {
        var r = Bcl(Sig(3, 0x0E, 0x08).Concat(ClassParam()).ToArray());
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(new[] { "", "s", "s", "" }, r.ParamTypeNames);
        Assert.Equal(new[] { 0, 1, -1, 3 }, r.ArgOrder);
    }

    [Fact]
    public void Resolve_ParamNameIdMessage_MapsToCultureNotFoundEntry()
    {
        // netcore 声明为 (message, id, message)；与 (paramName, id, message)
        // 同 ps 同解码文本，按前者解释：首串入 message 槽、尾串入 paramName 槽。
        var r = Bcl(Sig(3, 0x0E, 0x08, 0x0E));
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(new[] { "", "s", "s", "" }, r.ParamTypeNames);
        Assert.Equal(new[] { 0, 1, 3, -1 }, r.ArgOrder);
    }

    [Fact]
    public void Resolve_MessageNameInner_MapsToCultureNotFoundEntry()
    {
        var r = Bcl(Sig(3, 0x0E, 0x0E).Concat(ClassParam()).ToArray());
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(new[] { "", "s", "s", "" }, r.ParamTypeNames);
        Assert.Equal(new[] { 0, 1, -1, 3 }, r.ArgOrder);
    }

    [Fact]
    public void Resolve_MessageIdMessage_MapsToCultureNotFoundEntry()
    {
        // (message, int id, string message): 与 (paramName, id, message) 同 ps
        // [0x0E,0x08,0x0E]；netcore 只有前者（后者在 netcore 不存在），因此按
        // (message,id,message) 解释 —— 运行时把第 1 参当 message、第 3 参丢弃。
        var r = Bcl(Sig(3, 0x0E, 0x08, 0x0E));
        Assert.Equal(Entry, r.CppName);
    }

    [Fact]
    public void Resolve_MessageNameMessage_MapsToCultureNotFoundEntry()
    {
        // net48 mscorlib 的三字符串形式 (message, invalidCultureName, message)。
        var r = Bcl(Sig(3, 0x0E, 0x0E, 0x0E));
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(new[] { "", "s", "s", "" }, r.ParamTypeNames);
        Assert.Equal(new[] { 0, 1, 3, -1 }, r.ArgOrder);
    }

    // 反证: 已 resolved 的形状不得被新臂改写（回归保护）。
    [Fact]
    public void Resolve_PlainMessageCtor_KeepsExistingArm()
    {
        Assert.Equal("il2cpp::runtime::icall_exception_ctor_message",
            Bcl(Sig(1, 0x0E)).CppName);
    }

    [Fact]
    public void Resolve_MessageInnerCtor_KeepsExistingArm()
    {
        Assert.Equal("il2cpp::runtime::icall_exception_ctor_message_inner",
            Bcl(Sig(2, 0x0E).Concat(ClassParam()).ToArray()).CppName);
    }

    private static ResolvedMethod Bcl(byte[] signature)
    {
        using var pe = new PEReader(Synthesize(signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == ".ctor");
        return MethodRefResolver.BclResolve(md, "System.Globalization.CultureNotFoundException", ".ctor",
            md.GetMemberReference(handle).Signature, null, null, false, null, null)!;
    }

    // instance void .ctor(...) -- header 0x20 (DEFAULT|HAS_THIS), count, ret.
    // A CLASS parameter is emitted in FULL form: 0x12 + its TypeDefOrRef coded
    // index byte (the resolver's ReadParamByte consumes the handle). 直接用
    // 0x12 裸字节会让解码器把后续字节当句柄而抛 "kind ModuleDefinition"。
    private static byte[] Sig(int count, params byte[] ps)
    {
        var bytes = new byte[3 + ps.Length];
        bytes[0] = 0x20;
        bytes[1] = (byte)count;
        bytes[2] = 0x01; // ELEMENT_TYPE_VOID
        Array.Copy(ps, 0, bytes, 3, ps.Length);
        return bytes;
    }

    // CLASS(0x12) + TypeDefOrRef coded index of the FIRST TypeRef row:
    // (row << 2) | tag(1) == 0x05. Used for the System.Exception parameter.
    private static byte[] ClassParam() => new byte[] { 0x12, 0x05 };

    private static MemoryStream Synthesize(byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        // The CLASS-parameter TypeRef (System.Exception) must exist BEFORE the
        // owner row, so its coded index is (row 1 << 2) | tag 1 == 0x05.
        _ = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Exception"));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System.Globalization"),
            mdb.GetOrAddString("CultureNotFoundException"));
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
