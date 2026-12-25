using Hasana.Application.Refusals;
using Hasana.Application.PrivateNotes;
using Hasana.Domain.Comments;
using Hasana.Domain.PrivateNotes;

namespace Hasana.Infrastructure.RichText;

/// <summary>Writes the texts that save themselves, taking each save of an editor once. Its callers hold the item and save the change.</summary>
internal interface ISelfSavedTexts
{
    /// <summary>Writes <paramref name="written" /> as the description of <paramref name="item" />, unless that save or a later one of its editor was taken before.</summary>
    /// <exception cref="RefusedException"><see cref="Refusal.DescriptionChangedMeanwhile" /> when it waited and someone else wrote after what it was written over.</exception>
    Task<StandingText> DescribeAsync(IDescribed item, WrittenText written, CancellationToken cancellationToken);

    /// <summary>Gives <paramref name="note" /> the title of <paramref name="form" />, unless that save or a later one of its editor was taken before.</summary>
    Task<StandingText> RenameAsync(PrivateNote note, PrivateNoteTitleForm form, CancellationToken cancellationToken);
}
