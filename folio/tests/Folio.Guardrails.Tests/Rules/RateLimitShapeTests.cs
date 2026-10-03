using System.Net;
using System.Net.Http.Json;
using System.Text;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace Folio.Guardrails;

/// <summary>
/// SPEC 7.3's three limiter shapes, each driven past its limit over real HTTP.
///
/// <para>The shared harness raises every limit the walkthrough would otherwise trip over, which
/// is right for the walkthrough and leaves the limiters unproved. Each shape here boots a harness
/// of its own with the limit set to two or one, so the third request - or the second concurrent
/// one - is the assertion. A limiter that is only ever tested at a limit nobody reaches is a
/// limiter whose shape nobody has checked: a token bucket configured as a fixed window would pass
/// every section of the walkthrough.</para>
/// </summary>
public static class RateLimitShapeTests
{
    public static async Task Run()
    {
        await SlidingWindowOnFeedback();
        await TokenBucketOnTheAssistant();
        await ConcurrencyOnUpload();
    }

    private static async Task SlidingWindowOnFeedback()
    {
        Check.Section("Rate limits / feedback is a sliding window");

        await using var app = new FolioAppFactory(new Dictionary<string, string>
        {
            ["RateLimits:Feedback:PermitLimit"] = "2",
            ["RateLimits:Feedback:WindowMinutes"] = "60",
        });

        var visitor = app.CreateClient();
        var statuses = new List<int>();

        // The portfolio does not exist, and that is fine: the limiter sits in front of the
        // handler, so the first two answer 404 from the handler and the third never reaches it.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var response = await visitor.PostAsJsonAsync(
                $"/api/v1/public/portfolios/{Guid.NewGuid()}/feedback",
                new { kind = "Question", authorName = "A", body = "Is the pipeline open source, and under which licence?" });
            statuses.Add((int)response.StatusCode);
        }

        Check.True(statuses[0] != 429 && statuses[1] != 429,
            $"two submissions in the window get through to the handler (saw {string.Join(", ", statuses)})");
        Check.True(statuses[2] == 429,
            statuses[2] == 429
                ? "and the third is refused with 429"
                : $"the third answered {statuses[2]} - the feedback form has no working limit");
    }

    private static async Task TokenBucketOnTheAssistant()
    {
        Check.Section("Rate limits / the assistant is a token bucket");

        // Two tokens, refilled one at a time once an hour: the burst is two and then the bucket is
        // dry for the length of this test.
        await using var app = new FolioAppFactory(new Dictionary<string, string>
        {
            ["RateLimits:Assistant:TokenLimit"] = "2",
            ["RateLimits:Assistant:TokensPerPeriod"] = "1",
            ["RateLimits:Assistant:ReplenishmentSeconds"] = "3600",
        });

        var visitor = app.CreateClient();
        var statuses = new List<int>();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var response = await visitor.PostAsJsonAsync("/api/v1/assistant/conversations",
                new { portfolioSlug = "nobody", sessionKey = Guid.NewGuid().ToString("N") });
            statuses.Add((int)response.StatusCode);
        }

        Check.True(statuses[0] != 429 && statuses[1] != 429,
            $"a burst the size of the bucket gets through (saw {string.Join(", ", statuses)})");
        Check.True(statuses[2] == 429,
            statuses[2] == 429
                ? "and the request after the bucket is empty is refused with 429"
                : $"the third answered {statuses[2]} - the assistant has no working limit");

        // The bucket covers the whole group, not only the first route: a caller refused a new
        // conversation must not be able to keep spending tokens on messages to an old one.
        var message = await visitor.PostAsJsonAsync(
            $"/api/v1/assistant/conversations/{Guid.NewGuid()}/messages",
            new { sessionKey = Guid.NewGuid().ToString("N"), text = "still there?" });

        Check.True(message.StatusCode == HttpStatusCode.TooManyRequests,
            $"and messages draw from the same bucket ({(int)message.StatusCode})");
    }

    /// <summary>
    /// One upload is held open inside storage while a second arrives. With a limit of one the
    /// second answers 429 at once; releasing the first lets it finish as a 201. Deterministic
    /// rather than timed: the gate is opened by the test, not by a clock.
    /// </summary>
    private static async Task ConcurrencyOnUpload()
    {
        Check.Section("Rate limits / upload is a concurrency limit");

        var storage = new GatedStorage();

        await using var app = new FolioAppFactory(
            new Dictionary<string, string> { ["RateLimits:Upload:PermitLimit"] = "1" },
            services => services.AddSingleton<IMediaStorage>(storage));

        var owner = await Owners.SignedIn(app);

        var first = owner.PostAsync("/api/v1/media/upload", Upload());
        await storage.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var second = await owner.PostAsync("/api/v1/media/upload", Upload());

        Check.True(second.StatusCode == HttpStatusCode.TooManyRequests,
            second.StatusCode == HttpStatusCode.TooManyRequests
                ? "a second upload while the first is still being stored is refused with 429"
                : $"the second upload answered {(int)second.StatusCode} while the first held the "
                  + "only permit - uploads are not limited by how many run at once");

        storage.Release.SetResult();
        var finished = await first;

        Check.True(finished.StatusCode == HttpStatusCode.Created,
            $"and the first completes once storage lets it go ({(int)finished.StatusCode})");

        var third = await owner.PostAsync("/api/v1/media/upload", Upload());
        Check.True(third.StatusCode == HttpStatusCode.Created,
            $"after which the permit is free again ({(int)third.StatusCode})");
    }

    private static MultipartFormDataContent Upload()
    {
        var png = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        png.AddRange(Chunk("IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0]));
        png.AddRange(Chunk("IDAT", [0x78, 0x9C, 0x63, 0x00]));
        png.AddRange(Chunk("IEND", []));

        var form = new MultipartFormDataContent();
        var bytes = new ByteArrayContent(png.ToArray());
        bytes.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        form.Add(bytes, "file", "dot.png");
        form.Add(new StringContent("A single dot."), "altText");
        return form;
    }

    private static byte[] Chunk(string type, byte[] data)
    {
        var chunk = new List<byte>
        {
            (byte)(data.Length >> 24), (byte)(data.Length >> 16),
            (byte)(data.Length >> 8), (byte)data.Length,
        };

        chunk.AddRange(Encoding.ASCII.GetBytes(type));
        chunk.AddRange(data);
        chunk.AddRange([0, 0, 0, 0]);
        return chunk.ToArray();
    }

    /// <summary>
    /// Storage that reports when a save begins and waits to be told it may finish. Nothing is
    /// written: what is under test is the limiter in front of the handler, not the disk.
    /// </summary>
    private sealed class GatedStorage : IMediaStorage
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<Result<StoredFile>> Save(Stream content, string fileName, CancellationToken ct)
        {
            Entered.TrySetResult();
            await Release.Task.WaitAsync(ct);
            return Result<StoredFile>.Ok(new StoredFile($"gated/{Guid.NewGuid():N}.png", "image/png", 1, 1, 1));
        }

        public Task<Stream?> Open(string storageKey, CancellationToken ct) => Task.FromResult<Stream?>(null);

        public Task Delete(string storageKey, CancellationToken ct) => Task.CompletedTask;
    }
}
