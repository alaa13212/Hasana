using System.Net;
using System.Text.Json;
using Hasana.Application.Attachments;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserFiles" /> over <c>js/files.js</c>.</summary>
internal sealed class BrowserFiles(IJSRuntime js, NavigationManager navigation, IEnumerable<IRemoteExceptionConverter> converters, TimeProvider clock) : IBrowserFiles
{
    private const string SEND = "send";
    private const string TAKE = "take";
    private const string SEND_OFFERED = "sendOffered";
    private const string STOP = "stop";
    private const string WATCH_DROPS = "watchDrops";
    private const string IMPORT = "import";
    private const string MODULE = "./js/files.js";
    private const string RETRY_PARAMETER = "retry";
    private const string CLICK = "click";

    /// <summary>The browser's own function that answers what it is given, here an element to call.</summary>
    private const string REFER_TO = "Object";

    private const string SET_PROPERTY = "Reflect.set";
    private const string VALUE = "value";

    /// <summary>How many times the module for picked files did not load.</summary>
    private int _failedLoads;

    /// <summary>The address the module for picked files is loaded from next.</summary>
    private string Script => _failedLoads == 0 ? MODULE : $"{MODULE}?{RETRY_PARAMETER}={_failedLoads}";

    public async Task OpenAsync(ElementReference source)
    {
        try
        {
            await using IJSObjectReference input = await js.InvokeAsync<IJSObjectReference>(REFER_TO, source);
            await input.InvokeVoidAsync(CLICK);
        }
        catch (JSException)
        {
        }
    }

    public async Task<IReadOnlyList<SentFile>> SendAsync(ElementReference source, FileDestination destination, CancellationToken cancellationToken)
    {
        try
        {
            await using IJSObjectReference module = await LoadAsync();
            string key = Guid.NewGuid().ToString("N");
            Task<Response[]?> sending = module.InvokeAsync<Response[]?>(SEND, source, RequestTo(destination), key).AsTask();
            await using CancellationTokenRegistration stopping = cancellationToken.Register(() => _ = StopAsync(module, key));
            Response[]? responses = await sending;
            return (responses ?? []).Select(Read).ToList();
        }
        catch (JSException)
        {
            return await DropAsync(source);
        }
    }

    public async Task<IReadOnlyList<SentFile>> DropAsync(ElementReference source)
    {
        try
        {
            await js.InvokeVoidAsync(SET_PROPERTY, source, VALUE, string.Empty);
        }
        catch (JSException)
        {
        }

        return [SentFile.UNNAMED];
    }

    public async Task<IReadOnlyList<OfferedFile>?> TakeAsync(ElementReference source)
    {
        string script = Script;
        try
        {
            await using IJSObjectReference module = await LoadAsync();
            OfferedFile[] taken = await module.InvokeAsync<OfferedFile[]>(TAKE, source);
            return taken.Select(file => file with { Script = script }).ToList();
        }
        catch (JSException)
        {
            return null;
        }
    }

    public async Task<SentFile> SendOfferedAsync(FileToSend file, Action<int> sent)
    {
        using DotNetObjectReference<UploadListener> listener = DotNetObjectReference.Create(new UploadListener(sent));
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, file.File.Script ?? MODULE);
            return Read(await module.InvokeAsync<Response>(SEND_OFFERED, file.File.Key, RequestTo(file.Destination), listener));
        }
        catch (JSException)
        {
            return new SentFile(file.File.Name, file.File.Size);
        }
    }

    public async Task<IAsyncDisposable> WatchDropsAsync(string areaId, Func<IReadOnlyList<OfferedFile>, Task> dropped)
    {
        string script = Script;
        DotNetObjectReference<DropListener> listener = DotNetObjectReference.Create(new DropListener(script, dropped));
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, script);
            return new ScriptWatch(await module.InvokeAsync<IJSObjectReference?>(WATCH_DROPS, areaId, listener), listener);
        }
        catch (JSException)
        {
            return new ScriptWatch(null, listener);
        }
    }

    /// <summary>Loads the module that sends picked files, at an address of its own after each time that failed or took too long.</summary>
    private async Task<IJSObjectReference> LoadAsync()
    {
        try
        {
            return await js.InvokeAsync<IJSObjectReference>(IMPORT, Script).AsTask().WaitAsync(IBrowserFiles.LOAD_LIMIT, clock);
        }
        catch (JSException)
        {
            _failedLoads++;
            throw;
        }
        catch (TimeoutException exception)
        {
            _failedLoads++;
            throw new JSException("The module for picked files did not load in time.", exception);
        }
    }

    /// <summary>Stops the sending with <paramref name="key" /> in <paramref name="module" />, if it lasts still.</summary>
    private static async Task StopAsync(IJSObjectReference module, string key)
    {
        try
        {
            await module.InvokeVoidAsync(STOP, key);
        }
        catch (JSException)
        {
        }
    }

    private static object RequestTo(FileDestination destination) => new
    {
        destination.Address,
        NameParameter = AttachmentRoutes.NAME_PARAMETER,
        ContentType = AttachmentRoutes.UPLOAD_CONTENT_TYPE,
        destination.SizeLimit,
        HeldBackHeader = IAuthenticatorCodeGate.HELD_BACK_HEADER,
    };

    private SentFile Read(Response response)
    {
        SentFile file = new(response.Name, response.Size);
        if (response.Status == (int)HttpStatusCode.RequestEntityTooLarge)
            return file with { Refusal = Refusal.AttachmentTooLarge };

        if (response.Status == (int)HttpStatusCode.Unauthorized)
        {
            navigation.GoToSignIn();
            return file;
        }

        if (response.IsHeldBack)
        {
            navigation.GoToAuthenticatorCode();
            return file;
        }

        RemoteEnvelope? envelope = Parse(response.Body);
        if (envelope is { Status: RemoteStatus.Ok, Result: { } taken })
            return taken.ValueKind == JsonValueKind.String ? file with { Seal = taken.GetString() } : file with { Id = taken.GetInt64() };

        return envelope?.Error is { } error ? file with { Refusal = RefusalOf(error) } : file;
    }

    private static RemoteEnvelope? Parse(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<RemoteEnvelope>(body, RemoteJson.OPTIONS);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private Refusal? RefusalOf(RemoteError error)
    {
        foreach (IRemoteExceptionConverter converter in converters)
        {
            if (converter.TryToException(error, out Exception? exception) && exception is RefusedException refused)
                return refused.Reason;
        }

        return null;
    }

    /// <summary>What came back for one file; <paramref name="IsHeldBack" /> when the person must add an authenticator code first.</summary>
    private sealed record Response(string Name, long Size, int Status, string Body, bool IsHeldBack = false);
}
