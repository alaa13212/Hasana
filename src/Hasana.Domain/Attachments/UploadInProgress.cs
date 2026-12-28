using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;

namespace Hasana.Domain.Attachments;

/// <summary>A file being received from a person, which counts among their unsent files until its attachment is saved or it fails.</summary>
public sealed class UploadInProgress
{
    /// <summary>The <see cref="Attachment.StorageKey" /> its content is stored under.</summary>
    [Key]
    [StringLength(Attachment.STORAGE_KEY_LENGTH)]
    public string StorageKey { get; set; } = string.Empty;

    /// <summary>The id of whoever sends it.</summary>
    public long PersonId { get; set; }

    /// <summary>Its size in bytes as its sender told it, or the most it may be when they did not.</summary>
    public long Size { get; set; }

    public Person Person { get; set; } = null!;
}
