namespace Hasana.Application.Branding;

/// <summary>A logo file and the PNG pictures the uploading browser made from it; a dark logo needs the file only.</summary>
public sealed class LogoUpload
{
    /// <summary>The most bytes a logo file has.</summary>
    public const int SIZE_LIMIT = 1024 * 1024;

    /// <summary>The PNG or SVG file.</summary>
    public byte[] Content { get; set; } = [];

    /// <summary>A PNG of the logo for emails.</summary>
    public byte[] EmailPng { get; set; } = [];

    /// <summary>A square PNG with the whole logo, for browser tabs.</summary>
    public byte[] Favicon { get; set; } = [];

    /// <summary>A square PNG with the whole logo, for home screens.</summary>
    public byte[] HomeIcon { get; set; } = [];
}
