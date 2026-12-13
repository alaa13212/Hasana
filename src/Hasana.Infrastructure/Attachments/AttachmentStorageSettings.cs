using Microsoft.Extensions.Configuration;

namespace Hasana.Infrastructure.Attachments;

/// <summary>The folder the install keeps attachment files in, as an absolute path.</summary>
internal sealed record AttachmentStorageSettings(string Folder)
{
    /// <summary>The install configuration key, set in the environment as <c>Hasana__AttachmentsPath</c>.</summary>
    public const string KEY = "Hasana:AttachmentsPath";

    public const string DEFAULT_FOLDER = "attachments";

    public static AttachmentStorageSettings Read(IConfiguration configuration)
    {
        string? folder = configuration[KEY];
        return new AttachmentStorageSettings(Path.GetFullPath(string.IsNullOrWhiteSpace(folder) ? DEFAULT_FOLDER : folder));
    }
}
