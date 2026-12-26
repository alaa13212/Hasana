namespace Hasana.Analyzers.Tests;

public sealed class CodeStandardTests
{
    private const string EF_CORE = """
        namespace Microsoft.EntityFrameworkCore { public class DbContext { } public class DbSet<T> { } public interface IEntityTypeConfiguration<T> { } }
        namespace Sample { using Microsoft.EntityFrameworkCore;

        """;

    private const string DEPENDENCY_INJECTION = """
        namespace Microsoft.EntityFrameworkCore { public class DbContext { } }
        namespace Microsoft.Extensions.Hosting { public interface IHostedService { } }
        namespace Microsoft.Extensions.DependencyInjection
        {
            public interface IServiceCollection { }
            public static class ServiceCollectionServiceExtensions
            {
                public static IServiceCollection AddScoped<TService>(this IServiceCollection services) where TService : class => services;
                public static IServiceCollection AddScoped<TService>(this IServiceCollection services, System.Func<System.IServiceProvider, TService> implementationFactory) where TService : class => services;
                public static IServiceCollection AddScoped<TService, TImplementation>(this IServiceCollection services) where TImplementation : class, TService => services;
                public static IServiceCollection AddSingleton<TService>(this IServiceCollection services, TService implementationInstance) where TService : class => services;
                public static IServiceCollection AddHostedService<THostedService>(this IServiceCollection services) where THostedService : class, Microsoft.Extensions.Hosting.IHostedService => services;
            }
        }
        namespace Microsoft.Extensions.DependencyInjection.Extensions
        {
            public static class ServiceCollectionDescriptorExtensions
            {
                public static void TryAddKeyedSingleton<TService, TImplementation>(this IServiceCollection services, object key) where TImplementation : class, TService { }
            }
        }
        namespace Sample { using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.DependencyInjection.Extensions; using Microsoft.Extensions.Hosting;
        sealed class Db : Microsoft.EntityFrameworkCore.DbContext { }

        """;

    private const string CLEAN = """
        using System;
        using System.Threading;

        namespace Sample;

        /// <summary>A pausable clock.</summary>
        public sealed class Clock : IDisposable
        {
            private const int LIMIT = 3;

            public event EventHandler? Paused;

            private bool _isPaused;

            public bool IsPaused => _isPaused;

            public Clock() => Paused += OnPaused;

            public void Dispose() => Paused -= OnPaused;

            public bool Pause(int at, CancellationToken cancellation)
            {
                bool didPause = !_isPaused && at < LIMIT;
                _isPaused = true;
                return didPause;
            }

            private void OnPaused(object? sender, EventArgs args)
            {
            }
        }
        """;

    [Fact]
    public async Task A_tool_of_agents_may_take_three_arguments()
    {
        string[] ids = await AnalyzerRun.IdsAsync(("Sample/A.cs", "class McpServerToolAttribute : System.Attribute { } class A { [McpServerTool] public void M(int a, int b, int c) { } }"));

        Assert.DoesNotContain("HSN0009", ids);
    }

    [Fact]
    public async Task Code_that_follows_the_standards_raises_nothing()
    {
        string[] ids = await AnalyzerRun.IdsAsync(("Sample/Clock.cs", CLEAN));

        Assert.Empty(ids);
    }

    [Theory]
    [InlineData("HSN0001", "class A { void M() { // what\n } }")]
    [InlineData("HSN0002", "/// <summary>\n/// One.\n/// Two.\n/// Three.\n/// Four.\n/// </summary>\nclass A { }")]
    [InlineData("HSN0003", "/// <summary>A. ponytail: later.</summary>\nclass A { }")]
    [InlineData("HSN0004", "partial class A { }")]
    [InlineData("HSN0005", "class B { }")]
    [InlineData("HSN0006", "class A { void M() { } int _x; }")]
    [InlineData("HSN0007", "class A { bool Ready => true; }")]
    [InlineData("HSN0008", "abstract class A { }")]
    [InlineData("HSN0009", "class A { void M(int a, int b, int c) { } }")]
    [InlineData("HSN0010", "class A { static event System.Action? Changed; }")]
    [InlineData("HSN0011", "class A { event System.Action? Changed; void M() => Changed += () => { }; }")]
    [InlineData("HSN0015", "class A { int M(int[] v) { foreach (int i in v)\n if (i > 1)\n return i;\n return 0; } }")]
    [InlineData("HSN0014", "static class A { static int Twice(this int value) => value * 2; }")]
    [InlineData("HSN0016", "static class A { static string Text(int value) => value.ToString(); static string Text(long value) => value.ToString(); }")]
    public async Task Each_breach_raises_its_diagnostic(string id, string source)
    {
        string[] ids = await AnalyzerRun.IdsAsync(("Sample/A.cs", source));

        Assert.Contains(id, ids);
    }

    [Fact]
    public async Task Service_registration_outside_its_file_raises_HSN0013()
    {
        const string source = """
            namespace Microsoft.Extensions.DependencyInjection { public interface IServiceCollection { } }
            static class A { static Microsoft.Extensions.DependencyInjection.IServiceCollection AddA(this Microsoft.Extensions.DependencyInjection.IServiceCollection services) => services; }
            """;

        string[] ids = await AnalyzerRun.IdsAsync(("Sample/A.cs", source));

        Assert.Contains("HSN0013", ids);
    }

    [Fact]
    public async Task One_generic_method_raises_nothing()
    {
        const string source = "static class A { static string Text<T>(T value) where T : System.IFormattable => value.ToString(null, null); static string Text(int value, int width) => value.ToString().PadLeft(width); }";

        string[] ids = await AnalyzerRun.IdsAsync(("Sample/A.cs", source));

        Assert.Empty(ids);
    }

