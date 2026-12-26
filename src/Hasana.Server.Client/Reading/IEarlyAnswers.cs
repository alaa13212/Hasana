namespace Hasana.Server.Client.Reading;

/// <summary>Answers asked for before the calls that want them, which take them in place of asking.</summary>
public interface IEarlyAnswers
{
    /// <summary>Starts a new batch of early answers and forgets the one before.</summary>
    EarlyBatch Start();

    /// <summary>Forgets every early answer nobody took, which something may have changed since.</summary>
    void Forget();

    /// <summary>Completes once no call that may change something is under way.</summary>
    Task WhenChangedAsync();
}
