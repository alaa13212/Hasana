namespace Hasana.Domain.WizardRounds;

/// <summary>What a Wizard round asks, read from its file.</summary>
// ReSharper disable once NotAccessedPositionalProperty.Global
public sealed record WizardRound(string Title, string? Tagline, IReadOnlyList<WizardQuestion> Questions)
{
    /// <summary>The largest file that is a round, in bytes.</summary>
    public const int MAX_BYTES = 1024 * 1024;

    /// <summary>Whether <paramref name="reply" /> is to a question, follow-up or row of this round and is an answer it offers.</summary>
    public bool Takes(WizardReply reply) =>
        Questions.SelectMany(question => question.FollowUps.Prepend(question)).FirstOrDefault(question => question.Id == reply.QuestionId)?.Takes(reply) == true;
}
