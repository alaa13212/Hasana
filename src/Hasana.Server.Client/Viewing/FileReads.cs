using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Viewing;

/// <summary>Asks the server about the file with <paramref name="attachmentId" />, open in the Attachment viewer, until the reader leaves it.</summary>
internal sealed class FileReads(long attachmentId, TimeProvider clock, ILogger logger) : IDisposable
{
    private readonly CancellationTokenSource _left = new();

    /// <summary>What the file is read as, as the log names it.</summary>
    public required string What { get; init; }

    /// <summary>How long one read may take.</summary>
    public required TimeSpan Limit { get; init; }

    /// <summary>Whether the reader left the file.</summary>
    public bool IsLeft => _left.IsCancellationRequested;

    /// <summary>Leaves the file, which ends a read under way.</summary>
    public void Dispose()
    {
        _left.Cancel();
        _left.Dispose();
    }

    /// <summary>What <paramref name="read" /> answers for the file; a failure is logged.</summary>
    public async Task<FileReading<TAnswer>> ReadAsync<TAnswer>(Func<long, CancellationToken, Task<TAnswer>> read) where TAnswer : class
    {
        if (IsLeft)
            return new FileReading<TAnswer>(FileReadOutcome.Left);

        using CancellationTokenSource limit = new(Limit, clock);
        using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, _left.Token);
        try
        {
            return new FileReading<TAnswer>(FileReadOutcome.Answered, await read(attachmentId, either.Token).WaitAsync(either.Token));
        }
        catch (Exception) when (IsLeft)
        {
            return new FileReading<TAnswer>(FileReadOutcome.Left);
        }
        catch (RefusedException)
        {
            return new FileReading<TAnswer>(FileReadOutcome.Refused);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Attachment viewer: reading AttachmentId={AttachmentId} as {What} failed or timed out.", attachmentId, What);
            return new FileReading<TAnswer>(FileReadOutcome.Failed);
        }
    }
}
