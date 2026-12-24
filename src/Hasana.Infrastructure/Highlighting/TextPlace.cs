namespace Hasana.Infrastructure.Highlighting;

/// <summary>What the places in the workshop are for; each has its own.</summary>
internal enum TextPlace
{
    /// <summary>The code blocks of descriptions, comments and other Rich text.</summary>
    RichText,

    /// <summary>Files opened in the Attachment viewer.</summary>
    File,
}
