using Hasana.Application.Jobs;
using Hasana.Infrastructure.People;

namespace Hasana.Infrastructure.Mentions;

/// <summary>Settles the Mentions of a description whose writer stopped saving it, as made by them.</summary>
internal sealed class WritingEndHandler(IDescriptionMentions mentions, IChangeActor actor) : IJobHandler<WritingEnd>
{
    public Task HandleAsync(WritingEnd job, CancellationToken cancellationToken)
    {
        actor.RecordAs(job.WriterId);
        return mentions.EndAsync(job.Item, cancellationToken);
    }
}
