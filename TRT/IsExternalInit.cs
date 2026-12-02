// .NET Framework 4.8 没有 IsExternalInit，record / init 需要这个垫片
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit
    {
    }
}
