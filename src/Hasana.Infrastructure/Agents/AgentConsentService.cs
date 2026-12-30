using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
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
        return ConsentView.From(check.Client, new ConsentReadout(check.ReturnAddress, organisation, personId, personName, check.FaultAddress));
    }

    public async Task<string> ApproveAsync(ApproveAgentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        AuthorizationCheck check = await approvals.CheckAsync(form.Request, cancellationToken);
        if (check.FaultAddress is { } fault)
            return fault;

        long personId = session.RequirePersonId();
        if (form.PersonId != personId)
            throw new RefusedException(Refusal.AgentPersonChanged);

        AgentApproval approval = new(personId, form.Request, form.Access);
        SessionSignIn signIn = await session.GetSignInAsync();
        return signIn.ProviderRefreshToken is null
            ? await approvals.IssueAsync(approval, signIn, cancellationToken)
            : await providerSignIns.StartAsync(new ProviderSignInStart { HasanaAddress = form.HasanaAddress }, approval, cancellationToken);
    }

    public async Task<string> DenyAsync(AuthorizationQuery request, CancellationToken cancellationToken)
    {
        AuthorizationCheck check = await approvals.CheckAsync(request, cancellationToken);
        return approvals.FaultAddress(new ClientReturn(check.ReturnAddress, request.State), new OAuthException(OAuthException.ACCESS_DENIED, "The person did not allow the connection."));
    }
}
