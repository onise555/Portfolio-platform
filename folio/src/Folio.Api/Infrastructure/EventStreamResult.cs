using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

namespace Folio.Api.Infrastructure;

/// <summary>
/// A <c>text/event-stream</c> response fed by an async sequence, with a comment heartbeat.
///
/// <para>SPEC 4.3's live feed over the one transport a browser can hold open without a library:
/// an <c>EventSource</c> reconnects on its own, and a comment line every few seconds is what keeps
/// a reverse proxy from deciding the connection is idle and closing it. The heartbeat is a
/// comment rather than an event so a client sees nothing it has to handle.</para>
///
/// <para>Ends cleanly on cancellation: when the tab closes, <c>RequestAborted</c> fires, the
/// enumeration is cancelled, the subscription is dropped by its own <c>finally</c>, and nothing is
/// logged, because a reader leaving is the normal end of a stream and not a fault.</para>
/// </summary>
public sealed class EventStreamResult<T> : IResult
{
    private readonly IAsyncEnumerable<T> _events;
    private readonly string _eventName;
    private readonly TimeSpan _heartbeat;

    public EventStreamResult(IAsyncEnumerable<T> events, string eventName, TimeSpan heartbeat)
    {
        _events = events;
        _eventName = eventName;
        _heartbeat = heartbeat <= TimeSpan.Zero ? TimeSpan.FromSeconds(15) : heartbeat;
    }

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        var ct = httpContext.RequestAborted;
        var response = httpContext.Response;
        var json = httpContext.RequestServices
            .GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;

        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-store";

        // Nginx buffers proxied responses by default, which turns a live stream into one that
        // arrives in 4 KB lumps. The header asks it not to; the feature does the same for Kestrel.
        response.Headers["X-Accel-Buffering"] = "no";
        httpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();

        // The enumeration gets a token of its own, so it can be stopped before it is disposed. An
        // async iterator refuses DisposeAsync while a MoveNextAsync is still waiting - with
        // NotSupportedException - and a reader who left between two pulses left exactly that
        // behind: every closed tab ended as an unhandled exception in the error log, the opposite
        // of the clean end the summary above promises.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var pulses = _events.GetAsyncEnumerator(stop.Token);
        Task<bool>? next = null;

        try
        {
            await Write(response, ": connected\n\n", ct);

            while (!ct.IsCancellationRequested)
            {
                next ??= pulses.MoveNextAsync().AsTask();

                using var tick = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var heartbeat = Task.Delay(_heartbeat, tick.Token);

                var first = await Task.WhenAny(next, heartbeat);

                if (first == heartbeat)
                {
                    await Write(response, ": heartbeat\n\n", ct);
                    continue;
                }

                // The pulse won; the pending delay is cancelled rather than left to fire later.
                await tick.CancelAsync();

                if (!await next) break;
                next = null;

                await Write(response,
                    $"event: {_eventName}\ndata: {JsonSerializer.Serialize(pulses.Current, json)}\n\n", ct);
            }
        }
        catch (OperationCanceledException)
        {
            // The client went away. That is how every stream ends.
        }
        finally
        {
            await stop.CancelAsync();

            if (next is not null)
            {
                try
                {
                    await next;
                }
                catch (OperationCanceledException)
                {
                    // The wait for the next pulse, ended by the line above.
                }
            }

            await pulses.DisposeAsync();
        }
    }

    private static async Task Write(HttpResponse response, string text, CancellationToken ct)
    {
        await response.WriteAsync(text, ct);
        await response.Body.FlushAsync(ct);
    }
}
