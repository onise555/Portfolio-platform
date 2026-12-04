using System.Net;
using System.Text;
using System.Text.Json;
using Folio.Infrastructure.Assistant;
using Folio.Infrastructure.Media;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The one way every model feature calls the Messages API, against a handler that plays it.
///
/// <para>What it has to get right: the current model thinks before it answers and the thinking is
/// counted in <c>max_tokens</c>, so the depth is set and the answer is read only when it was
/// finished - a refusal or a cut-off is the feature's fallback, never half a reply; and a decline by
/// a safety classifier is answered on a fallback model, inside the same call, when asked for.</para>
/// </summary>
public static class ModelCallTests
{
    public static async Task Run()
    {
        Check.Section("Model / one request shape for every feature");

        var options = new ModelOptions { ApiKey = "test-key" };
        Check.True(options.Model == "claude-opus-5-5" && options.Effort == "low" && options.Fallback,
            "the default is the current Opus, thinking low, with the server-side fallback on");

        using (var request = ModelCall.Request(options, 1024, "Be brief.", new[] { new { role = "user", content = "Hello" } }))
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            var root = body.RootElement;
            Check.True(root.GetProperty("model").GetString() == "claude-opus-5-5"
                       && root.GetProperty("max_tokens").GetInt32() == 1024
                       && root.GetProperty("system").GetString() == "Be brief.",
                "the model, the cap and the instruction go as given");
            Check.True(root.GetProperty("output_config").GetProperty("effort").GetString() == "low",
                "the thinking depth is set, not left to the model's default");
            Check.True(!root.TryGetProperty("thinking", out _),
                "and thinking is not switched off: the current Opus refuses that with a 400");
            Check.True(root.GetProperty("fallbacks").GetString() == "default"
                       && request.Headers.GetValues("anthropic-beta").Single() == ModelCall.FallbackBeta,
                "the fallback rides with its beta header");
            Check.True(request.Headers.GetValues("x-api-key").Single() == "test-key"
                       && request.Headers.Contains("anthropic-version"),
                "the key and the API version are sent");
        }

        using (var plain = ModelCall.Request(new ModelOptions { ApiKey = "k", Effort = "", Fallback = false }, 200, null, Array.Empty<object>()))
        {
            using var body = JsonDocument.Parse(await plain.Content!.ReadAsStringAsync());
            Check.True(!body.RootElement.TryGetProperty("output_config", out _)
                       && !body.RootElement.TryGetProperty("fallbacks", out _)
                       && !body.RootElement.TryGetProperty("system", out _)
                       && !plain.Headers.Contains("anthropic-beta"),
                "an empty effort, the fallback off and no instruction leave their fields out");
        }

        Check.Section("Model / an answer is read only when it was finished");

        var finished = await Read("""
            {"content":[{"type":"thinking","thinking":""},{"type":"text","text":"A radio mast at dusk."}],
             "stop_reason":"end_turn","usage":{"input_tokens":120,"output_tokens":30}}
            """);
        Check.True(finished.Finished && finished.Text == "A radio mast at dusk." && finished.Tokens == 150,
            "the text blocks are the answer, the thinking block is not, and both directions are counted");

        var cut = await Read("""{"content":[{"type":"text","text":"A radio"}],"stop_reason":"max_tokens","usage":{"input_tokens":1,"output_tokens":1}}""");
        Check.True(!cut.Finished, "an answer cut off at the cap is not an answer");

        var refused = await Read("""{"content":[],"stop_reason":"refusal","stop_details":{"type":"refusal","category":"cyber"}}""");
        Check.True(!refused.Finished && refused.StopReason == "refusal", "nor is a refusal");

        var thinkingOnly = await Read("""{"content":[{"type":"thinking","thinking":""}],"stop_reason":"end_turn"}""");
        Check.True(!thinkingOnly.Finished && thinkingOnly.Text is null, "nor a turn that never wrote a word");

        Check.Section("Model / a feature falls back rather than use half an answer");

        var cutOff = Suggester(new Scripted("""{"content":[{"type":"text","text":"A radio mast at"}],"stop_reason":"max_tokens"}"""));
        Check.True(await cutOff.Suggest([1, 2, 3], "image/png", default) is null,
            "an alt text cut off mid-sentence is no suggestion");

        var whole = new Scripted("""{"content":[{"type":"thinking","thinking":""},{"type":"text","text":"\"A radio mast at dusk.\""}],"stop_reason":"end_turn"}""");
        Check.True(await Suggester(whole).Suggest([1, 2, 3], "image/png", default) == "A radio mast at dusk.",
            "a finished one is offered, its quotes trimmed");
        Check.True(whole.LastBody!.Contains("\"max_tokens\":1024", StringComparison.Ordinal),
            "and was asked for with room above the answer for the thinking before it");
    }

    private static async Task<ModelAnswer> Read(string json)
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        return await ModelCall.Read(response, default);
    }

    private static ModelAltTextSuggester Suggester(HttpMessageHandler handler) =>
        new(new HttpClient(handler), Options.Create(new ModelOptions { ApiKey = "test-key" }), NullLogger<ModelAltTextSuggester>.Instance);

    private sealed class Scripted : HttpMessageHandler
    {
        private readonly string _answer;

        public Scripted(string answer) => _answer = answer;

        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_answer, Encoding.UTF8, "application/json") };
        }
    }
}
