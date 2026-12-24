namespace Hasana.Domain.Attachments;

/// <summary>What the text of a file is, for the Attachment viewer.</summary>
public enum AttachmentTextKind
{
    /// <summary>Words of a person's language.</summary>
    Plain,

    /// <summary>Code, configuration or a log, always left to right.</summary>
    Code,

    Markdown,

    /// <summary>Rows of values with a separator between them.</summary>
    Table,
}
