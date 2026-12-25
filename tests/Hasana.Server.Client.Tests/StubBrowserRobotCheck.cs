using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserRobotCheck" /> that records where the check was shown and answers what the test sets.</summary>
internal sealed class StubBrowserRobotCheck : IBrowserRobotCheck
{
    /// <summary>The checks shown, in order.</summary>
    public List<RobotCheckPlace> Started { get; } = new();

    /// <summary>What the check gives next.</summary>
    public RobotCheckAnswer Answer { get; set; } = new("a-pass", IsReached: true);

    /// <summary>The checks whose answer was read, in order.</summary>
    public List<RobotCheckPlace> Asked { get; } = new();

    /// <summary>How many times the check was taken off the page.</summary>
    public int Ends { get; private set; }

    /// <summary>How many times the check was to give another answer.</summary>
    public int Renewals { get; private set; }

    public Task StartAsync(RobotCheckPlace place)
    {
        Started.Add(place);
        return Task.CompletedTask;
    }

    public Task<RobotCheckAnswer> ReadAsync(RobotCheckPlace place)
    {
        Asked.Add(place);
        return Task.FromResult(Answer);
    }

    public Task RenewAsync()
    {
        Renewals++;
        return Task.CompletedTask;
    }

    public Task EndAsync()
    {
        Ends++;
        return Task.CompletedTask;
    }
}
