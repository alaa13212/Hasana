using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Hasana.RemoteService;

namespace Hasana.Application.Tests;

/// <summary>What the client reads from every kind of answer a remote method gives.</summary>
public sealed class AnswerShapeTests
{
    private const int CUTS = 12;

    /// <summary>JSON whose texts are written with escapes.</summary>
    private static readonly JsonSerializerOptions ESCAPED = new() { Encoder = JavaScriptEncoder.Default };

    /// <summary>JSON of only the parts that are read, without those worked out from them.</summary>
    private static readonly JsonSerializerOptions READ_PARTS = new(RemoteJson.OPTIONS) { TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { RemoveUnread } } };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<Type> Answers =>
    [
        .. typeof(AssemblyMarker).Assembly.GetTypes()
            .Where(type => type.GetCustomAttribute<RemoteServiceAttribute>() is not null)
            .SelectMany(service => service.GetMethods())
            .Where(method => method.ReturnType.IsGenericType)
            .Select(method => method.ReturnType.GetGenericArguments()[0])
            .Distinct()
            .OrderBy(type => type.ToString(), StringComparer.Ordinal),
    ];

    [Theory]
    [MemberData(nameof(Answers))]
    public async Task An_answer_read_at_once_equals_the_one_read_through_its_envelope(Type answer) => await CallAsync(nameof(CompareAsync), answer);

    [Theory]
    [MemberData(nameof(Answers))]
    public async Task An_answer_cut_off_midway_fails(Type answer) => await CallAsync(nameof(CutAsync), answer);

    private static async Task CompareAsync<TResult>()
    {
        int variants = 1;
        for (int variant = 0; variant < variants; variant++)
        {
            SampleAnswer sample = new(variant);
            JsonNode? node = sample.Build(typeof(TResult));
            variants = Math.Max(variants, sample.Variants);
            if (node is null)
                continue;

            string sent = node.ToJsonString(variant % 2 == 0 ? RemoteJson.OPTIONS : ESCAPED);
            RemoteAnswer<TResult> atOnce = await AskAsync<TResult>($$"""{"status":"Ok","result":{{sent}}}""");
            RemoteAnswer<TResult> throughEnvelope = await AskAsync<TResult>($$"""{"status":"Ok","result":{{sent}},"message":""}""");

            Assert.Null(throughEnvelope.Json);
            Assert.NotNull(atOnce.Json);
            Assert.Equal(sent, Encoding.UTF8.GetString(atOnce.Json.Value.Span));
            Assert.Equal(TextOf(throughEnvelope), TextOf(atOnce));
        }
    }

    private static async Task CutAsync<TResult>()
    {
        string envelope = $$"""{"status":"Ok","result":{{new SampleAnswer(1).Build(typeof(TResult))!.ToJsonString(RemoteJson.OPTIONS)}}}""";
        for (int cut = 0; cut < CUTS; cut++)
        {
            string part = envelope[..(envelope.Length - 1 - (envelope.Length - 1) * cut / CUTS)];
            await Assert.ThrowsAsync<RemoteServiceException>(() => AskAsync<TResult>(part));
        }
    }

    /// <summary>Runs the method called <paramref name="name" /> for answers of type <paramref name="answer" />.</summary>
    private static Task CallAsync(string name, Type answer) =>
        (Task)typeof(AnswerShapeTests).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(answer).Invoke(null, null)!;

    private static string TextOf<TResult>(RemoteAnswer<TResult> answer) => JsonSerializer.Serialize(answer.Value, READ_PARTS);

    private static void RemoveUnread(JsonTypeInfo form)
    {
        foreach (JsonPropertyInfo part in form.Properties.Where(part => part.Set is null && part.AssociatedParameter is null).ToList())
            form.Properties.Remove(part);
    }

    /// <summary>What a call returns when the server sends <paramref name="envelope" />.</summary>
    private static async Task<RemoteAnswer<TResult>> AskAsync<TResult>(string envelope)
    {
        using HttpClient http = new(new FixedServer(envelope));
        http.BaseAddress = new Uri("https://hasana.example/");
        return await new RemoteServiceInvoker(http, []).AskAsync<TResult>("Any/Answer", [], Ct);
    }

    /// <summary>Answers every request with <paramref name="envelope" />.</summary>
    private sealed class FixedServer(string envelope) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(envelope, Encoding.UTF8, "application/json") });
    }
}
