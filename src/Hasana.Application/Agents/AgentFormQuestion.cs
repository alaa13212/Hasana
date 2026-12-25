// ReSharper disable NotAccessedPositionalProperty.Global, UnusedAutoPropertyAccessor.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.Forms;
using Hasana.Domain.Forms;

namespace Hasana.Application.Agents;

/// <summary>A question or heading of a Form as an agent reads it, with what its answer is held to.</summary>
public sealed record AgentFormQuestion(long Id, FormQuestionKind Kind, string Question, string HelpText, bool IsRequired)
{
    public decimal? MinNumber { get; init; }

    public decimal? MaxNumber { get; init; }

    public bool IsWholeNumber { get; init; }

    public int? MaxCharacters { get; init; }

    /// <summary>The options the answer is picked among; none for a kind without.</summary>
    public IReadOnlyList<AgentFormOption> Options { get; init; } = [];

    /// <summary>The ids of the options of one earlier question that show this one when any is picked; none when it always shows.</summary>
    public IReadOnlyList<long> ShownForOptionIds { get; init; } = [];

    /// <summary><paramref name="question" /> as an agent reads it.</summary>
    public static AgentFormQuestion From(FormQuestionView question) => new(question.Id, question.Kind, question.Label, question.HelpText, question.IsRequired)
    {
        MinNumber = question.Limits.MinNumber,
        MaxNumber = question.Limits.MaxNumber,
        IsWholeNumber = question.Limits.IsWholeNumber,
        MaxCharacters = question.Limits.MaxCharacters,
        Options = question.Options.Select(AgentFormOption.From).ToList(),
        ShownForOptionIds = question.ShownFor,
    };
}
