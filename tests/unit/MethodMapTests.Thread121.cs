using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 121: System.Threading.Thread 的 5 条 core unmapped 面单元断言。
//   get_ApartmentState  -> icall_threadobj_get_apartment_state_native
//   set_ApartmentState  -> icall_threadobj_set_apartment_state_public
//   GetDomain           -> icall_appdomain_get_current_domain
//   GetDomainID         -> icall_appdomain_get_id
//   GetHashCode         -> icall_threadobj_get_managed_thread_id
// 另加 Object 臂的 receiver-hinted 重解析断言: csc 把 Thread.GetHashCode
// 发成 callvirt System.Object::GetHashCode, 故 tracked Thread receiver 必须
// 命中 managedId 而非 object 的 klass 哈希。
public class MethodMapThread121Tests
{
    private static readonly byte[] SigApartmentState = { 0x00, 0x00, 0x11, 0x05 };
    private static readonly byte[] SigSetApartmentState = { 0x00, 0x01, 0x01, 0x11, 0x05 };
    private static readonly byte[] SigClassReturn = { 0x00, 0x00, 0x12, 0x05 };

    [Fact]
    public void Resolve_Thread_get_ApartmentState_MapsToNative()
    {
        var m = ResolveMember(Synthesize("System.Threading", "Thread", "get_ApartmentState", SigApartmentState), "get_ApartmentState");
        Assert.Equal("il2cpp::runtime::icall_threadobj_get_apartment_state_native", m.CppName);
        Assert.True(m.IsInstance);
        Assert.True(m.ReturnsValue);
    }

    [Fact]
    public void Resolve_Thread_set_ApartmentState_MapsToPublic()
    {
        var m = ResolveMember(Synthesize("System.Threading", "Thread", "set_ApartmentState", SigSetApartmentState), "set_ApartmentState");
        Assert.Equal("il2cpp::runtime::icall_threadobj_set_apartment_state_public", m.CppName);
        Assert.True(m.IsInstance);
        Assert.False(m.ReturnsValue);
        Assert.Equal(1, m.ParamCount);
    }

    [Fact]
    public void Resolve_Thread_GetDomain_MapsToAppDomainSingleton()
    {
        var m = ResolveMember(Synthesize("System.Threading", "Thread", "GetDomain", SigClassReturn), "GetDomain");
        Assert.Equal("il2cpp::runtime::icall_appdomain_get_current_domain", m.CppName);
        Assert.False(m.IsInstance);
        Assert.True(m.ReturnsValue);
        Assert.Equal("System.AppDomain", m.ReturnTypeName);
    }

    [Fact]
    public void Resolve_Thread_GetDomainID_MapsToDefaultDomainId()
    {
        var m = ResolveMember(Synthesize("System.Threading", "Thread", "GetDomainID", Sig(0x08)), "GetDomainID");
        Assert.Equal("il2cpp::runtime::icall_appdomain_get_id", m.CppName);
        Assert.False(m.IsInstance);
        Assert.True(m.ReturnsValue);
    }

    [Fact]
    public void Resolve_Thread_GetHashCode_MapsToManagedThreadId()
    {
        var m = ResolveMember(Synthesize("System.Threading", "Thread", "GetHashCode", Sig(0x08)), "GetHashCode");
        Assert.Equal("il2cpp::runtime::icall_threadobj_get_managed_thread_id", m.CppName);
        Assert.True(m.IsInstance);
        Assert.True(m.ReturnsValue);
    }

    // csc 把 `thread.GetHashCode()` 发成 parent=System.Object 的 callvirt,
    // 所以 tracked Thread receiver 走的是 Object 臂的 receiver-hinted 判定。
    [Fact]
    public void Resolve_Object_GetHashCode_OnThreadReceiver_MapsToManagedThreadId()
    {
        var m = ResolveMember(Synthesize("System", "Object", "GetHashCode", Sig(0x08)),
            "GetHashCode", receiverType: "System.Threading.Thread");
        Assert.Equal("il2cpp::runtime::icall_threadobj_get_managed_thread_id", m.CppName);
        Assert.True(m.IsInstance);
        Assert.True(m.ReturnsValue);
    }

    // 反证: 非 Thread receiver 仍走 Object 默认臂。
    [Fact]
    public void Resolve_Object_GetHashCode_OnObjectReceiver_StaysObjectHash()
    {
        var m = ResolveMember(Synthesize("System", "Object", "GetHashCode", Sig(0x08)),
            "GetHashCode", receiverType: "System.Object");
        Assert.Equal("il2cpp::runtime::icall_object_get_hash_code", m.CppName);
    }

    private static ResolvedMethod ResolveMember(MemoryStream pe, string memberName, string? receiverType = null)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            receiverType, false, receiverType);
    }

    private static byte[] Sig(byte ret, params byte[] ps)
    {
        var bytes = new byte[3 + ps.Length];
        bytes[0] = 0x00;
        bytes[1] = (byte)ps.Length;
        bytes[2] = ret;
        Array.Copy(ps, 0, bytes, 3, ps.Length);
        return bytes;
    }

    private static MemoryStream Synthesize(string ns, string typeName, string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(ns), mdb.GetOrAddString(typeName));
        mdb.AddMemberReference(typeRef, mdb.GetOrAddString(memberName), mdb.GetOrAddBlob(signature));
        return Serialize(mdb);
    }

    private static MemoryStream Serialize(MetadataBuilder mdb)
    {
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
