using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>The list of <paramref name="Kind" /> about the project or task <paramref name="Gid" /> that Asana refused the latest crawl.</summary>
/// <param name="IsStored">Whether the crawl holds the list as an earlier one read it, which an import then uses.</param>
internal readonly record struct RefusedList(RawItemKind Kind, string Gid, bool IsStored)
{
    /// <summary>The lists read about a project.</summary>
    public static readonly RawItemKind[] OF_PROJECT = [RawItemKind.Tasks, RawItemKind.Sections, RawItemKind.StatusUpdates];

    /// <summary>The lists read about a task.</summary>
    public static readonly RawItemKind[] OF_TASK = [RawItemKind.Subtasks, RawItemKind.Stories, RawItemKind.Attachments];

    /// <summary>What the Import report says of the list.</summary>
    public ImportReportKind Loss => Kind switch
    {
        RawItemKind.Tasks => IsStored ? ImportReportKind.TasksOutdated : ImportReportKind.TasksUnavailable,
        RawItemKind.Sections => IsStored ? ImportReportKind.SectionsOutdated : ImportReportKind.SectionsUnavailable,
        RawItemKind.StatusUpdates => IsStored ? ImportReportKind.StatusUpdatesOutdated : ImportReportKind.StatusUpdatesUnavailable,
        RawItemKind.Subtasks => IsStored ? ImportReportKind.SubtasksOutdated : ImportReportKind.SubtasksUnavailable,
        RawItemKind.Stories => IsStored ? ImportReportKind.CommentsOutdated : ImportReportKind.CommentsUnavailable,
        RawItemKind.Attachments => IsStored ? ImportReportKind.AttachmentsOutdated : ImportReportKind.AttachmentsUnavailable,
        _ => throw new InvalidOperationException($"The Import report has no words for a refused list of {Kind}."),
    };
}
