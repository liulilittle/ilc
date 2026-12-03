//------------------------------------------------------------------------------
// MethodMap.EmitTypes -- System.Reflection.Emit builder surface (batch 167
// AOT sync-completion model): TypeBuilder / ModuleBuilder / GenericTypeParameterBuilder
// / AssemblyBuilder / EnumBuilder require a dynamic assembly load context and
// runtime codegen that do not exist in this AOT model. All LOUD NotSupportedException
// — a phantom generated-name call would never link, and silently returning a
// wrong Type/Assembly would corrupt the reflection identity contract.
// Owners: System.Reflection.Emit.{TypeBuilder,ModuleBuilder,GenericTypeParameterBuilder,
//         AssemblyBuilder,EnumBuilder}, System._AppDomain,
//         System.Globalization.{DateTimeFormatInfo,Calendar,CompareInfo},
//         System.Runtime.InteropServices.{Marshal,_Assembly,_MethodInfo,_ConstructorInfo}
// (globalization/interop surface not modelable without runtime loader/reflection)
//------------------------------------------------------------------------------
namespace Il2Cpp.Transpiler.Emit
{
    public static partial class MethodRefResolver
    {
        private static ResolvedMethod? TryMapEmitTypes(string owner, string name, byte[] ps, int count,
            byte[]? genArgs, string? receiverType, bool receiverIsAddress,
            string? arg0Type, string? arg1Type)
        {
            throw new NotSupportedException(
                $"LOUD whitelist (no dynamic assembly load context / no runtime codegen / " +
                $"no globalization loader / no interop marshaling): {owner}::{name} -- " +
                "the AOT synchronous-completion model cannot represent these ops " +
                "[Reference Source mscorlib/system/reflection/emit/typebuilder.cs]");
        }
    }
}
