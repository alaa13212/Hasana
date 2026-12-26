using Hasana.RemoteService;

namespace Hasana.Application.DeviceCopies;

/// <summary>What a device that keeps copies of items for reading without a connection asks while it has one.</summary>
[RemoteService]
public interface IDeviceCopyService
{
    /// <summary>Which of the items copied on the device the caller may still read, and which of the teams they still triage for.</summary>
    Task<CopiedItems> GetReadableAsync(CopiedItems copied, CancellationToken cancellationToken);

    /// <summary>Those of the tasks that the caller may read, as each is now.</summary>
    Task<IReadOnlyList<CopiedTask>> GetTasksAsync(CopiedTasksQuery query, CancellationToken cancellationToken);
}
