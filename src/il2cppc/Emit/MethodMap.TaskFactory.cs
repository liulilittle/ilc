//------------------------------------------------------------------------------
// MethodMap.TaskFactory -- System.Threading.Tasks.TaskFactory minimal surface
// (batch 167 sync-completion model): every TaskFactory member requires a
// scheduler / thread pool / continuation capture that the minimal model does
// not provide. All LOUD NotSupportedException — a phantom generated-name call
// would never link, and silently mapping to a completed task would corrupt
// the async/APM contract.
//------------------------------------------------------------------------------
namespace Il2Cpp.Transpiler.Emit
{
    public static partial class MethodRefResolver
    {
        private static ResolvedMethod? TryMapTaskFactory(string owner, string name, byte[] ps, int count,
            byte[]? genArgs, string? receiverType, bool receiverIsAddress,
            string? arg0Type, string? arg1Type)
        {
            switch (name)
            {
                case ".ctor":
                    throw new NotSupportedException(
                        $"LOUD whitelist (no scheduler / thread pool): {owner}::{name} -- " +
                        "the synchronous-completion model cannot represent a TaskFactory with a scheduler " +
                        "[Reference Source mscorlib/system/threading/tasks/taskfactory.cs]");
                case "ContinueWhenAll":
                case "ContinueWhenAny":
                    throw new NotSupportedException(
                        $"LOUD whitelist (no scheduler / continuation capture): {owner}::{name} -- " +
                        "the synchronous-completion model cannot represent continuation chaining " +
                        "[Reference Source mscorlib/system/threading/tasks/taskfactory.cs]");
                case "FromAsync":
                    throw new NotSupportedException(
                        $"LOUD whitelist (no scheduler / APM thread pool): {owner}::{name} -- " +
                        "the synchronous-completion model cannot represent APM-wrapped Tasks " +
                        "[Reference Source mscorlib/system/threading/tasks/taskfactory.cs]");
                case "StartNew":
                    throw new NotSupportedException(
                        $"LOUD whitelist (no scheduler / thread pool): {owner}::{name} -- " +
                        "the synchronous-completion model cannot represent deferred task creation " +
                        "[Reference Source mscorlib/system/threading/tasks/taskfactory.cs]");
                case "get_CancellationToken":
                case "get_ContinuationOptions":
                case "get_CreationOptions":
                case "get_Scheduler":
                    throw new NotSupportedException(
                        $"LOUD whitelist (no scheduler state): {owner}::{name} -- " +
                        "the synchronous-completion model has no scheduler to expose " +
                        "[Reference Source mscorlib/system/threading/tasks/taskfactory.cs]");
                default:
                    return null;
            }
        }
    }
}
