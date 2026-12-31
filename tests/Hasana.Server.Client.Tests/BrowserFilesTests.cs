using System.Net;
using System.Text.Json;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Server.Client.Browser;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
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

    [Fact]
    public async Task A_script_that_does_not_load_is_asked_for_at_a_new_address_until_it_loads()
    {
        const string loading = "./js/files.js?retry=2";
        foreach (string address in new[] { "./js/files.js", "./js/files.js?retry=1" })
        {
            StubModuleLoading failing = new(address);
            JSInterop.AddInvocationHandler(failing);
            failing.Fail();
        }

        BunitJSModuleInterop module = JSInterop.SetupModule(loading);
        module.Mode = JSRuntimeMode.Loose;
        IBrowserFiles files = Services.GetRequiredService<IBrowserFiles>();

        List<int> notSent = new();
        for (int attempt = 0; attempt < 4; attempt++)
            notSent.Add((await files.SendAsync(default, new FileDestination("/files", 10), CancellationToken.None)).Count(file => file.IsUnnamed));

        Assert.Equal([1, 1, 0, 0], notSent);
        Assert.Equal(["./js/files.js", "./js/files.js?retry=1", loading, loading], JSInterop.Invocations["import"].Select(invocation => invocation.Arguments[0]));
        Assert.Equal(2, JSInterop.Invocations["Reflect.set"].Count);
        Assert.Equal(2, module.Invocations["send"].Count);
    }

    [Fact]
    public async Task Files_are_chosen_without_a_script_of_the_app()
    {
        BunitJSModuleInterop input = JSInterop.SetupModule(invocation => invocation.Identifier == "Object");
        input.Mode = JSRuntimeMode.Loose;

        await Services.GetRequiredService<IBrowserFiles>().OpenAsync(default);

        Assert.Single(input.Invocations["click"]);
        Assert.Empty(JSInterop.Invocations["import"]);
    }

    [Fact]
    public async Task Taken_files_are_sent_by_the_copy_of_the_script_that_keeps_them()
    {
        const string loading = "./js/files.js?retry=1";
        StubModuleLoading failing = new("./js/files.js");
        JSInterop.AddInvocationHandler(failing);
        failing.Fail();
        BunitJSModuleInterop module = JSInterop.SetupModule(loading);
        module.Setup<OfferedFile[]>("take", _ => true).SetResult([new OfferedFile("a", "plan.pdf", 7)]);
        module.Mode = JSRuntimeMode.Loose;
        IBrowserFiles files = Services.GetRequiredService<IBrowserFiles>();

        Assert.Null(await files.TakeAsync(default));
        OfferedFile taken = Assert.Single((await files.TakeAsync(default))!);

        Assert.Equal(new OfferedFile("a", "plan.pdf", 7) { Script = loading }, taken);
        _ = files.SendOfferedAsync(new FileToSend(taken, new FileDestination("/files", 10)), _ => { });
        Assert.Single(module.Invocations["sendOffered"]);
    }

    [Fact]
    public async Task A_script_that_never_answers_is_given_up_in_time_and_asked_for_at_a_new_address()
    {
        FakeTimeProvider clock = new();
        Services.AddSingleton<TimeProvider>(clock);
        JSInterop.AddInvocationHandler(new StubModuleLoading("./js/files.js"));
        BunitJSModuleInterop module = JSInterop.SetupModule("./js/files.js?retry=1");
        module.Setup<OfferedFile[]>("take", _ => true).SetResult([new OfferedFile("a", "plan.pdf", 7)]);
        module.Mode = JSRuntimeMode.Loose;
        IBrowserFiles files = Services.GetRequiredService<IBrowserFiles>();

        Task<IReadOnlyList<OfferedFile>?> taking = files.TakeAsync(default);
        Assert.False(taking.IsCompleted);
        clock.Advance(IBrowserFiles.LOAD_LIMIT);

        Assert.Null(await taking);
        Assert.Single((await files.TakeAsync(default))!);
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
