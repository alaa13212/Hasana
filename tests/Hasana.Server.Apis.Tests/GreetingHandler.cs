using Hasana.Application.Jobs;

namespace Hasana.Server.Apis.Tests;

public sealed class GreetingHandler(GreetingInbox inbox) : IJobHandler<Greeting>
{
    public const string FAILURE = "The greeting handler was set to fail.";

    public Task HandleAsync(Greeting job, CancellationToken cancellationToken)
    {
        inbox.Received.TrySetResult(job.From);
        if (inbox.ShouldFail)
            throw new InvalidOperationException(FAILURE);

        return Task.CompletedTask;
    }
}
