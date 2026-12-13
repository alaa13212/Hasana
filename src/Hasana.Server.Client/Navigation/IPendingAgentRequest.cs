namespace Hasana.Server.Client.Navigation;

/// <summary>The consent request a person was on when they were sent to sign in, kept on this device until they are back.</summary>
public interface IPendingAgentRequest
{
    /// <summary>Keeps the query of the consent page's address.</summary>
    Task KeepAsync(string query);

    /// <summary>The query kept a short while ago, which is then forgotten; null when there is none.</summary>
    Task<string?> TakeAsync();
}