    [Theory]
    [InlineData("Sample.Infrastructure", "class Team { } class Db : DbContext { DbSet<Team>? Teams { get; } }", "HSN0017")]
    [InlineData("Sample.Application", "class Team { } class TeamConfiguration : IEntityTypeConfiguration<Team> { }", "HSN0018")]
    public async Task Each_layer_breach_raises_its_diagnostic(string assemblyName, string source, string id)
    {
        string[] ids = await AnalyzerRun.IdsInAsync(assemblyName, ("Sample/Db.cs", EF_CORE + source + " }"));

        Assert.Contains(id, ids);
    }

    [Theory]
    [InlineData("Sample.Infrastructure", "class Db : DbContext { DbSet<System.Uri>? Uris { get; } }", "HSN0017")]
    [InlineData("Sample.Infrastructure", "class UriConfiguration : IEntityTypeConfiguration<System.Uri> { }", "HSN0018")]
    public async Task Each_layer_holding_its_own_types_raises_nothing(string assemblyName, string source, string id)
    {
        string[] ids = await AnalyzerRun.IdsInAsync(assemblyName, ("Sample/Db.cs", EF_CORE + source + " }"));

        Assert.DoesNotContain(id, ids);
    }

    [Theory]
    [InlineData("Sample.Domain", "interface ILink { } sealed class Link : ILink { } static class R { static void Add(IServiceCollection s) => s.AddScoped<ILink, Link>(); }")]
    [InlineData("Sample.Infrastructure", "interface ILink { } sealed class Link : ILink { } static class R { static void Add(IServiceCollection s) => s.TryAddKeyedSingleton<ILink, Link>(1); }")]
    [InlineData("Sample.Infrastructure", "sealed class Worker : IHostedService { } static class R { static void Add(IServiceCollection s) => s.AddHostedService<Worker>(); }")]
    [InlineData("Sample.Infrastructure", "interface ILink { } sealed class Link(Db db, System.TimeProvider clock, ILink next) : ILink { } static class R { static void Add(IServiceCollection s) => s.AddScoped<ILink, Link>(); }")]
    [InlineData("Sample.Infrastructure", "sealed record Ceiling(int Megabytes); interface ILink { } sealed class Link(Ceiling ceiling) : ILink { } static class R { static void Add(IServiceCollection s) { s.AddSingleton(new Ceiling(1)); s.AddScoped<ILink, Link>(); } }")]
    [InlineData("Sample.Infrastructure", "interface ILink { } sealed record Link(ILink Next) : ILink; static class R { static void Add(IServiceCollection s) => s.AddScoped<ILink, Link>(); }")]
    [InlineData("Sample.Infrastructure", "static class R { static void Add(IServiceCollection s) => s.AddScoped(provider => new Db()); }")]
    public async Task A_service_behind_an_interface_from_its_layer_raises_nothing(string assemblyName, string source)
    {
        string[] ids = await AnalyzerRun.IdsInAsync(assemblyName, ("Sample/Registrations.cs", DEPENDENCY_INJECTION + source + " }"));

        Assert.Empty(ids.Intersect(["HSN0019", "HSN0020"]));
    }

    [Theory]
    [InlineData("Sample.Infrastructure", "sealed class Link { } static class R { static void Add(IServiceCollection s) => s.AddScoped<Link>(); }", "HSN0019")]
    [InlineData("Sample.Infrastructure", "sealed class Link : System.IDisposable { public void Dispose() { } } static class R { static void Add(IServiceCollection s) => s.AddScoped<System.IDisposable, Link>(); }", "HSN0019")]
    [InlineData("Sample.Server", "interface ILink { } sealed class Link : ILink { } static class R { static void Add(IServiceCollection s) => s.AddScoped<ILink, Link>(); }", "HSN0019")]
    [InlineData("Sample.Infrastructure", "interface ILink { } sealed class Clock { } sealed class Link(Clock clock) : ILink { } static class R { static void Add(IServiceCollection s) => s.AddScoped<ILink, Link>(); }", "HSN0020")]
    [InlineData("Sample.Infrastructure", "sealed class Clock { } sealed class Worker(Clock clock) : IHostedService { } static class R { static void Add(IServiceCollection s) => s.AddHostedService<Worker>(); }", "HSN0020")]
    public async Task A_service_breach_raises_its_diagnostic(string assemblyName, string source, string id)
    {
        string[] ids = await AnalyzerRun.IdsInAsync(assemblyName, ("Sample/Registrations.cs", DEPENDENCY_INJECTION + source + " }"));

        Assert.Contains(id, ids);
    }

    [Theory]
    [InlineData("Sample.Domain", "Sample.Application", "")]
    [InlineData("Sample.Application", "Sample.Infrastructure", "")]
    [InlineData("Sample.Infrastructure", "Sample.Server", "")]
    [InlineData("Sample.Server.Apis", "Sample.Server", "")]
    [InlineData("Sample.Infrastructure", "Sample.Application", "HSN0019")]
    [InlineData("Sample.Application", "Sample.Domain", "HSN0019")]
    [InlineData("Sample.Server", "Sample.Server.Apis", "HSN0019")]
    public async Task A_service_may_implement_interfaces_only_from_the_layers_its_layer_allows(string interfaceLayer, string serviceLayer, string expected)
    {
        const string service = "sealed class Link : Lower.ILink { } static class R { static void Add(IServiceCollection s) => s.AddScoped<Lower.ILink, Link>(); }";

        string[] ids = await AnalyzerRun.IdsAboveAsync(
            (interfaceLayer, "namespace Lower { public interface ILink { } }"),
            (serviceLayer, DEPENDENCY_INJECTION + service + " }"));

        Assert.Equal(expected, string.Join(",", ids.Intersect(["HSN0019", "HSN0020"])));
    }
}
