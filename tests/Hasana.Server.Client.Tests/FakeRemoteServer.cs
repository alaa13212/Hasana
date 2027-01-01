using System.Linq.Expressions;
using System.Text.Json;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IRemoteServiceInvoker" /> that records every proxy call and answers with what the test sets.</summary>
public sealed class FakeRemoteServer : IRemoteServiceInvoker
{
    private const string ASYNC_SUFFIX = "Async";

    private readonly Lock _gate = new();
    private readonly List<RecordedCall> _calls = new();
    private readonly Dictionary<string, Func<JsonElement[], Task<object?>>> _handlers = new();
    private readonly Dictionary<string, Queue<Func<JsonElement[], Task<object?>>>> _queued = new();
    private IReadOnlyDictionary<string, Func<JsonElement[], Task<object?>>>? _defaults;

    /// <summary>The route of every recorded call, in arrival order.</summary>
    public IReadOnlyList<string> Routes
    {
        get
        {
            lock (_gate)
                return _calls.Select(recorded => recorded.Route).ToArray();
        }
    }

    /// <summary>Configures a <see cref="Task" /> call to succeed.</summary>
    public void Answer<TService>(Expression<Func<TService, Task>> call) =>
        SetHandler(RouteOf<TService>(call), _ => Task.FromResult<object?>(null));

    /// <summary>Configures a <see cref="Task" /> call to run <paramref name="act" /> with its first serialized argument.</summary>
    public void Answer<TService, TArg>(Expression<Func<TService, Task>> call, Action<TArg> act) =>
        SetHandler(RouteOf<TService>(call), arguments =>
        {
            act(RecordedCall.Argument<TArg>(arguments));
            return Task.FromResult<object?>(null);
        });

    /// <summary>Configures a call to return <paramref name="result" />.</summary>
    public void Answer<TService, TResult>(Expression<Func<TService, Task<TResult>>> call, TResult result) =>
        SetHandler(RouteOf<TService>(call), _ => Task.FromResult<object?>(result));

    /// <summary>Configures a call to compute its result with <paramref name="result" />.</summary>
    public void Answer<TService, TResult>(Expression<Func<TService, Task<TResult>>> call, Func<TResult> result) =>
        SetHandler(RouteOf<TService>(call), _ => Task.FromResult<object?>(result()));

    /// <summary>Configures a call to compute its result from its first serialized argument.</summary>
    public void Answer<TService, TArg, TResult>(Expression<Func<TService, Task<TResult>>> call, Func<TArg, TResult> result) =>
        SetHandler(RouteOf<TService>(call), arguments => Task.FromResult<object?>(result(RecordedCall.Argument<TArg>(arguments))));

    /// <summary>Configures a call to refuse with <paramref name="refusal" />.</summary>
    public void Refuse<TService>(Expression<Func<TService, Task>> call, Refusal refusal) =>
        SetHandler(RouteOf<TService>(call), _ => throw new RefusedException(refusal));

    /// <summary>Configures a call that returns a result to refuse with <paramref name="refusal" />.</summary>
    public void Refuse<TService, TResult>(Expression<Func<TService, Task<TResult>>> call, Refusal refusal) =>
        SetHandler(RouteOf<TService>(call), _ => throw new RefusedException(refusal));

    /// <summary>Configures a call to fault with <paramref name="exception" />, as a server fault reaches the browser.</summary>
    public void Fault<TService>(Expression<Func<TService, Task>> call, Exception exception) =>
        SetHandler(RouteOf<TService>(call), _ => throw exception);

    /// <summary>Configures a call that returns a result to fault with <paramref name="exception" />, as a server fault reaches the browser.</summary>
    public void Fault<TService, TResult>(Expression<Func<TService, Task<TResult>>> call, Exception exception) =>
        SetHandler(RouteOf<TService>(call), _ => throw exception);

    /// <summary>Holds calls to <paramref name="call" /> until the returned source completes.</summary>
    public TaskCompletionSource<TResult> Hold<TService, TResult>(Expression<Func<TService, Task<TResult>>> call) =>
        Hold<TResult>(RouteOf<TService>(call), SetHandler);

    /// <summary>Holds <see cref="Task" /> calls to <paramref name="call" /> until the returned source completes.</summary>
    public TaskCompletionSource<object?> Hold<TService>(Expression<Func<TService, Task>> call) =>
        Hold<object?>(RouteOf<TService>(call), SetHandler);

    /// <summary>Holds the next call to <paramref name="call" /> while later calls continue to use its configured answer.</summary>
    public TaskCompletionSource<TResult> HoldNext<TService, TResult>(Expression<Func<TService, Task<TResult>>> call) =>
        Hold<TResult>(RouteOf<TService>(call), EnqueueHandler);

