using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserRobotCheck" /> over <c>js/turnstile.js</c>.</summary>
internal sealed class BrowserRobotCheck(IJSRuntime js) : IBrowserRobotCheck
{
    private const string MODULE = "./js/turnstile.js";
    private const string START = "start";
    private const string READ = "read";
    private const string RENEW = "renew";
    private const string END = "end";

    private readonly ScriptModule _module = new(js, MODULE);

    public Task StartAsync(RobotCheckPlace place) => _module.TryCallAsync<object>(START, place);

    public async Task<RobotCheckAnswer> ReadAsync(RobotCheckPlace place) => await _module.TryCallAsync<RobotCheckAnswer>(READ, place) ?? new RobotCheckAnswer(null, IsReached: false);

    public Task RenewAsync() => _module.TryCallAsync<object>(RENEW);

    public Task EndAsync() => _module.TryCallAsync<object>(END);
}
