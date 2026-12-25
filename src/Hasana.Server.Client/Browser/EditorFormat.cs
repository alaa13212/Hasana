namespace Hasana.Server.Client.Browser;

/// <summary>A format the editor's bar gives the selected text or the lines it is on, or a piece it adds at the cursor.</summary>
public enum EditorFormat
{
    Heading1,

    Heading2,

    Heading3,

    Bold,

    Italic,

    Strikethrough,

    BulletList,

    OrderedList,

    Quote,

    Code,

    CodeBlock,

    /// <summary>An empty table.</summary>
    Table,

    /// <summary>A line across the text.</summary>
    Divider,
}
