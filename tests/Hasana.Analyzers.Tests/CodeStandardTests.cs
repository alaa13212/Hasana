namespace Hasana.Analyzers.Tests;

public sealed class CodeStandardTests
{
    private const string EF_CORE = """
        namespace Microsoft.EntityFrameworkCore { public class DbContext { } public class DbSet<T> { } public interface IEntityTypeConfiguration<T> { } }
        namespace Sample { using Microsoft.EntityFrameworkCore;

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
    [InlineData("Sample.Infrastructure", "interface ILink { }", "HSN0019")]
    [InlineData("Sample.Server.Apis", "interface ILink { }", "HSN0019")]
    public async Task Each_layer_breach_raises_its_diagnostic(string assemblyName, string source, string id)
    {
        string[] ids = await AnalyzerRun.IdsInAsync(assemblyName, ("Sample/Db.cs", EF_CORE + source + " }"));

        Assert.Contains(id, ids);
    }

    [Theory]
    [InlineData("Sample.Domain", "public interface ILink { }", "HSN0019")]
    [InlineData("Sample.Application", "public interface ILink { }", "HSN0019")]
    [InlineData("Sample.Infrastructure", "class Db : DbContext { DbSet<System.Uri>? Uris { get; } }", "HSN0017")]
    [InlineData("Sample.Infrastructure", "class UriConfiguration : IEntityTypeConfiguration<System.Uri> { }", "HSN0018")]
    public async Task Each_layer_holding_its_own_types_raises_nothing(string assemblyName, string source, string id)
    {
        string[] ids = await AnalyzerRun.IdsInAsync(assemblyName, ("Sample/Db.cs", EF_CORE + source + " }"));

        Assert.DoesNotContain(id, ids);
    }
}
