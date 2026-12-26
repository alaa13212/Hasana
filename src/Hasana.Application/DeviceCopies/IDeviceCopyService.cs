using Hasana.RemoteService;

namespace Hasana.Application.DeviceCopies;

/// <summary>What a device that keeps copies of items for reading without a connection asks once it has one again.</summary>
[RemoteService]
public interface IDeviceCopyService
{
    /// <summary>Which of the items copied on the device the caller may still read, and which of the teams they still triage for.</summary>
    Task<CopiedItems> GetReadableAsync(CopiedItems copied, CancellationToken cancellationToken);
}
