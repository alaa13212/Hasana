using Hasana.Domain.Tasks;

namespace Hasana.Domain.Extensions;

public static class WorkStatusExtensions
{
    /// <summary>Whether the status closes a task: Done, Approved or Rejected.</summary>
    public static bool IsClosed(this WorkStatus status) => status is WorkStatus.Done or WorkStatus.Approved or WorkStatus.Rejected;
}
