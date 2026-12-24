using System.Net;

namespace Hasana.RemoteService.Tests;

/// <summary>What a refused call allocates, measured over the whole process while no other test runs.</summary>
[CollectionDefinition(nameof(RemoteCallMemoryTests), DisableParallelization = true)]
[Collection(nameof(RemoteCallMemoryTests))]
public sealed class RemoteCallMemoryTests
{
    [Fact]
    public async Task A_million_arguments_too_many_are_refused_without_being_kept()
    {
        await using CalculatorServer server = await CalculatorServer.StartAsync(TestContext.Current.CancellationToken);
        string body = $"[{string.Join(',', Enumerable.Repeat('0', 1_000_000))}]";
        long before = GC.GetTotalAllocatedBytes(precise: true);

        using HttpResponseMessage response = await server.PostAsync("DivideByZero", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.InRange(GC.GetTotalAllocatedBytes(precise: true) - before, 0, 30_000_000);
    }
}
