namespace Hasana.Server.Client.Reading;

/// <summary>Early answers asked for together at <paramref name="askedAt" />, each for one call.</summary>
public sealed class EarlyBatch(DateTimeOffset askedAt)
{
    private readonly Dictionary<string, Func<Task<object?>>> _answers = new();

    /// <summary>When the answers were asked for.</summary>
    public DateTimeOffset AskedAt => askedAt;

    /// <summary>Has <paramref name="answer" /> answer the next call that makes <paramref name="read" />, with its result or a whole <c>RemoteAnswer</c>; the call asks for itself when that is null.</summary>
    public void Offer(EarlyRead read, Func<Task<object?>> answer) => _answers[read.Key] = answer;

    /// <summary>Takes the answer to <paramref name="read" /> out of the batch; null for none.</summary>
    internal Func<Task<object?>>? Take(EarlyRead read) => _answers.Remove(read.Key, out Func<Task<object?>>? answer) ? answer : null;
}
