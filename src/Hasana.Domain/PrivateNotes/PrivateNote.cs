using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.PrivateNotes;

/// <summary>A titled text, with files, that one person keeps and nobody else reads.</summary>
[Index(nameof(PersonId))]
public sealed class PrivateNote : IDescribed
{
    /// <summary>How many Private notes a person keeps at most.</summary>
    public const int MAX_COUNT = 100;

    public const int MAX_TITLE_LENGTH = TaskItem.MAX_NAME_LENGTH;

    public long Id { get; set; }

    /// <summary>The id of the person who keeps the note.</summary>
    public long PersonId { get; set; }

    /// <summary>The title; empty until one is typed.</summary>
    [StringLength(MAX_TITLE_LENGTH)] public string Title { get; private set; } = string.Empty;

    /// <summary>How many times the title was written.</summary>
    public int TitleVersion { get; private set; }

    /// <summary>The last save of the title that an editor numbered.</summary>
    public SaveTurn TitleTurn { get; private set; } = new();

    /// <summary>The text as stored: Rich text whose mentions name their items by id.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string Description { get; private set; } = string.Empty;

    /// <summary>How many times the text was written.</summary>
    public int DescriptionVersion { get; private set; }

    /// <summary>The last save of the text that an editor numbered.</summary>
    public SaveTurn DescriptionTurn { get; set; } = new();

    public Person Person { get; set; } = null!;

    /// <summary>The files of the note, those shown in its text among them.</summary>
    public List<Attachment> Attachments { get; set; } = [];

    /// <summary>Replaces the text.</summary>
    public void Describe(StoredText description)
    {
        Description = description.Value;
        DescriptionVersion++;
    }

    /// <summary>Writes <paramref name="title" /> as saved by <paramref name="turn" />, unless a later save of the same editor stands.</summary>
    public void Rename(string title, SaveTurn turn)
    {
        if (turn.IsBefore(TitleTurn))
            return;

        if (turn.IsNumbered)
            TitleTurn = turn;

        if (title == Title)
            return;

        Title = title;
        TitleVersion++;
    }
}
