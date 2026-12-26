using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hasana.RemoteService.Server;

/// <summary>
///     Runs one call on the server: reads the arguments, calls the implementation and wraps the outcome in a
///     <see cref="RemoteEnvelope" />. Domain exceptions a converter knows go back as errors; anything else is logged
///     and goes back as a fault carrying only a correlation id.
/// </summary>
public sealed class RemoteDispatcher(
    IEnumerable<IRemoteExceptionConverter> converters,
    ILogger<RemoteDispatcher> logger,
    IHostEnvironment environment)
{
    private const string FAULT_MESSAGE = "The server hit an unexpected error.";
    private const string INVALID_ARGUMENTS_MESSAGE = "Invalid remote arguments.";
    private const string NOT_JSON_MESSAGE = "Send remote calls as application/json.";

    private readonly IRemoteExceptionConverter[] _converters = converters.ToArray();

    /// <summary>Adapts a generated endpoint body to a <see cref="RequestDelegate" />, resolving the service per request.</summary>
    public static RequestDelegate Endpoint<TService>(Func<HttpContext, TService, RemoteDispatcher, Task<IResult>> handler)
        where TService : notnull
    {
        return async http =>
        {
            IServiceProvider services = http.RequestServices;
            IResult result = await handler(http, services.GetRequiredService<TService>(),
                services.GetRequiredService<RemoteDispatcher>());
            await result.ExecuteAsync(http);
        };
    }

    /// <summary>Runs <paramref name="call" /> of a method that returns nothing.</summary>
    public Task<IResult> DispatchAsync(RemoteCall call, Func<RemoteArguments, Task> invoke) =>
        DispatchCoreAsync(call, async arguments =>
        {
            await invoke(arguments);
            return Envelope(new RemoteEnvelope { Status = RemoteStatus.Ok });
        });

    /// <summary>Runs <paramref name="call" /> of a method that returns a value.</summary>
    public Task<IResult> DispatchAsync<TResult>(RemoteCall call, Func<RemoteArguments, Task<TResult>> invoke) =>
        DispatchCoreAsync(call, async arguments =>
        {
            JsonElement result = RemoteJson.ToElement(await invoke(arguments));
            if (JsonMarshal.GetRawUtf8Value(result).Length >= LargeAnswer.LEAST_BYTES)
                call.Http.Features.Set(LargeAnswer.INSTANCE);

            return Envelope(new RemoteEnvelope { Status = RemoteStatus.Ok, Result = result });
        });

    private static IResult Envelope(RemoteEnvelope envelope, int statusCode = StatusCodes.Status200OK) =>
        Results.Json(envelope, RemoteJson.OPTIONS, statusCode: statusCode);

    /// <summary>The answer to a call not sent as JSON.</summary>
    private static IResult NotJson() =>
        Envelope(new RemoteEnvelope { Status = RemoteStatus.Fault, Message = NOT_JSON_MESSAGE },
            StatusCodes.Status415UnsupportedMediaType);

    private static IResult InvalidArguments() =>
        Envelope(new RemoteEnvelope { Status = RemoteStatus.Fault, Message = INVALID_ARGUMENTS_MESSAGE },
            StatusCodes.Status400BadRequest);

    private async Task<IResult> DispatchCoreAsync(RemoteCall call, Func<RemoteArguments, Task<IResult>> invoke)
    {
        HttpContext http = call.Http;
        if (!http.Request.HasJsonContentType())
            return NotJson();

        try
        {
            RemoteArguments arguments = await RemoteArguments.ReadAsync(call);
            return await invoke(arguments);
        }
        catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is JsonException or RemoteArgumentException)
        {
            return InvalidArguments();
        }
        catch (Exception ex) when (ex is RemoteCallTooLargeException or BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge })
        {
            return TooLarge();
        }
        catch (Exception ex)
        {
            return ToError(ex) ?? Fault(http, ex);
        }
    }

    /// <summary>The answer to a call whose body is over its method's limit, or over the host's.</summary>
    private IResult TooLarge()
    {
        RemoteCallTooLargeException tooLarge = new();
        return ToError(tooLarge, StatusCodes.Status413PayloadTooLarge)
               ?? Envelope(new RemoteEnvelope { Status = RemoteStatus.Fault, Message = tooLarge.Message }, StatusCodes.Status413PayloadTooLarge);
    }

    private IResult? ToError(Exception exception, int statusCode = StatusCodes.Status400BadRequest)
    {
        foreach (IRemoteExceptionConverter converter in _converters)
        {
            if (converter.TryToError(exception, out RemoteError? error))
                return Envelope(new RemoteEnvelope { Status = RemoteStatus.Error, Error = error }, statusCode);
        }

        return null;
    }

    private IResult Fault(HttpContext http, Exception exception)
    {
        string correlationId = Guid.NewGuid().ToString("N");
        logger.LogError(exception, "Remote call faulted. Path={Path} CorrelationId={CorrelationId}", http.Request.Path, correlationId);
        return Envelope(new RemoteEnvelope
        {
            Status = RemoteStatus.Fault,
            CorrelationId = correlationId,
            Message = FAULT_MESSAGE,
            Detail = environment.IsDevelopment() ? exception.ToString() : null
        }, StatusCodes.Status500InternalServerError);
    }
}
