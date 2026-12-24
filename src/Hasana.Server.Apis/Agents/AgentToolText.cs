namespace Hasana.Server.Apis.Agents;

/// <summary>What the descriptions of several tools say alike.</summary>
internal static class AgentToolText
{
    /// <summary>How a file stands in Markdown a tool reads.</summary>
    public const string INLINE_FILES = "![](hasana:attachment/9) in Markdown shows the picture or audio file attached with that id; a picture's address may end in its size, ?size=small, ?size=medium or ?size=full, and without one it is medium. ";

    /// <summary>How a file stands in Markdown a tool writes, and what becomes of a checklist.</summary>
    public const string WRITTEN_MARKDOWN = INLINE_FILES + "A checklist is saved as a plain list. ";
}
