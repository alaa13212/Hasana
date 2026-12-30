using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Components;

internal sealed class RuleUseLookup(IRuleUseService uses, TimeProvider clock, ILogger<RuleUseLookup> logger) : IRuleUseLookup
{
    public async Task<RulesAndFormsInUse?> FindAsync(RuleUseQuery query, CancellationToken cancellationToken)
    {
        using CancellationTokenSource limit = new(IRuleUseLookup.READ_LIMIT, clock);
        using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        try
        {
            return await uses.FindRulesAndFormsUsingAsync(query, either.Token).WaitAsync(either.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception exception) when (exception is HttpRequestException or RemoteServiceException or RefusedException or OperationCanceledException)
        {
            logger.LogWarning(exception, "Rules: looking for those that use {Thing} {Ids} failed or timed out; it can be removed without a warning.", query.Thing, string.Join(',', query.Ids));
            return null;
        }
    }
}
