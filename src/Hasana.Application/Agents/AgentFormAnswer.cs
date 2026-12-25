using Hasana.Application.Forms;

namespace Hasana.Application.Agents;

/// <summary>An agent's answer to one question of a Form, only the part of the question's kind given: <c>Text</c> for a text, <c>OptionIds</c> for a choice or yes or no, <c>Files</c> and <c>Links</c> for files.</summary>
public sealed record AgentFormAnswer(long QuestionId, string? Text = null, decimal? Number = null, DateOnly? Date = null, IReadOnlyList<long>? OptionIds = null, IReadOnlyList<AgentFile>? Files = null, IReadOnlyList<AgentLink>? Links = null)
{
    /// <summary>The answer to send, <paramref name="uploads" /> being its files.</summary>
    public SubmittedAnswer ToSubmitted(IEnumerable<AnswerFile> uploads) => new()
    {
        QuestionId = QuestionId,
        Text = Text,
        Number = Number,
        Date = Date,
        OptionIds = OptionIds?.ToList(),
        Files = Files is null && Links is null ? null : [.. uploads, .. (Links ?? []).Select(link => new AnswerFile(link.Name ?? string.Empty, Url: link.Url))],
    };
}
