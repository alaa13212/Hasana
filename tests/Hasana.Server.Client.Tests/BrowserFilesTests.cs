using System.Net;
using System.Text.Json;
using Bunit.TestDoubles;
using Hasana.Server.Client.Browser;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Tests;

public sealed class BrowserFilesTests : LocalisedContextBase
{
    [Theory]
    [InlineData(true, "/authenticator-code?return-to=%2Fprojects%2F1")]
    [InlineData(false, null)]
    public async Task A_file_held_back_for_a_missing_code_opens_the_authenticator_code_page_and_another_refused_one_does_not(bool isHeldBack, string? opened)
    {
        Services.AddSingleton<IJSRuntime>(new Module(new { Name = "plan.pdf", Size = 7, Status = (int)HttpStatusCode.Forbidden, Body = string.Empty, IsHeldBack = isHeldBack }));
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo("/projects/1");
        FileToSend file = new(new OfferedFile("a", "plan.pdf", 7), new FileDestination("/files", 10));

        SentFile sent = await Services.GetRequiredService<IBrowserFiles>().SendOfferedAsync(file, _ => { });

        Assert.Equal(new SentFile("plan.pdf", 7), sent);
        Assert.Equal(opened, navigation.History.FirstOrDefault(step => step.Options.ForceLoad)?.Uri);
    }

    /// <summary><paramref name="answer" /> as it is read from the browser.</summary>
    private static TValue AnswerAs<TValue>(object answer) => JsonSerializer.SerializeToElement(answer, JsonSerializerOptions.Web).Deserialize<TValue>(JsonSerializerOptions.Web)!;

    /// <summary>A browser whose module answers every call with <paramref name="answer" />.</summary>
    private sealed class Module(object answer) : IJSRuntime, IJSObjectReference
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => ValueTask.FromResult(this is TValue module ? module : AnswerAs<TValue>(answer));

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => ValueTask.FromResult(this is TValue module ? module : AnswerAs<TValue>(answer));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
