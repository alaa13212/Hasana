namespace Hasana.Server.Client.Browser;

/// <summary>The check of Cloudflare Turnstile that the visitor is a person, one to a page. Nothing is asked of Cloudflare before <see cref="StartAsync" />.</summary>
public interface IBrowserRobotCheck
{
    /// <summary>Shows the check at <paramref name="place" />; one that cannot be reached shows nothing.</summary>
    Task StartAsync(RobotCheckPlace place);

    /// <summary>What the check at <paramref name="place" /> gave, waiting while it works without the visitor, and starting it again when it could not be reached.</summary>
    Task<RobotCheckAnswer> ReadAsync(RobotCheckPlace place);

    /// <summary>Has the check give another answer.</summary>
    Task RenewAsync();

    /// <summary>Takes the check off the page.</summary>
    Task EndAsync();
}
