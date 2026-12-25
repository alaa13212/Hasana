using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.Tasks;
using Hasana.RemoteService;

namespace Hasana.Application.PrivateNotes;

/// <summary>The caller's own Private notes. Every method refuses an agent, and a note the caller does not keep, with <see cref="Refusal.UnknownPrivateNote" />.</summary>
[RemoteService]
public interface IPrivateNoteService
{
    /// <summary>The caller's Private notes, the newest first.</summary>
    Task<IReadOnlyList<PrivateNoteSummary>> GetNotesAsync(CancellationToken cancellationToken);

    /// <summary>A Private note with its text and files.</summary>
    Task<PrivateNoteDetail> GetNoteAsync(long noteId, CancellationToken cancellationToken);

    /// <summary>Adds an empty Private note and answers its id; refuses with <see cref="Refusal.TooManyPrivateNotes" /> once the caller keeps the most there may be.</summary>
    Task<long> AddNoteAsync(CancellationToken cancellationToken);

    /// <summary>Sets a note's title, over whatever it says now, and answers the title that stands.</summary>
    Task<SavedDescription> RenameNoteAsync(PrivateNoteTitleForm form, CancellationToken cancellationToken);

    /// <summary>Sets a note's text as Markdown, over whatever it says now. Its Mentions tell nobody and relate nothing.</summary>
    Task<SavedDescription> DescribeNoteAsync(PrivateNoteTextForm form, CancellationToken cancellationToken);

    /// <summary>Puts Markdown at the end of what a note's text says now.</summary>
    Task AddToNoteAsync(PrivateNoteAdditionForm form, CancellationToken cancellationToken);

    /// <summary>Deletes a note and its files for good.</summary>
    Task DeleteNoteAsync(long noteId, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a task of a note, with its text and files, the caller's own where they may assign themselves, and deletes the note; answers the task's id. Refuses as
    ///     <see cref="ITaskService.CreateTaskAsync" /> does, which leaves the note whole.
    /// </summary>
    Task<long> TurnIntoTaskAsync(PrivateNoteTaskForm form, CancellationToken cancellationToken);
}
