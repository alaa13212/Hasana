using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Mentions;

/// <summary>The Mentions people put into the descriptions of tasks, projects and goals, held until their writer leaves the text.</summary>
internal interface IDescriptionMentions
{
    /// <summary>Holds what a save adds to and takes out of the Mentions of a description, within the open change; settles at once those added by an Agent or by an Actor that is no person.</summary>
    Task HoldAsync(DescriptionWriting writing, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the people and teams the caller put into the description of <paramref name="item" /> and that it still mentions; for a task, also makes those people
    ///     Followers and relates the tasks. Each Mention settles once, and one taken out before does nothing.
    /// </summary>
    Task SettleAsync(DescribedItem item, CancellationToken cancellationToken);

    /// <summary>Settles as <see cref="SettleAsync" /> and forgets the caller's writing once some minutes passed since their last save; until then it waits again.</summary>
    Task EndAsync(DescribedItem item, CancellationToken cancellationToken);
}
