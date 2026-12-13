namespace Hasana.Application.Agents;

/// <summary>The address Hasana is reached at; on the server only, never called over HTTP.</summary>
public interface IHasanaAddress
{
    /// <summary>The address without a trailing slash, such as https://hasana.alnoor.example, which is also the authorization server's issuer.</summary>
    string Root { get; }
}
