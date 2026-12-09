namespace Hasana.Analyzers.Tests;

public sealed class CodeStandardTests
{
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
}
