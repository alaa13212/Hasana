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

    /// <summary>Every remote call received so far, in arrival order.</summary>
    public IReadOnlyList<RecordedCall> Calls
    {
        get
        {
            lock (_gate)
                return _calls.ToArray();
        }
    }

    /// <summary>Configures a <see cref="Task" /> call to succeed.</summary>
    public void Answer<TService>(Expression<Func<TService, Task>> call) =>
        SetHandler(RouteOf<TService>(call), _ => Task.FromResult<object?>(null));

    /// <summary>Configures a call to return <paramref name="result" />.</summary>
    public void Answer<TService, TResult>(Expression<Func<TService, Task<TResult>>> call, TResult result) =>
        SetHandler(RouteOf<TService>(call), _ => Task.FromResult<object?>(result));

    /// <summary>Configures a call to compute its result with <paramref name="result" />.</summary>
    public void Answer<TService, TResult>(Expression<Func<TService, Task<TResult>>> call, Func<TResult> result) =>
        SetHandler(RouteOf<TService>(call), _ => Task.FromResult<object?>(result()));

    /// <summary>Configures a call to compute its result from its first serialized argument.</summary>
    public void Answer<TService, TArg, TResult>(Expression<Func<TService, Task<TResult>>> call, Func<TArg, TResult> result) =>
        SetHandler(RouteOf<TService>(call), arguments => Task.FromResult<object?>(result(Deserialize<TArg>(arguments, 0))));

    /// <summary>Configures a call to run <paramref name="handler" /> with its serialized arguments.</summary>
    public void Answer<TService, TResult>(Expression<Func<TService, Task<TResult>>> call, Func<JsonElement[], Task<TResult>> handler) =>
        SetHandler(RouteOf<TService>(call), async arguments => await handler(arguments));

    /// <summary>Configures a call to refuse with <paramref name="refusal" />.</summary>
    public void Refuse<TService>(Expression<Func<TService, Task>> call, Refusal refusal) =>
        Fail(call, new RefusedException(refusal));

    /// <summary>Configures a call to fail with <paramref name="exception" />.</summary>
    public void Fail<TService>(Expression<Func<TService, Task>> call, Exception exception) =>
        SetHandler(RouteOf<TService>(call), _ => throw exception);

    /// <summary>Holds calls to <paramref name="call" /> until the returned source completes.</summary>
    public TaskCompletionSource Hold<TService>(Expression<Func<TService, Task>> call)
    {
        TaskCompletionSource pending = new();
        SetHandler(RouteOf<TService>(call), async _ =>
        {
            await pending.Task;
            return null;
        });
        return pending;
    }

    /// <summary>Holds calls to <paramref name="call" /> until the returned source completes.</summary>
    public TaskCompletionSource<TResult> Hold<TService, TResult>(Expression<Func<TService, Task<TResult>>> call)
    {
        TaskCompletionSource<TResult> pending = new();
        SetHandler(RouteOf<TService>(call), async _ => await pending.Task);
        return pending;
    }

    /// <summary>Holds the next call to <paramref name="call" /> while later calls continue to use its configured answer.</summary>
    public TaskCompletionSource HoldNext<TService>(Expression<Func<TService, Task>> call)
    {
        TaskCompletionSource pending = new();
        EnqueueHandler(RouteOf<TService>(call), async _ =>
        {
            await pending.Task;
            return null;
        });
        return pending;
    }

    /// <summary>Holds the next call to <paramref name="call" /> while later calls continue to use its configured answer.</summary>
    public TaskCompletionSource<TResult> HoldNext<TService, TResult>(Expression<Func<TService, Task<TResult>>> call)
    {
        TaskCompletionSource<TResult> pending = new();
        EnqueueHandler(RouteOf<TService>(call), async _ => await pending.Task);
        return pending;
    }

    /// <summary>All recorded calls to <paramref name="call" />, in arrival order.</summary>
    public IReadOnlyList<RecordedCall> CallsTo<TService>(Expression<Func<TService, Task>> call)
    {
        string route = RouteOf<TService>(call);
        return Calls.Where(recorded => recorded.Route == route).ToArray();
    }

    /// <summary>The deserialized arguments sent to <paramref name="call" /> at <paramref name="argumentIndex" />.</summary>
    public IReadOnlyList<TArg> Sent<TService, TArg>(Expression<Func<TService, Task>> call, int argumentIndex = 0) =>
        CallsTo(call).Select(recorded => recorded.Argument<TArg>(argumentIndex)).ToArray();

    /// <summary>Clears all recorded calls.</summary>
    public void ClearCalls()
    {
        lock (_gate)
            _calls.Clear();
    }

    public async Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken)
    {
        object? result = await DispatchAsync(route, arguments);
        return (TResult)result!;
    }

    public Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        DispatchAsync(route, arguments);

    private async Task<object?> DispatchAsync(string route, JsonElement[] arguments)
    {
        Func<JsonElement[], Task<object?>>? handler;
        lock (_gate)
        {
            _calls.Add(new RecordedCall(route, arguments));
            if (_queued.TryGetValue(route, out Queue<Func<JsonElement[], Task<object?>>>? queue) &&
                queue.TryDequeue(out Func<JsonElement[], Task<object?>>? queuedHandler))
            {
                handler = queuedHandler;
            }
            else
            {
                _handlers.TryGetValue(route, out handler);
            }
        }

        if (handler is null)
            throw new InvalidOperationException($"No answer was configured for remote call '{route}'.");

        return await handler(arguments);
    }

    private void SetHandler(string route, Func<JsonElement[], Task<object?>> handler)
    {
        lock (_gate)
            _handlers[route] = handler;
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

    private static T Deserialize<T>(JsonElement[] arguments, int index) =>
        arguments[index].Deserialize<T>(RemoteJson.OPTIONS)!;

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
