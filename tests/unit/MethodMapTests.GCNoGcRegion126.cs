using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 126: System.GC 的 NoGC-region + full-GC-notification 公共面.
// net48 实测契约 (oracle probe, .opencode/tmp/gc126):
//   TryStartNoGCRegion(1) -> True
//   第二次 TryStart(无 End) -> InvalidOperationException (AlreadyInProgress)
//   TryStart(1000, 2000) / (1000, -1) -> ArgumentOutOfRangeException
//   TryStart(2147483647) -> ArgumentOutOfRangeException (超过本机上限 100MiB)
//   EndNoGCRegion: 无 region -> InvalidOperationException; start 后 -> 正常
//   WaitForFullGCApproach/Complete(0/1/1000/-1) -> NotApplicable (1)
//   WaitForFullGCApproach/Complete(-2) -> ArgumentOutOfRangeException
// 全部 4 个 TryStart 重载与 4 个 Wait 重载走同一 runtime 入口.
public class MethodMapTestsGCNoGcRegion126
{
    [Theory]
    [InlineData(1, new byte[] { 0x0A },
        "il2cpp::runtime::icall_gc_try_start_no_gc_region")]
    [InlineData(2, new byte[] { 0x0A, 0x02 },
        "il2cpp::runtime::icall_gc_try_start_no_gc_region_disallow")]
    [InlineData(2, new byte[] { 0x0A, 0x0A },
        "il2cpp::runtime::icall_gc_try_start_no_gc_region_loh")]
    [InlineData(3, new byte[] { 0x0A, 0x0A, 0x02 },
        "il2cpp::runtime::icall_gc_try_start_no_gc_region_loh_disallow")]
    public void Resolve_TryStartNoGCRegion_MapsToOverloadEntry(int count, byte[] paramBytes, string cpp)
    {
        var resolved = Resolve("TryStartNoGCRegion", Sig(count, 0x02, paramBytes));
        Assert.Equal(cpp, resolved.CppName);
        Assert.True(resolved.ReturnsValue);
        Assert.Equal(count, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_EndNoGCRegion_MapsToStateAwareEntry()
    {
        var resolved = Resolve("EndNoGCRegion", Sig(0, 0x01));
        Assert.Equal("il2cpp::runtime::icall_gc_end_no_gc_region_public_with_state", resolved.CppName);
        Assert.False(resolved.ReturnsValue);
        Assert.Equal(0, resolved.ParamCount);
    }

    [Theory]
    [InlineData("WaitForFullGCApproach", 0, new byte[0])]
    [InlineData("WaitForFullGCApproach", 1, new byte[] { 0x08 })]
    [InlineData("WaitForFullGCComplete", 0, new byte[0])]
    [InlineData("WaitForFullGCComplete", 1, new byte[] { 0x08 })]
    public void Resolve_WaitForFullGC_MapsToStatusEntry(string name, int count, byte[] paramBytes)
    {
        var resolved = Resolve(name, Sig(count, 0x08, paramBytes));
        Assert.Equal("il2cpp::runtime::icall_gc_wait_for_full_gc_" + (name.Contains("Approach") ? "approach" : "complete"),
            resolved.CppName);
        Assert.True(resolved.ReturnsValue);
        Assert.Equal(count, resolved.ParamCount);
    }

    // 反证: 参数形状不在 net48 的四个重载内时不得套用这个臂.
    [Fact]
    public void Resolve_TryStartNoGCRegion_UnknownShape_NotMapped()
    {
        var resolved = Resolve("TryStartNoGCRegion", Sig(1, 0x02, new byte[] { 0x08 }));
        Assert.NotEqual("il2cpp::runtime::icall_gc_try_start_no_gc_region", resolved.CppName);
    }

    private static ResolvedMethod Resolve(string memberName, byte[] signature)
    {
        using var pe = new PEReader(Synthesize("System", "GC", memberName, signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>());
    }

    private static byte[] Sig(int count, byte ret, params byte[] paramBytes)
    {
        var bytes = new byte[3 + paramBytes.Length];
        bytes[0] = 0x00;
        bytes[1] = (byte)count;
        bytes[2] = ret;
        Array.Copy(paramBytes, 0, bytes, 3, paramBytes.Length);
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
