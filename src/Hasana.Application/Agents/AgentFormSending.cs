using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>
///     What an agent sending a Form asks: the key of its link, the version the answers are given to, an answer for each question answered, the task to fill it in on, none to make one, and whether the
///     person agreed that more people can read that task afterwards.
/// </summary>
public sealed record AgentFormSending(
    [property: Description("The key get_form gave.")]
    Guid Key,
    [property: Description("The version get_form gave.")]
    int Version,
    [property: Description("An answer to each question answered.")]
    IReadOnlyList<AgentFormAnswer>? Answers = null,
    [property: Description("The task to fill the form in on; none to make a new one.")]
    long? TaskId = null,
    [property: Description("Whether your person agreed that more people can read the task afterwards.")]
    bool HasConfirmedReaders = false);