    /// <summary>All recorded calls to <paramref name="call" />, in arrival order.</summary>
    public IReadOnlyList<RecordedCall> CallsTo<TService>(Expression<Func<TService, Task>> call)
    {
        string route = RouteOf<TService>(call);
        lock (_gate)
            return _calls.Where(recorded => recorded.Route == route).ToArray();
    }

    /// <summary>The deserialized arguments sent to <paramref name="call" /> at <paramref name="argumentIndex" />.</summary>
    public IReadOnlyList<TArg> Sent<TService, TArg>(Expression<Func<TService, Task>> call, int argumentIndex = 0) =>
        CallsTo(call).Select(recorded => recorded.Argument<TArg>(argumentIndex)).ToArray();

    public void ClearCalls()
    {
        lock (_gate)
            _calls.Clear();
    }

    public async Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken)
    {
        object? result = await DispatchAsync(route, arguments, cancellationToken);
        return typeof(TResult) == typeof(JsonElement) ? (TResult)(object)JsonSerializer.SerializeToElement(result, RemoteJson.OPTIONS) : (TResult)result!;
    }

    public Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        DispatchAsync(route, arguments, cancellationToken);

    /// <summary>Answers with <paramref name="defaults" /> every call that has no answer of its own.</summary>
    internal void UseDefaults(IReadOnlyDictionary<string, Func<JsonElement[], Task<object?>>> defaults)
    {
        lock (_gate)
        {
            if (_handlers.Count == 0 && _queued.Count == 0)
            {
                _defaults = defaults;
                return;
            }

            foreach (KeyValuePair<string, Func<JsonElement[], Task<object?>>> entry in defaults)
            {
                _queued.Remove(entry.Key);
                _handlers[entry.Key] = entry.Value;
            }
        }
    }

    /// <summary>The handlers configured so far.</summary>
    internal IReadOnlyDictionary<string, Func<JsonElement[], Task<object?>>> SnapshotHandlers()
    {
        lock (_gate)
            return new Dictionary<string, Func<JsonElement[], Task<object?>>>(_handlers);
    }

    private async Task<object?> DispatchAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken)
    {
        Func<JsonElement[], Task<object?>>? handler;
        lock (_gate)
        {
            _calls.Add(new RecordedCall(route, arguments));
            if (_queued.TryGetValue(route, out Queue<Func<JsonElement[], Task<object?>>>? queue) &&
                queue.TryDequeue(out Func<JsonElement[], Task<object?>>? queuedHandler))
                handler = queuedHandler;
            else if (!_handlers.TryGetValue(route, out handler) && _defaults is not null)
                _defaults.TryGetValue(route, out handler);
        }

        if (handler is null)
            throw new InvalidOperationException($"No answer was configured for remote call '{route}'.");

        Task<object?> result = handler(arguments);
        return cancellationToken.CanBeCanceled ? await result.WaitAsync(cancellationToken) : await result;
    }

    private static TaskCompletionSource<TResult> Hold<TResult>(string route, Action<string, Func<JsonElement[], Task<object?>>> register)
    {
        TaskCompletionSource<TResult> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        register(route, async _ => await pending.Task);
        return pending;
    }

    private void SetHandler(string route, Func<JsonElement[], Task<object?>> handler)
    {
        lock (_gate)
        {
            _queued.Remove(route);
            _handlers[route] = handler;
        }
    }

    private void EnqueueHandler(string route, Func<JsonElement[], Task<object?>> handler)
    {
        lock (_gate)
        {
            if (!_queued.TryGetValue(route, out Queue<Func<JsonElement[], Task<object?>>>? queue))
            {
                queue = new Queue<Func<JsonElement[], Task<object?>>>();
                _queued[route] = queue;
            }

            queue.Enqueue(handler);
        }
    }

    private static string RouteOf<TService>(LambdaExpression call)
    {
        Expression body = call.Body;
        while (body is UnaryExpression unary)
            body = unary.Operand;

        if (body is not MethodCallExpression methodCall)
            throw new ArgumentException("Call expression must invoke a service method.", nameof(call));

        string serviceName = typeof(TService).Name;
        string serviceRoute = serviceName.Length > 1 && serviceName[0] == 'I' && char.IsUpper(serviceName[1])
            ? serviceName[1..]
            : serviceName;
        string methodName = methodCall.Method.Name;
        string methodRoute = methodName.Length > ASYNC_SUFFIX.Length && methodName.EndsWith(ASYNC_SUFFIX, StringComparison.Ordinal)
            ? methodName[..^ASYNC_SUFFIX.Length]
            : methodName;
        return $"{serviceRoute}/{methodRoute}";
    }
}
