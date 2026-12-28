namespace Hasana.Application.Agents;

/// <summary>
///     The authorization server's calls a client makes without a person: registration, tokens, revocation, and the check of a token at
///     the MCP endpoint; on the server only, never called over the HTTP API.
/// </summary>
public interface IAgentTokenService
{
    /// <summary>Registers a client; throws <see cref="OAuthException" />.</summary>
    Task<RegisteredAgentClient> RegisterAsync(ClientRegistration registration, CancellationToken cancellationToken);

    /// <summary>
    ///     Trades a code, once, for the tokens of a new connection, telling the person of it; a second trade ends that
    ///     connection. Throws <see cref="OAuthException" />.
    /// </summary>
    Task<IssuedTokens> ExchangeAsync(CodeExchange exchange, CancellationToken cancellationToken);

    /// <summary>
    ///     Re-checks the connection's person and trades its refresh token for fresh tokens; a refresh token used before ends
    ///     the connection. Throws <see cref="OAuthException" />.
    /// </summary>
    Task<IssuedTokens> RefreshAsync(TokenRefresh refresh, CancellationToken cancellationToken);

    /// <summary>
    ///     Ends the connection that holds a token, for its own client; a token good for nothing is no fault. Throws
    ///     <see cref="OAuthException" /> without a token or client.
    /// </summary>
    Task RevokeAsync(TokenRevocation revocation, CancellationToken cancellationToken);

    /// <summary>Whom an access token acts for, noting the use of its connection; null when the token is good for nothing.</summary>
    Task<AgentIdentity?> AuthenticateAsync(string accessToken, CancellationToken cancellationToken);
}
