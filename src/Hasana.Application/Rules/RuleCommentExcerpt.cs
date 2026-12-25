namespace Hasana.Application.Rules;

/// <summary>The start of the comment an action of a Rule adds, in plain words.</summary>
/// <param name="Comment">The comment as Markdown, as the action holds it.</param>
public sealed record RuleCommentExcerpt(string Comment, string Excerpt)
{
    /// <summary>The most characters of an excerpt.</summary>
    public const int MAX_LENGTH = 80;
}
