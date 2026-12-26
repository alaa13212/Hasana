namespace Hasana.Server.Client.Reading;

/// <summary>Answers asked for before the calls that want them, which take them in place of asking.</summary>
public interface IEarlyAnswers
{
    /// <summary>Starts a new batch of early answers and forgets the one before.</summary>
    EarlyBatch Start();

    /// <summary>Asks for <paramref name="read" /> now, for a call that <see cref="Offer" /> lets take the answer.</summary>
    AskedRead Ask<TResult>(EarlyRead read);

    /// <summary>Has <paramref name="asked" /> answer the next call that makes the same read, in a new batch of its own, unless answers were forgotten since it was asked for.</summary>
    void Offer(AskedRead asked);

    /// <summary>Forgets every early answer nobody took, which something may have changed since.</summary>
    void Forget();

    /// <summary>Completes once no call that may change something is under way.</summary>
    Task WhenChangedAsync();
}
