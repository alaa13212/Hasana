using System.Buffers.Text;
using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Agents;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentApprovals(
    HasanaDbContext db,
    IAgentClients clients,
    IHasanaAddress hasana,
    IOrganisationSecrets secrets,
    TimeProvider clock) : IAgentApprovals
{
    private const string CODE_RESPONSE = "code";
    private const string CHALLENGE_METHOD = "S256";
    private const int MIN_CHALLENGE_LENGTH = 43;
    private const int MAX_STATE_LENGTH = 1024;

    public async Task<AuthorizationCheck> CheckAsync(AuthorizationQuery request, CancellationToken cancellationToken)
    {
        AgentClient client = await clients.ResolveAsync(request.ClientId, cancellationToken);
        if (request.RedirectUri is not { } returnAddress || !RedirectAddress.IsAllowed(returnAddress) || !client.AllowsRedirect(returnAddress))
            throw new RefusedException(Refusal.UnregisteredReturnAddress);

        string resource = hasana.Root + AgentAddresses.MCP_PATH;
        OAuthException? fault = FaultOf(request, resource);
        return new AuthorizationCheck(client, returnAddress, resource, fault is null ? null : FaultAddress(new ClientReturn(returnAddress, request.State), fault));
    }

    public async Task<string> IssueAsync(AgentApproval approval, SessionSignIn signIn, CancellationToken cancellationToken)
    {
        AuthorizationCheck check = await CheckAsync(approval.Request, cancellationToken);
        if (check.FaultAddress is { } fault)
            return fault;
        if (!await db.People.AnyAsync(person => person.Id == approval.PersonId && person.DeactivatedAt == null, cancellationToken))
            throw new RefusedException(Refusal.PersonDeactivated);

        await db.RequireCurrentSignInAsync(approval.PersonId, signIn, cancellationToken);

        DateTimeOffset now = clock.GetUtcNow();
        await db.AgentAuthorizationCodes.Where(expired => expired.ExpiresAt < now).ExecuteDeleteAsync(cancellationToken);
        string code = RandomTokens.Create();
        string hash = TokenHashes.Of(code);
        db.AgentAuthorizationCodes.Add(new AgentAuthorizationCode
        {
            Hash = hash,
            AgentClientId = check.Client.Id,
            PersonId = approval.PersonId,
            ReturnAddress = check.ReturnAddress,
            CodeChallenge = approval.Request.CodeChallenge!,
            Access = approval.Access,
            Resource = check.Resource,
            SignInMethod = signIn.Method,
            SessionVersion = signIn.Version,
            EncryptedProviderToken = signIn.ProviderRefreshToken is { } token ? secrets.Encrypt(token.Value, SecretPlace.ProviderTokenOfCode(hash)) : null,
            ProviderIssuer = signIn.ProviderRefreshToken?.Issuer,
            GroupsReadAt = signIn.GroupsReadAt,
            ExpiresAt = now + AgentAuthorizationCode.LIFETIME,
        });
        await db.SaveChangesAsync(cancellationToken);
        return ReturnTo(new ClientReturn(check.ReturnAddress, approval.Request.State), (CODE_RESPONSE, code));
    }

    public string FaultAddress(ClientReturn to, OAuthException fault) =>
        ReturnTo(to, ("error", fault.Error), ("error_description", fault.Message));

    private static OAuthException? FaultOf(AuthorizationQuery request, string resource)
    {
        if (request.State?.Length > MAX_STATE_LENGTH)
            return new OAuthException(OAuthException.INVALID_REQUEST, "The state is too long.");
        if (request.ResponseType != CODE_RESPONSE)
            return new OAuthException(OAuthException.UNSUPPORTED_RESPONSE_TYPE, "Only the code response type is supported.");
        if (request.CodeChallengeMethod != CHALLENGE_METHOD || !IsChallenge(request.CodeChallenge))
            return new OAuthException(OAuthException.INVALID_REQUEST, "PKCE with an S256 code challenge is required.");

        return request.Resource is null || resource.IsSameResource(request.Resource)
            ? null
            : new OAuthException(OAuthException.INVALID_TARGET, "The resource is not this server's MCP endpoint.");
    }

    private static bool IsChallenge(string? challenge) =>
        challenge is { Length: >= MIN_CHALLENGE_LENGTH and <= AgentAuthorizationCode.MAX_CHALLENGE_LENGTH } && Base64Url.IsValid(challenge);

    private string ReturnTo(ClientReturn to, params IEnumerable<(string Name, string Value)> parameters)
    {
        if (to.State is { Length: <= MAX_STATE_LENGTH } state)
            parameters = parameters.Append(("state", state));

        return QueryStrings.Append(to.Address, parameters.Append(("iss", hasana.Root)));
    }
}
