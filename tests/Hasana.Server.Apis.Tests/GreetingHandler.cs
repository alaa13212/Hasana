using Hasana.Application.Jobs;

namespace Hasana.Server.Apis.Tests;

public sealed class GreetingHandler : IJobHandler<Greeting>
{
    public TaskCompletionSource<string> Received { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task HandleAsync(Greeting job, CancellationToken cancellationToken)
    {
        Received.TrySetResult(job.From);
        return Task.CompletedTask;
    }
}
