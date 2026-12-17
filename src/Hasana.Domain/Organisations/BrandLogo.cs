using System.ComponentModel.DataAnnotations;

namespace Hasana.Domain.Organisations;

/// <summary>A logo a workspace admin uploaded, kept in file storage also after another replaces it.</summary>
public sealed class BrandLogo
{
    private const int KEY_LENGTH = 32;
    private const int MAX_CONTENT_TYPE_LENGTH = 30;

    public long Id { get; set; }

    /// <summary>The storage key of the file as uploaded.</summary>
    [StringLength(KEY_LENGTH)] public string Key { get; set; } = string.Empty;

    [StringLength(MAX_CONTENT_TYPE_LENGTH)] public string ContentType { get; set; } = string.Empty;

    /// <summary>The storage key of the PNG emails carry; null for a dark logo.</summary>
    [StringLength(KEY_LENGTH)] public string? EmailKey { get; set; }

    /// <summary>The storage key of the square PNG browser tabs show; null for a dark logo.</summary>
    [StringLength(KEY_LENGTH)] public string? FaviconKey { get; set; }

    /// <summary>The storage key of the square PNG home screens show; null for a dark logo.</summary>
    [StringLength(KEY_LENGTH)] public string? HomeIconKey { get; set; }
}
