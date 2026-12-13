using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;

namespace TAWebsite.Web.Services;

/// <summary>One answer from the model: the JSON text, tokens used, and an error when the call failed.</summary>
public sealed record TaxAssistantReply(string? Json, long InputTokens, long OutputTokens, long DurationMs, string? Error);

public interface ITaxAssistantModel
{
    Task<TaxAssistantReply> AskAsync(string apiKey, string model, string system, string user, Dictionary<string, JsonElement> schema, CancellationToken ct);
}

// Claude API through the official Anthropic C# SDK (same pattern as TA Portal's article writer): structured JSON output,
// low effort (the task is reading a short description), no tools. The answer is short, so max_tokens stays small.
public sealed class ClaudeTaxAssistantModel(ILogger<ClaudeTaxAssistantModel> logger) : ITaxAssistantModel
{
    public async Task<TaxAssistantReply> AskAsync(string apiKey, string model, string system, string user, Dictionary<string, JsonElement> schema, CancellationToken ct)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var client = new AnthropicClient { ApiKey = apiKey, Timeout = TimeSpan.FromSeconds(60) };
        var parameters = new MessageCreateParams
        {
            Model = model,
            MaxTokens = 4000,
            System = new List<TextBlockParam> { new() { Text = system, CacheControl = new CacheControlEphemeral() } },
            OutputConfig = new OutputConfig { Effort = Effort.Low, Format = new JsonOutputFormat { Schema = schema } },
            Messages = [new UserMessageParam { Content = user }]
        };
        var answer = new StringBuilder();
        long input = 0, output = 0;
        string? stop = null;
        try
        {
            await foreach (var e in client.Messages.CreateStreaming(parameters, ct))
            {
                if (e.TryPickStart(out var start))
                    input = start.Message.Usage.InputTokens + (start.Message.Usage.CacheCreationInputTokens ?? 0) + (start.Message.Usage.CacheReadInputTokens ?? 0);
                else if (e.TryPickContentBlockDelta(out var delta) && delta.Delta.TryPickText(out var t)) answer.Append(t.Text);
                else if (e.TryPickDelta(out var md))
                {
                    output = md.Usage.OutputTokens;
                    if (md.Usage.InputTokens is long i) input = i + (md.Usage.CacheCreationInputTokens ?? 0) + (md.Usage.CacheReadInputTokens ?? 0);
                    stop = md.Delta.StopReason?.ToString();
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "TAX_ASSISTANT_CLAUDE_FAILED model {Model}", model);
            return new(null, input, output, watch.ElapsedMilliseconds, Cut(ex.Message));
        }
        if (stop is not null && stop.Contains("refusal", StringComparison.OrdinalIgnoreCase))
            return new(null, input, output, watch.ElapsedMilliseconds, "refusal");
        if (stop is not null && stop.Contains("max_tokens", StringComparison.OrdinalIgnoreCase))
            return new(null, input, output, watch.ElapsedMilliseconds, "max_tokens");
        return new(answer.ToString(), input, output, watch.ElapsedMilliseconds, null);
    }

    private static string Cut(string s) => s.Length <= 300 ? s : s[..300];
}
