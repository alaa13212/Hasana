using Hasana.Application.Branding;
using Hasana.Application.SignIn;
using Hasana.RemoteService;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Offline;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Reading;

/// <summary><see cref="IFirstReads" /> over <c>js/firstReads.js</c>.</summary>
internal sealed class FirstReads(IJSRuntime js, IEarlyAnswers early) : IFirstReads
{
    private const string MODULE = "./js/firstReads.js";
    private const string TAKE = "take";

    private readonly ScriptModule _module = new(js, MODULE);

    public void Offer()
    {
        EarlyBatch batch = early.Start();
        batch.Offer(new EarlyRead(StoredReads.BRANDING), () => TakeAsync<OrganisationBranding>(StoredReads.BRANDING));
        batch.Offer(new EarlyRead(StoredReads.STATE), () => TakeAsync<SignInState>(StoredReads.STATE));
    }

    /// <summary>What Hasana answered to <paramref name="route" />; null when the app has to ask for itself.</summary>
    private async Task<object?> TakeAsync<TResult>(string route) =>
        await _module.TryCallAsync<byte[]>(TAKE, route) is { } envelope ? RemoteAnswerReader.Read<TResult>(envelope) : null;
}
