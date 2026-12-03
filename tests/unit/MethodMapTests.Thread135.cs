using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 135: System.Threading.Thread -- the 21 members the core-publicapi gate
// reported unmapped. net48 contract measured on .NET Framework 4.8 (c135
// t1/t2/t3/t4/t6); the runtime side is documented in threadobj.h /
// cultureinfo.h and the difftest probe is probe-thread135.
public class MethodMapTestsThread135
{
    [Theory]
    [InlineData("Abort", new byte[] { 0x00, 0x00, 0x02 }, "il2cpp::runtime::icall_threadobj_abort")]
    [InlineData("Suspend", new byte[] { 0x00, 0x00, 0x02 }, "il2cpp::runtime::icall_threadobj_suspend")]
    [InlineData("Resume", new byte[] { 0x00, 0x00, 0x02 }, "il2cpp::runtime::icall_threadobj_resume")]
    [InlineData("GetCompressedStack", new byte[] { 0x00, 0x00, 0x12, 0x05 }, "il2cpp::runtime::icall_threadobj_get_compressed_stack")]
    [InlineData("get_ExecutionContext", new byte[] { 0x00, 0x00, 0x12, 0x05 }, "il2cpp::runtime::icall_threadobj_get_execution_context")]
    public void Resolve_InstanceMembers(string name, byte[] sig, string expected)
    {
        var m = ResolveMember(Synthesize("Thread", name, sig), name);
        Assert.Equal(expected, m.CppName);
        Assert.True(m.IsInstance);
    }

    [Theory]
    [InlineData("ResetAbort", "il2cpp::runtime::icall_threadobj_reset_abort")]
    [InlineData("get_CurrentContext", "il2cpp::runtime::icall_thread_current_context")]
    [InlineData("get_CurrentPrincipal", "il2cpp::runtime::icall_thread_get_current_principal")]
    public void Resolve_StaticMembers(string name, string expected)
    {
        var sig = new byte[] { 0x00, 0x00, 0x12, 0x05 };
        var m = ResolveMember(Synthesize("Thread", name, sig), name);
        Assert.Equal(expected, m.CppName);
        Assert.False(m.IsInstance);
    }

    [Fact]
    public void Resolve_AbortWithState()
    {
        var m = ResolveMember(Synthesize("Thread", "Abort", new byte[] { 0x00, 0x01, 0x01, 0x1C }), "Abort");
        Assert.Equal("il2cpp::runtime::icall_threadobj_abort_reason", m.CppName);
    }

    [Fact]
    public void Resolve_SetCompressedStack()
    {
        var m = ResolveMember(Synthesize("Thread", "SetCompressedStack",
            new byte[] { 0x00, 0x01, 0x01, 0x12, 0x05 }), "SetCompressedStack");
        Assert.Equal("il2cpp::runtime::icall_threadobj_set_compressed_stack", m.CppName);
    }

    [Theory]
    [InlineData("get_CurrentCulture", "il2cpp::runtime::icall_thread_get_current_culture")]
    [InlineData("get_CurrentUICulture", "il2cpp::runtime::icall_thread_get_current_ui_culture")]
    public void Resolve_CultureGetters_Instance(string name, string expected)
    {
        var m = ResolveMember(Synthesize("Thread", name, new byte[] { 0x00, 0x00, 0x12, 0x05 }), name);
        Assert.Equal(expected, m.CppName);
        Assert.True(m.IsInstance);
    }

    [Theory]
    [InlineData("set_CurrentCulture", "il2cpp::runtime::icall_thread_set_current_culture")]
    [InlineData("set_CurrentUICulture", "il2cpp::runtime::icall_thread_set_current_ui_culture")]
    public void Resolve_CultureSetters_Instance(string name, string expected)
    {
        var m = ResolveMember(Synthesize("Thread", name, new byte[] { 0x00, 0x01, 0x01, 0x12, 0x05 }), name);
        Assert.Equal(expected, m.CppName);
        Assert.True(m.IsInstance);
    }

    [Fact]
    public void Resolve_SetCurrentPrincipal_Static()
    {
        var m = ResolveMember(Synthesize("Thread", "set_CurrentPrincipal",
            new byte[] { 0x00, 0x01, 0x01, 0x12, 0x05 }), "set_CurrentPrincipal");
        Assert.Equal("il2cpp::runtime::icall_thread_set_current_principal", m.CppName);
        Assert.False(m.IsInstance);
    }

    private static ResolvedMethod ResolveMember(MemoryStream pe, string memberName)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            null, false, null, null);
    }

    private static MemoryStream Synthesize(string typeName, string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System.Threading"),
            mdb.GetOrAddString(typeName));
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
