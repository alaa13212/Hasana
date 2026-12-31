using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

public sealed class KeptAliveSaveHandlerTests
{
    [Theory]
    [InlineData("api/app/DraftService/SaveDraft", 100, true)]
    [InlineData("api/app/DraftService/SaveDraft", 40_000, false)]
    [InlineData("api/app/DraftService/GetDraft", 100, false)]
    [InlineData("api/app/FormDraftService/SaveFormDraft", 100, true)]
    [InlineData("api/app/TaskService/DescribeTask", 100, true)]
    [InlineData("api/app/TaskService/DescribeTask", 40_000, false)]
    [InlineData("api/app/TaskService/LeaveTaskDescription", 2, true)]
    [InlineData("api/app/ProjectOverviewService/DescribeProject", 100, true)]
    [InlineData("api/app/ProjectOverviewService/LeaveProjectDescription", 2, true)]
    [InlineData("api/app/GoalService/Describe", 100, true)]
    [InlineData("api/app/GoalService/LeaveDescription", 2, true)]
    [InlineData("api/app/ProjectTemplateService/DescribeTemplate", 100, true)]
    [InlineData("api/app/TaskTemplateService/DescribeTask", 100, true)]
    [InlineData("api/app/PrivateNoteService/RenameNote", 100, true)]
    [InlineData("api/app/PrivateNoteService/DescribeNote", 100, true)]
    [InlineData("api/app/PrivateNoteService/AddToNote", 100, true)]
    [InlineData("api/app/TaskService/RenameTask", 100, false)]
    public async Task Only_a_small_enough_save_of_a_draft_or_description_outlives_the_page(string route, int length, bool isKeptAlive)
    {
        Recording server = new();
        using HttpMessageInvoker http = new(new KeptAliveSaveHandler { InnerHandler = server });
        using HttpRequestMessage request = new(HttpMethod.Post, new Uri($"http://localhost/{route}"));
        request.Content = new StringContent(new string('a', length));

        await http.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(isKeptAlive, server.IsKeptAlive);
    }

    /// <summary>A server that notes whether the last call asked to be kept alive.</summary>
    private sealed class Recording : HttpMessageHandler
    {
        public bool IsKeptAlive { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            IsKeptAlive = request.Options.TryGetValue(
                    new HttpRequestOptionsKey<IDictionary<string, object>>("WebAssemblyFetchOptions"),
                    out IDictionary<string, object>? options)
                && options.TryGetValue("keepalive", out object? value)
                && value is true;
            return Task.FromResult(new HttpResponseMessage());
        }
    }
}
