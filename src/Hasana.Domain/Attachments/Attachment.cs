using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Hasana.Domain.Comments;
using Hasana.Domain.Deletion;
using Hasana.Domain.Drafts;
using Hasana.Domain.Forms;
using Hasana.Domain.Goals;
using Hasana.Domain.People;
using Hasana.Domain.PrivateNotes;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.WizardRounds;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Attachments;

/// <summary>
///     A stored file or a link to an outside service on a task, one of its comments or a round of one of its reviews, or on a project,
///     as a Key resource or on one of its Recorded decisions, or in answers to a Form that are not sent yet, or on a Task template,
///     whose tasks get copies of it, or on a Private note, or a Text picture.
/// </summary>
[Index(nameof(TaskId))]
[Index(nameof(ProjectId))]
[Index(nameof(StorageKey))]
[Index(nameof(RecordedDecisionId))]
[Index(nameof(FormId))]
[Index(nameof(TaskTemplateId))]
[Index(nameof(TaskTemplateTaskId))]
[Index(nameof(PrivateNoteId))]
[Index(nameof(GoalId))]
[Index(nameof(ProjectTemplateId))]
[Index(nameof(LeftTextAt))]
public sealed class Attachment : DeletableBase, IWorkRecord, ISearchable
{
    public const int MAX_NAME_LENGTH = 255;

    public const int MAX_URL_LENGTH = 2000;

    /// <summary>How many unsent files one person has at most: uploads for a comment not posted, a review request not sent, answers not sent or a Task template not saved, Text pictures no text has shown yet, and files being received.</summary>
    public const int MAX_UNSENT = 100;

    /// <summary>How many times the size limit for one file the unsent files of one person come to at most.</summary>
    public const int MAX_UNSENT_SIZE_LIMITS = 20;

    /// <summary>The length of a <see cref="StorageKey" />.</summary>
    public const int STORAGE_KEY_LENGTH = 32;

    /// <summary>How long an upload for a comment, a review request, a Form or a Task template waits to be sent or saved, and a Text picture for a text to show it, unless a draft holds it.</summary>
    public static readonly TimeSpan UNSENT_LIFETIME = TimeSpan.FromDays(1);

    /// <summary>Whether it is a Text picture no saved text is known to have shown, a draft aside.</summary>
    public static readonly Expression<Func<Attachment, bool>> IS_PICTURE_NEVER_SHOWN = file => file.IsTextPicture && !file.HasBeenShown;

    public long Id { get; set; }

    /// <summary>The task it belongs to; null for a Key resource, in answers to a Form not sent yet, on a Task template, on a Private note and for a Text picture.</summary>
    public long? TaskId { get; set; }

    /// <summary>The project it is a Key resource of, whose Recorded decision it is on, or whose description it is a Text picture of; null otherwise.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The Recorded decision of <see cref="ProjectId" /> it is on; null for a Key resource, a Text picture or on a task.</summary>
    public long? RecordedDecisionId { get; set; }

    /// <summary>The Form it was uploaded for in answers not sent yet, null once they are sent and it is on the task they made, or whose introduction it is a Text picture of.</summary>
    public long? FormId { get; set; }

    /// <summary>The Task template it belongs to, on one of its tasks or as a Text picture of their descriptions; null otherwise.</summary>
    public long? TaskTemplateId { get; set; }

    /// <summary>The task of <see cref="TaskTemplateId" /> it is on; null while the template is not saved with it, for a Text picture, and on no template.</summary>
    public long? TaskTemplateTaskId { get; set; }

    /// <summary>The Private note it is on, which only its keeper reads; null otherwise.</summary>
    public long? PrivateNoteId { get; set; }

    /// <summary>The goal whose description it is a Text picture of; null otherwise.</summary>
    public long? GoalId { get; set; }

    /// <summary>The project template whose description, or the introduction of whose Forms, it is a Text picture of; null otherwise.</summary>
    public long? ProjectTemplateId { get; set; }

