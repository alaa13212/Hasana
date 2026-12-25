using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Comments;

/// <summary>The last save taken from one editor of a text that saves itself; removed <see cref="KEPT_FOR" /> after it.</summary>
[Index(nameof(TakenAt))]
public sealed class TakenSave
{
    /// <summary>How long the record of an editor's last save is kept.</summary>
    public static readonly TimeSpan KEPT_FOR = TimeSpan.FromDays(90);

    /// <summary>The id the editor gave itself.</summary>
    [Key]
    public Guid EditorId { get; set; }

    /// <summary>Which of the editor's saves it is.</summary>
    public int Number { get; set; }

    /// <summary>Which writing of the text stood after it.</summary>
    public int Version { get; set; }

    public DateTimeOffset TakenAt { get; set; }
}
