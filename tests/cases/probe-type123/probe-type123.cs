using System;

namespace Cases
{
    // probe-type123 -- System.Type 的 6 条 core unmapped 面:
    //   ToString / GetHashCode / get_MemberType / get_DeclaringType /
    //   get_ReflectedType / get_UnderlyingSystemType
    // 全部记录 host-invariant 的形状/常量; 哈希只比一致性(不比原始值,
    // net48 RuntimeType 哈希与运行时 string 哈希数值不同)。
    public static class ProbeType123
    {
        public static void Main()
        {
            Type t = typeof(int);
            Console.WriteLine("tostr=" + t.ToString());
            Console.WriteLine("hash_eq=" + (t.GetHashCode() == t.GetHashCode()));
            Console.WriteLine("hash_diff=" + (typeof(int).GetHashCode() != typeof(string).GetHashCode()));
            Console.WriteLine("member=" + (int)t.MemberType);
            Console.WriteLine("decl_null=" + (t.DeclaringType == null));
            Console.WriteLine("under_eq=" + object.ReferenceEquals(t, t.UnderlyingSystemType));
            Console.WriteLine("under_name=" + t.UnderlyingSystemType.Name);
            Console.WriteLine("nested_member=" + (int)typeof(ProbeType123.N).MemberType);
            Console.WriteLine("nested_decl=" + typeof(ProbeType123.N).DeclaringType.Name);
        }

        public class N { }
    }
}