    /// <summary>Whether it is a Text picture, which whoever may read the text may open.</summary>
    public bool IsTextPicture { get; set; }

    /// <summary>Since when no text it belongs to shows it, which is <see cref="AddedAt" /> until one does, or when the clean-up last found another text or a draft that shows it; null while one it belongs to shows it, and for any other attachment.</summary>
    public DateTimeOffset? LeftTextAt { get; set; }

    /// <summary>Whether a saved text, its own or any other but not a draft, has shown the Text picture; false for any other attachment.</summary>
    public bool HasBeenShown { get; set; }

    /// <summary>The comment it is on; null when it is on the task or a round, or while its comment is not posted.</summary>
    public long? CommentId { get; set; }

    /// <summary>The round of a deliverable it is on; null otherwise.</summary>
    public long? ReviewRoundId { get; set; }

    /// <summary>The round of a Decision request it is on; null otherwise.</summary>
    public long? DecisionRoundId { get; set; }

    /// <summary>Whether it was uploaded for a comment not posted, a review request not sent, answers to a Form not sent or a Task template not saved yet. Only whoever uploaded it reads it; nobody reads that of someone without an account.</summary>
    public bool IsDraft { get; set; }

    /// <summary>The draft holding the upload, safe from the clean-up of those not posted or sent; null while no draft holds it.</summary>
    public long? DraftId { get; set; }

    /// <summary>The file's name or the link's title.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The address of a link; null for a file.</summary>
    [StringLength(MAX_URL_LENGTH)] public string? Url { get; set; }

    /// <summary>The opaque id a file is stored under; null for a link.</summary>
    [StringLength(STORAGE_KEY_LENGTH)] public string? StorageKey { get; set; }

    /// <summary>The size of a file in bytes; 0 for a link.</summary>
    public long Size { get; set; }

    public ScanState Scan { get; set; }

    /// <summary>Whether a small copy of the picture is kept beside it.</summary>
    public bool HasSmallCopy { get; set; }

    /// <summary>The id of whoever added it; null for someone outside, who sent it through a Public form.</summary>
    public long? AddedById { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    public TaskItem? Task { get; set; }

    public Project? Project { get; set; }

    public Form? Form { get; set; }

    public TaskTemplate? TaskTemplate { get; set; }

    public TaskTemplateTask? TaskTemplateTask { get; set; }

    public PrivateNote? PrivateNote { get; set; }

    public Goal? Goal { get; set; }

    public ProjectTemplate? ProjectTemplate { get; set; }

    public Comment? Comment { get; set; }

    public ReviewRound? ReviewRound { get; set; }

    public DecisionRound? DecisionRound { get; set; }

    public RecordedDecision? RecordedDecision { get; set; }

    public Person? AddedBy { get; set; }

    public Draft? Draft { get; set; }

    /// <summary>What makes it an answers file Hasana wrote; null for any other attachment.</summary>
    public WizardAnswersFile? Answers { get; set; }

    /// <summary>Whether it is on a round of a review or of a Decision request.</summary>
    public bool IsOnRound => ReviewRoundId is not null || DecisionRoundId is not null;

    /// <summary>Whether it is on a task and not on a comment or round of it.</summary>
    public bool IsOnTaskItself => TaskId is not null && CommentId is null && !IsOnRound && !IsDraft;

    /// <summary>Whether it is a ready picture that a small copy can be made of and has none.</summary>
    public bool ShouldGetSmallCopy => StorageKey is not null && Scan == ScanState.Ready && !HasSmallCopy && AttachmentMedia.Of(Name).IsShrinkable;

    /// <summary>A new attachment of the same file or link, on nothing yet, sharing the stored file.</summary>
    public Attachment Copy() => new() { Name = Name, Url = Url, StorageKey = StorageKey, Size = Size, Scan = Scan, HasSmallCopy = HasSmallCopy, AddedById = AddedById, AddedAt = AddedAt, HasBeenShown = HasBeenShown, SearchText = SearchText };

    /// <summary>Folds the name into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Name);
}
