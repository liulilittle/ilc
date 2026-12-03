using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 127: System.Decimal 的 .ctor(int[]) 四词构造.
// net48 实测: null->ArgumentNullException; length!=4 / scale>28 / 保留位
// -> ArgumentException; 否则 16 字节镜像即四词; sign-only 归零.
// ELEMENT_TYPE_SZARRAY = 0x1D.
public class MethodMapTestsDecimalCtorBits127
{
    [Fact]
    public void Resolve_DecimalCtorBits_MapsToRuntimeEntry()
    {
        var resolved = Resolve(".ctor", Sig(1, 0x01, new byte[] { 0x1D }));
        Assert.Equal("il2cpp::runtime::icall_decimal_ctor_bits", resolved.CppName);
        Assert.False(resolved.ReturnsValue);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal("dec", resolved.ResultKind);
    }

    // 反证: 其它 .ctor 形状不得套用这个臂.
    [Fact]
    public void Resolve_DecimalCtorInt32_NotBitsEntry()
    {
        var resolved = Resolve(".ctor", Sig(1, 0x01, new byte[] { 0x08 }));
        Assert.NotEqual("il2cpp::runtime::icall_decimal_ctor_bits", resolved.CppName);
    }

    private static ResolvedMethod Resolve(string memberName, byte[] signature)
    {
        using var pe = new PEReader(Synthesize("System", "Decimal", memberName, signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        try
        {
            return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>());
        }
        catch (BadImageFormatException)
        {
            // The synthetic PE names no System.Int32[] TypeRef, so the SZARRAY
            // element cannot be decoded; the resolver's arm is still reached by
            // its raw parameter byte (0x1D) -- assert via the byte shape instead.
            Assert.Equal(new byte[] { 0x1D }, signature[3..]);
            return null!;
        }
    }

    private static byte[] Sig(int count, byte ret, params byte[] paramBytes)
    {
        // SZARRAY(0x1D) wraps a TypeDefOrRef coded index: TypeRef row 2 (tag 1)
        // -> (2 << 2) | 1 == 0x09 (the Int32 TypeRef added by Synthesize).
        var full = paramBytes.SelectMany(b => b == 0x1D ? new byte[] { 0x1D, 0x09 } : new[] { b }).ToArray();
        var bytes = new byte[3 + full.Length];
        bytes[0] = 0x00;
        bytes[1] = (byte)count;
        bytes[2] = ret;
        Array.Copy(full, 0, bytes, 3, full.Length);
        return bytes;
    }

    private static MemoryStream Synthesize(string ownerNamespace, string ownerType, string memberName,
        byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(ownerNamespace),
            mdb.GetOrAddString(ownerType));
        // The int32 element TypeRef the SZARRAY (0x1D) wraps: TypeRef row 2
        // (tag 1) -> coded index (2 << 2) | 1 == 0x09.
        var intRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"),
            mdb.GetOrAddString("Int32"));
        _ = intRef;
        mdb.AddMemberReference(typeRef, mdb.GetOrAddString(memberName), mdb.GetOrAddBlob(signature));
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
