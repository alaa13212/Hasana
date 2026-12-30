using System.Net;
using System.Text;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.RemoteService;
using Hasana.RemoteService.Server;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class ApiAccessTests(PostgresContainer postgres)
{
    /// <summary>The only calls anyone may make without a session: what a fresh install, signing in and the branding shown before it need.</summary>
    private static readonly string[] OPEN_TO_ANYONE =
    [
        "AboutService/GetAbout",
        "attachments/links/{token}",
        "branding/logos/{id:long}/{image}",
        "InviteService/Accept",
        "InviteService/Open",
        "OrganisationBrandingService/Get",
        "PasswordResetService/Open",
        "PasswordResetService/Request",
        "PasswordResetService/Reset",
        "public-forms/{key:guid}/pictures/{id:long}",
        "public-forms/files",
        "PublicFormService/GetPublicForm",
        "PublicFormService/GetSum",
        "PublicFormService/SendPublicForm",
        "SetupService/SetUp",
        "SignInService/FinishProviderSignIn",
        "SignInService/GetState",
        "SignInService/SignIn",
        "SignInService/SignInWithAdminSignInLink",
        "SignInService/SignOut",
        "SignInService/StartProviderSignIn",
    ];

    /// <summary>The calls whose answers carry a secret, and so are never compressed.</summary>
    private static readonly string[] SECRET_ANSWERS =
    [
        "AgentConsentService/Approve",
        "AgentConsentService/Deny",
        "AgentConsentService/Describe",
        "AuthenticatorCodeService/StartSetup",
        "DraftService/GetMyDrafts",
        "FormDraftService/GetFormDraft",
        "FormService/GetForm",
        "FormService/GetForms",
        "FormService/GetOfferedForms",
        "FormService/GetOpenForm",
        "FormService/ReplaceLink",
        "GitHubService/StartManifest",
        "InviteService/Invite",
        "InviteService/Resend",
        "PaletteService/Find",
        "PasswordResetService/CopyLink",
        "PublicFormService/GetPublicForm",
        "SavedSearchService/GetSavedSearch",
        "SavedSearchService/GetSavedSearches",
        "SavedSearchService/SaveSearch",
        "SignInService/FinishProviderSignIn",
        "SignInService/StartProviderSignIn",
        "SlackLinkService/Start",
        "TaskFormService/GetAssignmentForms",
        "TaskFormService/GetForm",
    ];

    [Fact]
    public async Task Every_API_call_needs_a_session_unless_it_is_open_to_anyone_on_purpose()
    {
        await using HasanaSession server = postgres.SharedSession();

        RouteEndpoint[] calls = server.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText!.StartsWith($"/{RemoteRoutes.PREFIX}/", StringComparison.Ordinal))
            .ToArray();

        Assert.NotEmpty(calls);
        Assert.Equal(OPEN_TO_ANYONE, calls.Where(IsOpenToAnyone).Select(Route).Order());
        Assert.All(calls.Where(call => !IsOpenToAnyone(call)), call => Assert.NotEmpty(call.Metadata.GetOrderedMetadata<IAuthorizeData>()));
    }

    [Fact]
    public async Task Only_answers_of_remote_calls_without_a_secret_may_be_compressed()
    {
        await using HasanaSession server = postgres.SharedSession();

        ILookup<bool, string> calls = server.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .ToLookup(endpoint => endpoint.Metadata.GetMetadata<CompressibleAnswer>() is not null, endpoint => endpoint.RoutePattern.RawText!);

        Assert.NotEmpty(calls[true]);
        Assert.All(calls[true], route => Assert.Matches($"^/{RemoteRoutes.PREFIX}/[A-Za-z]+Service/[A-Za-z]+$", route));
        Assert.Equal(SECRET_ANSWERS.Select(route => $"/{RemoteRoutes.PREFIX}/{route}"), calls[false].Where(route => route.Contains("Service/", StringComparison.Ordinal)).Order());
    }

    [Fact]
    public async Task A_large_answer_over_HTTPS_is_compressed()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        TestWorkspace.Member mona = await workspace.AddPersonAsync("Mona Al-Saud");
        IPrivateNoteService notes = workspace.Server.Api<IPrivateNoteService>(mona.Browser);
        long note = await notes.AddNoteAsync(TestContext.Current.CancellationToken);
        await notes.DescribeNoteAsync(new PrivateNoteTextForm { NoteId = note, Description = new string('a', 2000) }, TestContext.Current.CancellationToken);
        using HttpClient browser = workspace.Server.CreateDefaultClient(new CookieContainerHandler(mona.Browser));
        browser.BaseAddress = TlsProxyHandler.ADDRESS;
        browser.DefaultRequestHeaders.AcceptEncoding.ParseAdd("br");
        using StringContent content = new($"[{note}]", Encoding.UTF8, "application/json");

        using HttpResponseMessage answer = await browser.PostAsync($"/{RemoteRoutes.PREFIX}/PrivateNoteService/GetNote", content, TestContext.Current.CancellationToken);

        Assert.Equal("br", Assert.Single(answer.Content.Headers.ContentEncoding));
    }

    [Fact]
    public async Task Every_remote_call_open_to_anyone_refuses_more_than_64_kilobytes()
    {
        await using HasanaSession server = postgres.SharedSession();
        using HttpClient anyone = server.CreateClient();
        string body = $"[\"{new string('a', 64 * 1024)}\"]";

        foreach (string route in OPEN_TO_ANYONE.Where(route => route.Contains("Service/", StringComparison.Ordinal)))
        {
            using StringContent content = new(body, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await anyone.PostAsync($"/{RemoteRoutes.PREFIX}/{route}", content, TestContext.Current.CancellationToken);

            Assert.True(response.StatusCode == HttpStatusCode.RequestEntityTooLarge, $"{route} answered {response.StatusCode}.");
        }
    }

    [Fact]
    public async Task A_call_too_large_to_take_is_refused_in_words()
    {
        await using HasanaSession server = postgres.SharedSession();
        PasswordSignIn signIn = new() { Email = "layla@alnoor.example", Password = new string('a', 64 * 1024) };

        await TestWorkspace.AssertRefusedAsync(Refusal.TooMuchSent,
            () => server.Api<ISignInService>().SignInAsync(signIn, TestContext.Current.CancellationToken));
    }

    private static bool IsOpenToAnyone(RouteEndpoint call) => call.Metadata.GetMetadata<IAllowAnonymous>() is not null;

    private static string Route(RouteEndpoint call) => call.RoutePattern.RawText![(RemoteRoutes.PREFIX.Length + 2)..];
}
