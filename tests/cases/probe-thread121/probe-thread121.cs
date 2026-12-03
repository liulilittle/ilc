using System;
using System.Threading;

namespace Cases
{
    // probe-thread121 -- Thread 的 5 条 core unmapped 面:
    //   get_ApartmentState / set_ApartmentState (deprecated 属性访问器)
    //   GetHashCode (net48 == ManagedThreadId)
    //   GetDomain / GetDomainID (静态, == AppDomain.CurrentDomain / 1)
    // 全部记录 host-invariant 的形状/常量, net48 oracle 逐字节可比。
    public static class ProbeThread121
    {
        public static void Main()
        {
            Thread t = new Thread(delegate() { });
            Console.WriteLine("apt_unstarted=" + (int)t.ApartmentState);
            Console.WriteLine("apt_cur=" + (int)Thread.CurrentThread.ApartmentState);

            Thread c = Thread.CurrentThread;
            Console.WriteLine("hash_eq=" + (c.GetHashCode() == c.ManagedThreadId));
            Console.WriteLine("hash_pos=" + (c.GetHashCode() > 0 ? 1 : 0));
            Console.WriteLine("hash_stable=" + (c.GetHashCode() == c.GetHashCode()));

            Console.WriteLine("domain_notnull=" + (Thread.GetDomain() != null));
            Console.WriteLine("domain_id=" + Thread.GetDomain().Id);
            Console.WriteLine("domainid=" + Thread.GetDomainID());
            Console.WriteLine("domain_eq=" + object.ReferenceEquals(Thread.GetDomain(), AppDomain.CurrentDomain));
        }
    }
}
