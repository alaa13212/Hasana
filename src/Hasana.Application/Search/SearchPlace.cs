namespace Hasana.Application.Search;

/// <summary>Which text of a task, other than its name, has a word of a search.</summary>
public enum SearchPlace
{
    Description,

    Comment,

    Attachment,

    /// <summary>A Deliverable's name or the words of a Verdict.</summary>
    Review,

    /// <summary>The question, context, answer or options of a Decision request.</summary>
    Decision,

    /// <summary>The value of a Custom field.</summary>
    Field,
}
