using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;

namespace Hasana.Server.Apis.Tests;

/// <summary>A notice channel that keeps what it was asked to deliver, as a Slack or email digest channel would receive it.</summary>
public sealed class RecordingNoticeChannel : INoticeChannel
{
    private readonly List<(Notice Notice, string[] Recipients)> _delivered = new();

    public IReadOnlyList<(Notice Notice, string[] Recipients)> Delivered
    {
        get
        {
            lock (_delivered)
                return _delivered.ToList();
        }
    }

    public Task DeliverAsync(Notice notice, IReadOnlyList<Person> recipients, CancellationToken cancellationToken)
    {
        lock (_delivered)
            _delivered.Add((notice, recipients.Select(person => $"{person.Name}:{person.Language.Code}").ToArray()));

        return Task.CompletedTask;
    }
}
