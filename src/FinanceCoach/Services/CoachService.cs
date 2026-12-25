using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;

namespace FinanceCoach.Services;

public record CoachReply(string? Text, string? Error);

/// <summary>Asks Claude to explain a month. It receives totals only, never descriptions or account details.</summary>
public class CoachService(IConfiguration config, Money money, CoachLimiter limiter, ICurrentUser user, ILogger<CoachService> log)
{
    private const string Instructions =
        """
        You explain one month of someone's personal spending to them. They are not a finance expert.

        The user message is JSON that the app calculated from their bank statements. Amounts are in the currency shown.
        "previous" is the month before. When "comparedThroughDay" is set, the month isn't finished and both months
        are counted only up to that day. A null "previous" means there is nothing to compare with.

        Write 2 or 3 plain sentences on where the money went and what changed most. Then write 2 or 3 suggestions,
        each on its own line starting with "- ". Tie each suggestion to a number in the data.
        Use only the numbers given, or simple sums of them, and say so if the data can't explain a change.
        Don't assume rent, bills, health or family support can be cut. Don't recommend investments, loans or
        specific financial products. Don't use headings, bold text or tables. Keep it under 150 words.
        """;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Exactly what is sent. The dashboard shows this so nothing is hidden.</summary>
    public string BuildSummary(MonthReport r) => JsonSerializer.Serialize(new
    {
        currency = money.Symbol,
        month = r.Month.ToString("MMMM yyyy", CultureInfo.InvariantCulture),
        comparedThroughDay = r.PreviousSpent is null ? null : r.ThroughDay,
        moneyIn = r.MoneyIn, spent = r.Spent, left = r.Left, previousSpent = r.PreviousSpent,
        categories = r.Categories.Select(c => new { name = c.Category, spent = c.Amount, previous = c.Previous }),
        biggestPayments = r.Biggest.Select(t => new { category = t.Category, amount = -t.Amount }),
        repeatsEveryMonth = r.Recurring.Select(p => new { category = p.Category, amount = p.Amount }),
    }, Json);

    public async Task<CoachReply> ExplainAsync(MonthReport report, CancellationToken cancel = default)
    {
        var (request, refused) = await limiter.TryTakeAsync(await user.GetIdAsync());
        if (request is null) return new(null, refused);
        try
        {
            // With no key in the app's settings, the client reads ANTHROPIC_API_KEY or an `ant auth login` profile.
            var key = config["Anthropic:ApiKey"];
            var client = string.IsNullOrWhiteSpace(key) ? new AnthropicClient() : new AnthropicClient { ApiKey = key };

            var response = await client.Beta.Messages.Create(new MessageCreateParams
            {
                Model = config["Anthropic:Model"] ?? "claude-opus-5-6",
                MaxTokens = 8000,
                System = Instructions,
                OutputConfig = new BetaOutputConfig { Effort = Effort.Medium },
                // If a safety check declines the request by mistake, another Claude model answers it.
                Betas = ["server-side-fallback-2026-07-01"],
                Fallbacks = new Default(),
                Messages = [new BetaUserMessageParam { Content = BuildSummary(report) }],
            }, cancel);

            if (response.StopReason == "refusal") return new(null, "The coach declined to answer this one.");
            var text = string.Concat(response.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(b => b.Text)).Trim();
            if (text == "") return new(null, "The coach sent an empty reply. Please try again.");
            return new(response.StopReason == "max_tokens" ? text + " …" : text, null);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch (AnthropicUnauthorizedException)
        {
            await limiter.GiveBackAsync(request.Value);
            return new(null, "The AI coach needs a working Anthropic API key. The README shows how to add one. Restart the app afterwards.");
        }
        catch (AnthropicRateLimitException)
        {
            await limiter.GiveBackAsync(request.Value);
            return new(null, "Too many requests right now. Wait a minute and try again.");
        }
        catch (AnthropicApiException e)
        {
            log.LogWarning(e, "Claude returned an error");
            return new(null, "Claude couldn't answer. The app's log has the details.");
        }
        catch (Exception e)
        {
            log.LogWarning(e, "Could not reach Claude");
            return new(null, "The AI coach isn't connected. Add an Anthropic API key (see the README) and check your internet connection.");
        }
    }
}
