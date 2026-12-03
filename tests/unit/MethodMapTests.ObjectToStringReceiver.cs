using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// boxops/boxdeep2 (G2 batch, wheel 229): Object::ToString on tracked boxed
// receivers. The boundary:
//   * "System.UInt32" -- a boxed `uint` local whose constant value type the
//     fold tracks. Missing from the boxed-primitive receiver list the whole
//     method folded to LOUD ("not transpiled: Cases.BoxOps::Main").
//   * "System.Type" -- `o.GetType().ToString()`: il2cpp_object_get_type
//     returns the full-name STRING and the fold tracks the receiver as
//     System.Type. The Type VALUE is its full name (TryMapReflect ToString
//     identity, MethodMap.Type.cs:591), so the Object-arm must be identity.
// These are tracked-receiver arms in TryMapObject -- synthesized MemberRef
// + Resolve(..., receiverType) shape (MethodMapTests.Collections precedent).
public class MethodMapTestsObjectToStringReceiver
{
    [Theory]
    [InlineData("System.UInt32", "il2cpp::runtime::icall_object_to_string")]
    [InlineData("System.Int32", "il2cpp::runtime::icall_object_to_string")]
    [InlineData("System.UInt64", "il2cpp::runtime::icall_object_to_string")]
    public void Resolve_BoxedPrimitiveToString_MapsToObjectToString(string receiverType, string expected)
    {
        var resolved = ResolveToString("System.Object", receiverType);

        Assert.Equal(expected, resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.True(resolved.ReturnsValue);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal(0, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_TypeReceiverToString_IsIdentity()
    {
        var resolved = ResolveToString("System.Object", "System.Type");

        // Type VALUE is the full-name string; ToString is the receiver itself.
        Assert.Equal(ResolvedMethod.IdentityMarker, resolved.CppName);
        Assert.True(resolved.ReturnsRef);
    }

    [Fact]
    public void Resolve_NullReceiverToString_UsesHintlessArm()
    {
        // The receiver-less first pass must NOT hit the receiver-gated LOUD:
        // the b8sortcmp hintless arm answers icall_object_to_string.
        var resolved = ResolveToString("System.Object", null);

        Assert.Equal("il2cpp::runtime::icall_object_to_string", resolved.CppName);
    }

    // enumdeep3 (wheel 229): Object::ToString on an ENUM receiver splits on
    // the receiver shape. The constrained VALUE shape (enumdeep: ldloca +
    // constrained. E; callvirt Object::ToString) is an ADDRESS -- the
    // enumval param reads value__ through it. The BOXED-reference shape
    // (`Enum e = EInt.A; e.ToString()`) is an Il2CppObject* -- emitting
    // `.value__` on it is a C++ compile error, so it routes to
    // icall_object_to_string (whose klass dispatch reaches the boxed-enum
    // member-name renderer). A BCL enum receiver (name table) exercises both.
    [Fact]
    public void Resolve_BoxedBclEnumToString_MapsToObjectToString()
    {
        var resolved = ResolveToString("System.Object", "System.DayOfWeek", receiverIsAddress: false);

        Assert.Equal("il2cpp::runtime::icall_object_to_string", resolved.CppName);
        Assert.False(resolved.IsFictionalBclFallback);
    }

    [Fact]
    public void Resolve_ConstrainedBclEnumToString_MapsToEnumToString()
    {
        var resolved = ResolveToString("System.Object", "System.DayOfWeek", receiverIsAddress: true);

        Assert.Equal("il2cpp::runtime::il2cpp_enum_to_string", resolved.CppName);
        Assert.Equal(new[] { "enumval" }, resolved.ParamTypeNames);
        Assert.False(resolved.IsFictionalBclFallback);
    }

    //--------------------------------------------------------------------------
    // boxwire3/convtostr1 (wheel 563): boxed value-type receivers reached
    // through `string.Format("{0}", dt)` / `((object)dt).ToString()` /
    // `List<object> { dt }` -- the receiver tracks as the VALUE type and the
    // boxed whitelist routes to the klass dispatch (valuesemantics.cpp has
    // DateTime/TimeSpan/Guid arms). Nullable (boxed-object representation)
    // routes to il2cpp_nullable_to_string ("" / the value's text). A VALUE
    // ADDRESS DateTime keeps the value-width icall (dt precedent -- the
    // klass dispatch would read the object header as the payload).
    //--------------------------------------------------------------------------
    [Theory]
    [InlineData("System.DateTime", "il2cpp::runtime::icall_object_to_string")]
    [InlineData("System.TimeSpan", "il2cpp::runtime::icall_object_to_string")]
    [InlineData("System.Guid", "il2cpp::runtime::icall_object_to_string")]
    public void Resolve_BoxedValueTypeToString_MapsToObjectToString(string receiverType, string expected)
    {
        var resolved = ResolveToString("System.Object", receiverType, receiverIsAddress: false);

        Assert.Equal(expected, resolved.CppName);
        Assert.False(resolved.IsFictionalBclFallback);
    }

    [Theory]
    [InlineData("System.Nullable`1_int", "il2cpp::runtime::il2cpp_nullable_to_string")]
    [InlineData("System.Nullable`1_double", "il2cpp::runtime::il2cpp_nullable_to_string")]
    public void Resolve_BoxedNullableToString_MapsToNullableToString(string receiverType, string expected)
    {
        var resolved = ResolveToString("System.Object", receiverType, receiverIsAddress: false);

        Assert.Equal(expected, resolved.CppName);
        Assert.False(resolved.IsFictionalBclFallback);
    }

    [Fact]
    public void Resolve_AddressDateTimeToString_MapsToDateTimeIcall()
    {
        // constrained value-slot (ldloca) DateTime: the address arm keeps the
        // value-width icall (deref:dt) -- never the klass dispatch (which
        // would read the box header as the payload).
        var resolved = ResolveToString("System.Object", "System.DateTime", receiverIsAddress: true);

        Assert.Equal("il2cpp::runtime::icall_datetime_to_string", resolved.CppName);
        Assert.Equal(new[] { "deref:dt" }, resolved.ParamTypeNames);
    }

    //--------------------------------------------------------------------------
    // Helpers -- synthetic Object::ToString MemberRef + resolved with receiver
    // hint (the MethodMapTests.Collections ResolveInterface shape).
    //--------------------------------------------------------------------------
    private static ResolvedMethod ResolveToString(string ownerName, string? receiverType, bool receiverIsAddress = false)
    {
        using var reader = new PEReader(Synthesize(ownerName));
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == "ToString");
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            receiverType, receiverIsAddress, null, null);
    }

    private static MemoryStream Synthesize(string ownerName)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var objRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Object"));
        // ToString(): header 0x20 (HAS_THIS/instance), 0 params, ret 0x0E string.
        mdb.AddMemberReference(objRef, mdb.GetOrAddString("ToString"),
            mdb.GetOrAddBlob(new byte[] { 0x20, 0x00, 0x0E }));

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