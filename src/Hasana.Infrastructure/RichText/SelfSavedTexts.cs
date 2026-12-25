using Hasana.Application.PrivateNotes;
using Hasana.Application.Refusals;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.PrivateNotes;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.RichText;

internal sealed class SelfSavedTexts(HasanaDbContext db, TimeProvider clock) : ISelfSavedTexts
{
    public async Task<StandingText> DescribeAsync(IDescribed item, WrittenText written, CancellationToken cancellationToken)
    {
        TakenSave? taken = await FindTakenAsync(written.Turn, cancellationToken);
        if (taken is not null && taken.Number >= written.Turn.Number)
            return new StandingText(item.Description, item.DescriptionVersion) { IsNewer = item.DescriptionVersion != taken.Version };

        if (written.Over is { } over && written.Text.Value != item.Description && taken?.Version != item.DescriptionVersion && !await IsStandingAsync(item, over, cancellationToken))
            throw new RefusedException(Refusal.DescriptionChangedMeanwhile);

        bool didChange = item.TryDescribe(written.Text);
        Record(taken, new TakenSave { EditorId = written.Turn.EditorId, Number = written.Turn.Number, Version = item.DescriptionVersion });
        return new StandingText(item.Description, item.DescriptionVersion) { DidChange = didChange };
    }

    public async Task<StandingText> RenameAsync(PrivateNote note, PrivateNoteTitleForm form, CancellationToken cancellationToken)
    {
        TakenSave? taken = await FindTakenAsync(form.Turn, cancellationToken);
        if (taken is not null && taken.Number >= form.Turn.Number)
            return new StandingText(note.Title, note.TitleVersion) { IsNewer = note.TitleVersion != taken.Version };

        int before = note.TitleVersion;
        note.Rename(form.Title.Trim());
        Record(taken, new TakenSave { EditorId = form.Turn.EditorId, Number = form.Turn.Number, Version = note.TitleVersion });
        return new StandingText(note.Title, note.TitleVersion) { DidChange = note.TitleVersion != before };
    }

    /// <summary>Whether <paramref name="item" /> still says what it said when the text was written, or what a save its writer went on from made it say.</summary>
    private async Task<bool> IsStandingAsync(IDescribed item, WrittenOver over, CancellationToken cancellationToken)
    {
        if (over.Version == item.DescriptionVersion)
            return true;

        List<Guid> editorIds = over.After.Select(after => after.EditorId).ToList();
        List<TakenSave> standing = await db.TakenSaves.AsNoTracking()
            .Where(taken => editorIds.Contains(taken.EditorId) && taken.Version == item.DescriptionVersion)
            .ToListAsync(cancellationToken);
        return standing.Any(taken => over.After.Any(after => after.EditorId == taken.EditorId && taken.Number <= after.Number));
    }

    private async Task<TakenSave?> FindTakenAsync(SaveTurn turn, CancellationToken cancellationToken) =>
        turn.IsNumbered ? await db.TakenSaves.SingleOrDefaultAsync(taken => taken.EditorId == turn.EditorId, cancellationToken) : null;

    /// <summary>Records <paramref name="save" /> in place of <paramref name="taken" />, unless no editor numbered it.</summary>
    private void Record(TakenSave? taken, TakenSave save)
    {
        if (save.EditorId == Guid.Empty)
            return;

        save.TakenAt = clock.GetUtcNow();
        if (taken is null)
            db.TakenSaves.Add(save);
        else
            db.Entry(taken).CurrentValues.SetValues(save);
    }
}
