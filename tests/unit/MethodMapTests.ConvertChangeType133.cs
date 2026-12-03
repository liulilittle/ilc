using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 133: System.Convert.ChangeType -- the four overload shapes.
//
// Real net48 MemberRef signature blobs (STATIC, so no HAS_THIS bit):
//   (object, Type)                        00 02 1C 1C 12
//   (object, Type, IFormatProvider)       00 03 1C 1C 12 12
//   (object, TypeCode)                    00 02 1C 1C 11
//   (object, TypeCode, IFormatProvider)   00 03 1C 1C 11 12
// The 3-arg forms DROP the trailing provider (the runtime is invariant-only).
public class MethodMapTestsConvertChangeType133
{
    [Theory]
    [InlineData(new byte[] { 0x00, 0x02, 0x1C, 0x1C, 0x12, 0x05 }, "il2cpp::runtime::icall_convert_change_type", 2, new[] { "", "" })]
    [InlineData(new byte[] { 0x00, 0x03, 0x1C, 0x1C, 0x12, 0x05, 0x12, 0x05 }, "il2cpp::runtime::icall_convert_change_type", 3, new[] { "", "", "drop" })]
    [InlineData(new byte[] { 0x00, 0x02, 0x1C, 0x1C, 0x11, 0x05 }, "il2cpp::runtime::icall_convert_change_type_code", 2, new[] { "", "i" })]
    [InlineData(new byte[] { 0x00, 0x03, 0x1C, 0x1C, 0x11, 0x05, 0x12, 0x05 }, "il2cpp::runtime::icall_convert_change_type_code", 3, new[] { "", "i", "drop" })]
    public void Resolve_ChangeType_MapsToIcall(byte[] sig, string expected, int paramCount, string[] casts)
    {
        var r = ResolveMember(Synthesize("ChangeType", sig), "ChangeType");
        Assert.Equal(expected, r.CppName);
        Assert.False(r.IsInstance);
        Assert.True(r.ReturnsValue);
        Assert.True(r.ReturnsRef);
        Assert.Equal(paramCount, r.ParamCount);
        Assert.Equal(casts, r.ParamTypeNames);
        Assert.Equal("System.Object", r.ReturnTypeName);
    }

    private static ResolvedMethod ResolveMember(MemoryStream pe, string memberName)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            null, false, null, null);
    }

    private static MemoryStream Synthesize(string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Convert"));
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
