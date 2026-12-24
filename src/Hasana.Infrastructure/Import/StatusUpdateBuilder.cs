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

/// <summary>Builds the Status updates of a saved Delivery project from those Asana held, adding nothing to the database.</summary>
internal sealed class StatusUpdateBuilder(ProjectStructure structure, WorkingCalendar calendar, IMarkdownText markdown)
{
    /// <summary>The Hasana value of each status Asana gives a project's update.</summary>
    private static readonly Dictionary<string, StatusUpdateValue> VALUES = new()
    {
        ["on_track"] = StatusUpdateValue.OnTrack,
        ["at_risk"] = StatusUpdateValue.AtRisk,
        ["off_track"] = StatusUpdateValue.OffTrack,
        ["on_hold"] = StatusUpdateValue.OnHold,
        ["complete"] = StatusUpdateValue.Complete,
        ["dropped"] = StatusUpdateValue.Dropped,
    };

    /// <summary>The culture of the language the import writes its own texts in.</summary>
    private static readonly CultureInfo WRITTEN_IN = Language.ENGLISH.CreateCulture();

    private readonly List<StatusUpdate> _updates = new();

    private readonly HashSet<string> _formerAuthors = new();

    private readonly ImportReport _report = new(structure.Source);

    /// <summary>The updates built so far.</summary>
    public IReadOnlyList<StatusUpdate> Updates => _updates;

    /// <summary>What did not arrive as Asana held it among what was built so far.</summary>
    public IReadOnlyList<ImportReportEntry> Report => _report.Entries;

    /// <summary>The ids of the people the authors are, by their Asana ids; an author not among them is a Former Asana user.</summary>
    public required IReadOnlyDictionary<string, long> Authors { get; init; }

    /// <summary>Builds the update <paramref name="posted" />, one with no title taking its day as one; reports it dropped when its status is none of Hasana's.</summary>
    public void Add(PostedStatusUpdate posted)
    {
        DateOnly day = calendar.DayOf(posted.At);
        string title = posted.Record["title"].AsText().AsPlainName();
        if (!VALUES.TryGetValue(posted.Record["status_type"].AsText() ?? string.Empty, out StatusUpdateValue value))
        {
            _report.Add(new ReportedLoss(ImportReportKind.StatusUpdateDropped, title, day));
            return;
        }

        AsanaStatusText text = AsanaStatusText.Of(posted.Record["text"].AsText(), posted.Record["html_text"].AsText());
        (string shortTitle, bool isTitleCut) = title.Cut(DisplayName.MAX_LENGTH);
        (string currentProgress, bool isCurrentProgressCut) = text.CurrentProgress.Cut(TextLimit.OF_STATUS_UPDATE_TEXT.MaxLength);
        (string nextSteps, bool isNextStepsCut) = text.NextSteps.Cut(TextLimit.OF_STATUS_UPDATE_TEXT.MaxLength);
        if (isTitleCut || isCurrentProgressCut || isNextStepsCut)
            _report.Add(new ReportedLoss(ImportReportKind.StatusUpdateShortened, title, day));

        _updates.Add(new StatusUpdate
        {
            ProjectId = structure.Project.Id,
            Value = value,
            Title = shortTitle.Length == 0 ? day.ToString("d", WRITTEN_IN) : shortTitle,
            CurrentProgress = StoredText.Of(currentProgress, markdown).Value,
            NextSteps = StoredText.Of(nextSteps, markdown).Value,
            AuthorId = AuthorOf(posted),
            PostedAt = posted.At,
            IsImported = true,
        });
    }

    /// <summary>The id of the update's author; null, its name reported once, for a Former Asana user.</summary>
    private long? AuthorOf(PostedStatusUpdate posted)
    {
        if (posted.Author is not { } author)
            return null;

        if (Authors.TryGetValue(author.Gid, out long id))
            return id;

        if (!string.IsNullOrWhiteSpace(author.Name) && _formerAuthors.Add(author.Gid))
            _report.Add(new ReportedLoss(ImportReportKind.StatusUpdateAuthorDropped, author.Name));

        return null;
    }
}
