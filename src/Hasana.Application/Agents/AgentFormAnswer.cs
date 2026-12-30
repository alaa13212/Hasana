using Hasana.Application.Forms;

namespace Hasana.Application.Agents;

/// <summary>An agent's answer to one question of a Form, only the part of the question's kind given: <c>Text</c> for a text, <c>OptionIds</c> for a choice or yes or no, <c>Duration</c> in hours and minutes, <c>Files</c> and <c>Links</c> for files.</summary>
public sealed record AgentFormAnswer(long QuestionId, string? Text = null, decimal? Number = null, DateOnly? Date = null, string? Duration = null, IReadOnlyList<long>? OptionIds = null, IReadOnlyList<AgentFile>? Files = null, IReadOnlyList<AgentLink>? Links = null)
{
    /// <summary>What stands for a duration that cannot be read, which no question takes.</summary>
    private const int UNREADABLE_DURATION = -1;

    /// <summary>The answer to send, <paramref name="uploads" /> being its files.</summary>
    public SubmittedAnswer ToSubmitted(IEnumerable<AnswerFile> uploads) => new()
    {
        QuestionId = QuestionId,
        Text = Text,
        Number = Number,
        Date = Date,
        Seconds = string.IsNullOrWhiteSpace(Duration) ? null : Domain.Tasks.Duration.Read(Duration) ?? UNREADABLE_DURATION,
        OptionIds = OptionIds?.ToList(),
        Files = Files is null && Links is null ? null : [.. uploads, .. (Links ?? []).Select(link => new AnswerFile(link.Name ?? string.Empty, Url: link.Url))],
    };
}
