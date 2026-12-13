using Hasana.Application.Attachments;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IAttachmentService" /> that records what is added and taken off.</summary>
internal sealed class StubAttachmentService : IAttachmentService
{
    public const long SIZE_LIMIT = 10 * 1024 * 1024;

    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<NewLinkForm> Links { get; } = new();

    public List<long> Removed { get; } = new();

    public Task<long> GetSizeLimitAsync(CancellationToken cancellationToken) => Task.FromResult(SIZE_LIMIT);

    public Task<long> AddLinkAsync(NewLinkForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Links.Add(form);
        return Task.FromResult((long)Links.Count);
    }

    public Task RemoveAsync(long attachmentId, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Removed.Add(attachmentId);
        return Task.CompletedTask;
    }

    private void RefuseIfSet()
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);
    }
}
