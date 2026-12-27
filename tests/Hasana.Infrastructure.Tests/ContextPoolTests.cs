using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.DependencyInjection;
using Hasana.Infrastructure.LiveUpdates;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.Tests;

/// <summary>The database contexts that scopes take from the pool.</summary>
public sealed class ContextPoolTests : IAsyncDisposable
{
    private readonly ServiceProvider _services = BuildServices();

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_context_used_again_reaches_the_services_of_its_new_scope_only(bool isAsync)
    {
        IServiceScope first = _services.CreateScope();
        HasanaDbContext pooled = ContextOf(first);
        ILiveReach reach = pooled.Scoped<ILiveReach>();
        Assert.Same(first.ServiceProvider.GetRequiredService<ILiveReach>(), reach);

        if (isAsync)
            await ((IAsyncDisposable)first).DisposeAsync();
        else
            first.Dispose();

        Assert.Throws<InvalidOperationException>(pooled.Scoped<ILiveReach>);
        using IServiceScope second = _services.CreateScope();
        Assert.Same(pooled, ContextOf(second));
        Assert.Same(second.ServiceProvider.GetRequiredService<ILiveReach>(), pooled.Scoped<ILiveReach>());
        Assert.NotSame(reach, pooled.Scoped<ILiveReach>());
    }

    [Fact]
    public void Scopes_open_together_have_a_context_each()
    {
        using IServiceScope first = _services.CreateScope();
        using IServiceScope second = _services.CreateScope();

        Assert.NotSame(ContextOf(first), ContextOf(second));
        Assert.Same(ContextOf(first), ContextOf(first));
        Assert.Same(first.ServiceProvider.GetRequiredService<ILiveReach>(), ContextOf(first).Scoped<ILiveReach>());
        Assert.Same(second.ServiceProvider.GetRequiredService<ILiveReach>(), ContextOf(second).Scoped<ILiveReach>());
    }

    private static HasanaDbContext ContextOf(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<HasanaDbContext>();

    private static ServiceProvider BuildServices()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Hasana"] = "Host=localhost" }).Build();
        return new ServiceCollection().AddLogging().AddSingleton(configuration).AddInfrastructure(configuration, shouldRunJobs: false).BuildServiceProvider();
    }
}
