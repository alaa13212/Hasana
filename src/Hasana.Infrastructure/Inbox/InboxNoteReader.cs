using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxNoteReader(HasanaDbContext db, IRichText richText) : IInboxNoteReader
{
    private const int NOTE_LENGTH = 150;

    public async Task<IReadOnlyDictionary<long, string>> ReadAsync(IReadOnlyList<InboxItem> items, CancellationToken cancellationToken)
    {
        Dictionary<long, Written> written = items.Where(item => item.Said is not null).ToDictionary(item => item.Id, item => new Written(item.Said!));
        foreach ((long itemId, Written answer) in await ReadDecisionWordsAsync(items, cancellationToken))
            written[itemId] = answer;

        List<KeyValuePair<long, Written>> told = written.ToList();
        IReadOnlyList<string> starts = await richText.ExcerptAsync(told.Select(note => new ExcerptSource(note.Value.Words, [])).ToList(), NOTE_LENGTH, cancellationToken);
        Dictionary<long, string> notes = told.Zip(starts, (note, start) => (note.Key, Note: note.Value.WithStart(start))).ToDictionary(note => note.Key, note => note.Note);
        foreach ((long itemId, string? reason) in await db.ReadReasonsAsync(items.Where(item => item.Kind.HasReason()).Select(item => item.Id).ToArray(), GivenReasonExtensions.REASONED, cancellationToken))
            notes[itemId] = (reason ?? string.Empty).Trim().CutTo(NOTE_LENGTH);

        return notes.Where(note => note.Value.Length > 0).ToDictionary();
    }

    /// <summary>Of those of <paramref name="items" /> that tell of an answer to a Decision request or of a mention in one, the words they tell of, by the item's id.</summary>
    private async Task<Dictionary<long, Written>> ReadDecisionWordsAsync(IReadOnlyList<InboxItem> items, CancellationToken cancellationToken)
    {
        Dictionary<long, InboxItem> told = items.Where(item => item.MentionPlace == MentionPlace.Decision || IsAnswer(item.Kind)).ToDictionary(item => item.Id);
        if (told.Count == 0)
            return [];

        long[] itemIds = told.Keys.ToArray();
        var rounds = await db.InboxItemDecisionRounds.AsNoTracking().Where(link => itemIds.Contains(link.InboxItemId)).OrderBy(link => link.DecisionRoundId)
            .Select(link => new { link.InboxItemId, link.DecisionRound.Context, link.DecisionRound.Answer, Picked = link.DecisionRound.Options.Where(option => option.IsChosen).Select(option => option.Name).FirstOrDefault() })
            .ToListAsync(cancellationToken);
        return rounds.GroupBy(round => round.InboxItemId).Select(linked => linked.First()).ToDictionary(round => round.InboxItemId, round => told[round.InboxItemId] switch
        {
            { MentionPlace: null } => new Written(round.Answer, round.Picked),
            { IsMentionedInAnswer: true } => new Written(round.Answer),
            _ => new Written(round.Context),
        });
    }

    private static bool IsAnswer(NoticeKind kind) => kind is NoticeKind.DecisionMade or NoticeKind.DecisionRevisionAsked or NoticeKind.ProposalDeclined;

    /// <summary>The Rich text a person wrote, with the name of the option they picked, if any.</summary>
    private readonly record struct Written(string Words, string? Picked = null)
    {
        /// <summary>The note that starts the text with <paramref name="start" />, after the option.</summary>
        public string WithStart(string start) => Picked is null ? start : start.Length == 0 ? Picked : $"{Picked.Isolated()}: {start}";
    }
}
