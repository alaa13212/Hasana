using System.Globalization;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Import;
using Hasana.Domain.Localisation;
using Hasana.Domain.Names;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Import;

/// <summary>Builds the Status updates of one project or goal from those Asana held, adding nothing to the database; what does not arrive as Asana held it goes into <paramref name="report" />.</summary>
/// <typeparam name="TUpdate">The Status updates to build.</typeparam>
/// <typeparam name="TValue">Their statuses.</typeparam>
internal sealed class StatusUpdateBuilder<TUpdate, TValue>(ImportReport report, WorkingCalendar calendar, IMarkdownText markdown) where TUpdate : StatusUpdateBase<TValue>, new() where TValue : struct, Enum
{
    /// <summary>The culture of the language the import writes its own texts in.</summary>
    private static readonly CultureInfo WRITTEN_IN = Language.ENGLISH.CreateCulture();

    private readonly HashSet<string> _formerAuthors = new();

    /// <summary>The Hasana status of each one Asana gives.</summary>
    public required IReadOnlyDictionary<string, TValue> Values { get; init; }

    /// <summary>The ids of the people the authors and likers are, by their Asana ids; an author not among them is a Former Asana user, and a like of such a liker is left out.</summary>
    public required IReadOnlyDictionary<string, long> People { get; init; }

    /// <summary>The update <paramref name="posted" />, one with no title taking its day as one; null, reported dropped, when its status is none of <see cref="Values" />.</summary>
    public TUpdate? Build(PostedStatusUpdate posted)
    {
        DateOnly day = calendar.DayOf(posted.At);
        string title = posted.Record["title"].AsText().AsPlainName();
        if (!Values.TryGetValue(posted.Record["status_type"].AsText() ?? string.Empty, out TValue value))
        {
            report.Add(new ReportedLoss(ImportReportKind.StatusUpdateDropped, title, day));
            return null;
        }

        AsanaStatusText text = AsanaStatusText.Of(posted.Record["text"].AsText(), posted.Record["html_text"].AsText());
        (string shortTitle, bool isTitleCut) = title.Cut(DisplayName.MAX_LENGTH);
        (string currentProgress, bool isCurrentProgressCut) = text.CurrentProgress.Cut(TextLimit.OF_STATUS_UPDATE_TEXT.MaxLength);
        (string nextSteps, bool isNextStepsCut) = text.NextSteps.Cut(TextLimit.OF_STATUS_UPDATE_TEXT.MaxLength);
        if (isTitleCut || isCurrentProgressCut || isNextStepsCut)
            report.Add(new ReportedLoss(ImportReportKind.StatusUpdateShortened, title, day));

        return new TUpdate
        {
            Value = value,
            Title = shortTitle.Length == 0 ? day.ToString("d", WRITTEN_IN) : shortTitle,
            CurrentProgress = StoredText.Of(currentProgress, markdown).Value,
            NextSteps = StoredText.Of(nextSteps, markdown).Value,
            AuthorId = AuthorOf(posted),
            PostedAt = posted.At,
            IsImported = true,
        };
    }

    /// <summary>The ids of the people who liked <paramref name="posted" />, each once.</summary>
    public IEnumerable<long> LikersOf(PostedStatusUpdate posted) => posted.Likers.Where(liker => People.ContainsKey(liker.Gid)).Select(liker => People[liker.Gid]).Distinct();

    /// <summary>The id of the update's author; null, its name reported once, for a Former Asana user.</summary>
    private long? AuthorOf(PostedStatusUpdate posted)
    {
        if (posted.Author is not { } author)
            return null;

        if (People.TryGetValue(author.Gid, out long id))
            return id;

        if (!string.IsNullOrWhiteSpace(author.Name) && _formerAuthors.Add(author.Gid))
            report.Add(new ReportedLoss(ImportReportKind.StatusUpdateAuthorDropped, author.Name));

        return null;
    }
}
