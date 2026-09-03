using System.Security.Cryptography;
using System.Text;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Infrastructure.Idempotency;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Folio.Api.Infrastructure;

/// <summary>
/// Makes a retried write safe. A client that sends <c>Idempotency-Key</c> on a POST or PUT gets
/// the first answer back on every later attempt, instead of creating a second thing.
///
/// <para>Opt-in by header, because the server cannot tell a retry from a deliberate second
/// create - two identical "add a redirect" requests may both be meant. Only the client knows,
/// and the header is how it says so.</para>
///
/// <para>Scoped to the signed-in actor: a key is only unique within whoever chose it.</para>
/// </summary>
public static class IdempotencyMiddleware
{
    private const string HeaderName = "Idempotency-Key";
    private const int MaxKeyLength = 200;

    /// <summary>
    /// Large enough for any response this API writes, and a ceiling rather than a guess: a
    /// response that will not fit is passed through unrecorded rather than buffered forever.
    /// </summary>
    private const int MaxRecordedBody = 64 * 1024;

    public static IApplicationBuilder UseFolioIdempotency(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (!context.Request.Headers.TryGetValue(HeaderName, out var header))
            {
                await next(context);
                return;
            }

            var method = context.Request.Method;
            if (!HttpMethods.IsPost(method) && !HttpMethods.IsPut(method) && !HttpMethods.IsPatch(method))
            {
                await next(context);
                return;
            }

            var key = header.ToString().Trim();
            if (key.Length is 0 or > MaxKeyLength)
            {
                await Problem(context, StatusCodes.Status400BadRequest, "idempotency.key_invalid",
                    $"An {HeaderName} is 1 to {MaxKeyLength} characters.");
                return;
            }

            // Anonymous callers get no replay. A key scoped to nobody is a key shared by
            // everybody, and one anonymous caller must never be handed another's answer.
            var actor = context.RequestServices.GetRequiredService<ICurrentUser>().UserId;
            if (actor is not { } actorId)
            {
                await next(context);
                return;
            }

            var db = context.RequestServices.GetRequiredService<FolioDbContext>();
            var clock = context.RequestServices.GetRequiredService<IDateTimeProvider>();
            var log = context.RequestServices
                .GetRequiredService<ILoggerFactory>().CreateLogger("Folio.Idempotency");

            var endpoint = $"{method} {context.Request.Path}";
            var hash = await HashRequestBody(context.Request);

            var existing = await db.IdempotencyRecords.AsNoTracking()
                .FirstOrDefaultAsync(r => r.ActorId == actorId && r.Key == key, context.RequestAborted);

            if (existing is not null)
            {
                // Same key, different request. Replaying the first answer here would tell the
                // client its second, different intent had succeeded, so it is refused instead.
                if (existing.Endpoint != endpoint || existing.RequestHash != hash)
                {
                    log.LogWarning(
                        "Idempotency key {Key} reused for a different request by {Actor}", key, actorId);

                    await Problem(context, StatusCodes.Status422UnprocessableEntity,
                        "idempotency.key_reused",
                        $"This {HeaderName} was already used for a different request.");
                    return;
                }

                log.LogInformation("Replaying {Status} for idempotency key {Key}", existing.StatusCode, key);

                context.Response.StatusCode = existing.StatusCode;
                context.Response.ContentType = "application/json; charset=utf-8";
                context.Response.Headers["Idempotency-Replayed"] = "true";

                if (existing.Location is { } location) context.Response.Headers.Location = location;

                await context.Response.WriteAsync(existing.Body, context.RequestAborted);
                return;
            }

            // Buffer the response so it can be recorded. Only what came back is buffered - the
            // handler still writes once, and a body over the cap is passed through unrecorded.
            var original = context.Response.Body;
            using var buffer = new MemoryStream();
            context.Response.Body = buffer;

            try
            {
                await next(context);
            }
            finally
            {
                context.Response.Body = original;
            }

            buffer.Position = 0;
            var body = await new StreamReader(buffer, Encoding.UTF8).ReadToEndAsync(context.RequestAborted);

            buffer.Position = 0;
            await buffer.CopyToAsync(original, context.RequestAborted);

            // Only successes are remembered. A failure is worth retrying, and a client that
            // fixes its request and reuses the key should get the fixed result, not the refusal.
            var status = context.Response.StatusCode;
            if (status is < 200 or >= 300 || body.Length > MaxRecordedBody) return;

            db.IdempotencyRecords.Add(new IdempotencyRecord(
                key, actorId, endpoint, hash, status,
                context.Response.Headers.Location.ToString() is { Length: > 0 } l ? l : null,
                body, clock.UtcNow));

            try
            {
                await db.SaveChangesAsync(context.RequestAborted);
            }
            catch (DbUpdateException)
            {
                // Two identical requests raced and both missed the lookup. The insert that lost
                // is not an error: the work is done and the client has its answer either way.
                log.LogInformation("Idempotency key {Key} was recorded concurrently", key);
            }
        });

    /// <summary>
    /// Buffers the request so the body can be hashed and still be read by the handler. Enabled
    /// per request rather than globally: only a request that opted in pays for it.
    /// </summary>
    private static async Task<string> HashRequestBody(HttpRequest request)
    {
        request.EnableBuffering();

        using var sha = SHA256.Create();
        var digest = await sha.ComputeHashAsync(request.Body, request.HttpContext.RequestAborted);

        request.Body.Position = 0;
        return Convert.ToHexString(digest).ToLowerInvariant();
    }

    private static Task Problem(HttpContext context, int status, string code, string detail)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new
        {
            type = "about:blank",
            title = code,
            status,
            detail
        }, context.RequestAborted);
    }
}
