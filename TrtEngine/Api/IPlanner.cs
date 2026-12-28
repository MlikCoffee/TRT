using System.Threading;

namespace TrtEngine
{
    /// <summary>纯规划入口：输入 PlanRequest，输出 PlanResult；不访问 NX/文件/UI。</summary>
    public interface IPlanner
    {
        PlanResult Plan(PlanRequest request, CancellationToken cancellationToken = default);
    }
}
