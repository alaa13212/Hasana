using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Configuration;

namespace Hasana.Infrastructure.Attachments;

/// <summary>The folder the install keeps attachment files in, as an absolute path.</summary>
internal sealed record AttachmentStorageSettings(string Folder)
{
    /// <summary>The install configuration key, set in the environment as <c>Hasana__AttachmentsPath</c>.</summary>
    public const string KEY = "Hasana:AttachmentsPath";

    public const string DEFAULT_FOLDER = "attachments";

    /// <summary>The install configuration key of the storage backend, set in the environment as <c>Hasana__Storage</c>.</summary>
    public const string KIND_KEY = "Hasana:Storage";

    /// <summary>The storage backend the install names, local disk when it names none; refuses an unknown one.</summary>
    public static AttachmentStorageKind ReadKind(IConfiguration configuration)
    {
        string? value = configuration[KIND_KEY];
        if (string.IsNullOrWhiteSpace(value))
            return AttachmentStorageKind.Local;

        string? name = Enum.GetNames<AttachmentStorageKind>().SingleOrDefault(known => known.Equals(value, StringComparison.OrdinalIgnoreCase));
        return name is null
            ? throw new InvalidOperationException($"Set {KIND_KEY.ToEnvironmentName()} to local, s3 or azureblob, not {value}.")
            : Enum.Parse<AttachmentStorageKind>(name);
    }

    public static AttachmentStorageSettings Read(IConfiguration configuration)
    {
        string? folder = configuration[KEY];
        return new AttachmentStorageSettings(Path.GetFullPath(string.IsNullOrWhiteSpace(folder) ? DEFAULT_FOLDER : folder));
    }
}
