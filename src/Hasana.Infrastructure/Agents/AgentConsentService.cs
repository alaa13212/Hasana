using Hasana.Application.Agents;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Agents;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.SignIn;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentConsentService(HasanaDbContext db, IAgentApprovals approvals, IProviderSignIns providerSignIns, ICurrentSession session) : IAgentConsentService
{
    public async Task<ConsentView> DescribeAsync(AuthorizationQuery request, CancellationToken cancellationToken)
    {
        AuthorizationCheck check = await approvals.CheckAsync(request, cancellationToken);
        long personId = session.RequirePersonId();
        string personName = await db.People.Where(person => person.Id == personId).Select(person => person.Name).SingleAsync(cancellationToken);
        string organisation = await db.Organisations.Select(candidate => candidate.Name).SingleAsync(cancellationToken);
        return new ConsentView(check.Client.Name, check.Client.Host, check.ReturnAddress, RedirectAddress.IsLoopback(check.ReturnAddress),
            organisation, personName, check.FaultAddress);
    }

    public async Task<string> ApproveAsync(ApproveAgentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        AuthorizationCheck check = await approvals.CheckAsync(form.Request, cancellationToken);
        if (check.FaultAddress is { } fault)
            return fault;

        AgentApproval approval = new(session.RequirePersonId(), form.Request, form.Access);
        return await session.GetProviderRefreshTokenAsync() is null
            ? await approvals.IssueAsync(approval, null, cancellationToken)
            : await providerSignIns.StartAsync(new ProviderSignInStart { HasanaAddress = form.HasanaAddress }, approval, cancellationToken);
    }

    public async Task<string> DenyAsync(AuthorizationQuery request, CancellationToken cancellationToken)
    {
        AuthorizationCheck check = await approvals.CheckAsync(request, cancellationToken);
        return approvals.FaultAddress(new ClientReturn(check.ReturnAddress, request.State), new OAuthException(OAuthException.ACCESS_DENIED, "The person did not allow the connection."));
    }
}
