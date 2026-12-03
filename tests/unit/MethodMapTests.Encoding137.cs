using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 137: System.Text.Encoding 剩余 10 条 unmapped 成员。net48 契约已用 c137 t1 实测；
// runtime 侧见 il2cpp_encoding.{h,cpp} 的 icall_encoding_* 家族。
public class MethodMapTestsEncoding137
{
    private static ResolvedMethod Resolve(string name, byte[] ps)
    {
        var pe = Synthesize("Encoding", name, ps);
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == name);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            null, false, null, null);
    }

    private static MemoryStream Synthesize(string owner, string name, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System.Text"),
            mdb.GetOrAddString(owner));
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

    [Theory]
    [InlineData("GetDecoder", new byte[] { 0x00, 0x00, 0x12, 0x05 },
        "il2cpp::runtime::icall_encoding_get_decoder")]
    [InlineData("GetEncoder", new byte[] { 0x00, 0x00, 0x12, 0x05 },
        "il2cpp::runtime::icall_encoding_get_encoder")]
    public void Resolve_DecoderEncoder_NoArg(string name, byte[] sig, string expected)
    {
        var m = Resolve(name, sig);
        Assert.Equal(expected, m.CppName);
        Assert.Equal(0, m.ParamCount);
        Assert.True(m.ReturnsRef);
    }

    [Fact]
    public void Resolve_GetEncodings()
    {
        var m = Resolve("GetEncodings", new byte[] { 0x00, 0x00, 0x12, 0x05 });
        Assert.Equal("il2cpp::runtime::icall_encoding_get_encodings", m.CppName);
        Assert.Equal(0, m.ParamCount);
        Assert.True(m.ReturnsRef);
    }

    [Fact]
    public void Resolve_RegisterProvider()
    {
        var m = Resolve("RegisterProvider", new byte[] { 0x00, 0x01, 0x01, 0x12, 0x05 });
        Assert.Equal("il2cpp::runtime::icall_encoding_register_provider", m.CppName);
        Assert.Equal(1, m.ParamCount);
        Assert.False(m.ReturnsValue);
    }

    [Theory]
    [InlineData("get_DecoderFallback", "il2cpp::runtime::icall_encoding_get_decoder_fallback")]
    [InlineData("get_EncoderFallback", "il2cpp::runtime::icall_encoding_get_encoder_fallback")]
    public void Resolve_FallbackGetters(string name, string expected)
    {
        var m = Resolve(name, new byte[] { 0x00, 0x00, 0x12, 0x05 });
        Assert.Equal(expected, m.CppName);
        Assert.Equal(0, m.ParamCount);
        Assert.True(m.ReturnsRef);
    }

    [Theory]
    [InlineData("set_DecoderFallback", "il2cpp::runtime::icall_encoding_set_decoder_fallback")]
    [InlineData("set_EncoderFallback", "il2cpp::runtime::icall_encoding_set_encoder_fallback")]
    public void Resolve_FallbackSetters(string name, string expected)
    {
        var m = Resolve(name, new byte[] { 0x00, 0x01, 0x01, 0x12, 0x05 });
        Assert.Equal(expected, m.CppName);
        Assert.Equal(1, m.ParamCount);
        Assert.False(m.ReturnsValue);
    }

    [Theory]
    [InlineData("GetEncoding", new byte[] { 0x00, 0x01, 0x12, 0x05, 0x08 },
        "il2cpp::runtime::icall_encoding_get_encoding_cp")]
    [InlineData("GetEncoding", new byte[] { 0x00, 0x01, 0x12, 0x05, 0x0E },
        "il2cpp::runtime::icall_encoding_get_encoding_by_name")]
    public void Resolve_GetEncoding_OneArg(string name, byte[] sig, string expected)
    {
        var m = Resolve(name, sig);
        Assert.Equal(expected, m.CppName);
        Assert.Equal(1, m.ParamCount);
        Assert.True(m.ReturnsRef);
    }

    [Theory]
    [InlineData("GetEncoding", new byte[] { 0x00, 0x03, 0x12, 0x05, 0x08, 0x12, 0x05, 0x12, 0x05 },
        "il2cpp::runtime::icall_encoding_get_encoding_cp")]
    [InlineData("GetEncoding", new byte[] { 0x00, 0x03, 0x12, 0x05, 0x0E, 0x12, 0x05, 0x12, 0x05 },
        "il2cpp::runtime::icall_encoding_get_encoding_by_name")]
    public void Resolve_GetEncoding_ThreeArgs(string name, byte[] sig, string expected)
    {
        var m = Resolve(name, sig);
        Assert.Equal(expected, m.CppName);
        Assert.Equal(3, m.ParamCount);
        Assert.True(m.ReturnsRef);
    }
}
