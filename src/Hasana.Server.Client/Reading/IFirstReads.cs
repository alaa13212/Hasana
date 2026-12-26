namespace Hasana.Server.Client.Reading;

/// <summary>What the page asked for by itself while the app was starting: the organisation's branding and who is signed in.</summary>
public interface IFirstReads
{
    /// <summary>Lets the app's first call of each take the answer.</summary>
    void Offer();
}
