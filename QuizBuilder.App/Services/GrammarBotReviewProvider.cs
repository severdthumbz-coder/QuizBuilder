using System.Net.Http;
using System.Text.Json;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Services;

namespace QuizBuilder.App.Services;

/// <summary>
/// AI grammar reviewer backed by GrammarBot (grammarbot.io). Unlike the Claude
/// and local/custom providers — which speak the OpenAI chat shape and share the
/// Core prompt-builder/parser — GrammarBot has its OWN protocol: a form-encoded
/// POST per text, returning a LanguageTool-style <c>matches[]</c> array. So this
/// provider does not use <see cref="GrammarReviewEngine"/>'s prompt/parse at all;
/// it calls the endpoint once per field and maps the matches with the pure
/// <see cref="GrammarBotMapper"/>.
///
/// <para>
/// The key comes from settings at call time (the saved AI-review key), never
/// held here. Every expected failure returns <see cref="GrammarReviewResult.Failed"/>
/// with a plain message. Not locally verifiable without a live key — the request
/// and response shapes follow GrammarBot's documented /v2/check API; a real key
/// on the maintainer's machine is the confirmation.
/// </para>
/// </summary>
public sealed class GrammarBotReviewProvider : IGrammarReviewProvider
{
    private const string Endpoint = "https://api.grammarbot.io/v2/check";
    private const string Language = "en-US";

    // Guard against hammering the API: GrammarBot is one call per field, so cap
    // how many fields one check will send. The scopes the UI offers (a section,
    // study cards, the whole quiz) can exceed this on a very large quiz.
    private const int MaxFields = 120;

    private readonly HttpClient _http;
    private readonly Func<string?> _apiKey;

    public GrammarBotReviewProvider(Func<string?> apiKey, HttpClient? http = null)
    {
        _apiKey = apiKey ?? throw new ArgumentNullException(nameof(apiKey));
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
    }

    public string DisplayName => "GrammarBot";

    public async Task<GrammarReviewResult> ReviewAsync(
        IReadOnlyList<GrammarField> fields,
        CancellationToken cancellationToken = default)
    {
        if (!GrammarReviewEngine.HasCheckableText(fields))
            return GrammarReviewResult.Ok(Array.Empty<GrammarSuggestion>());

        var apiKey = _apiKey();
        if (string.IsNullOrWhiteSpace(apiKey))
            return GrammarReviewResult.Failed(
                "No GrammarBot API key is saved. Add one in Settings → AI grammar review.");

        var checkable = fields.Where(f => !string.IsNullOrWhiteSpace(f.Text)).ToList();
        if (checkable.Count > MaxFields)
            return GrammarReviewResult.Failed(
                $"That's {checkable.Count} fields to check — GrammarBot is checked one field at a " +
                $"time, so please check a smaller scope (up to {MaxFields} fields at once).");

        var suggestions = new List<GrammarSuggestion>();

        try
        {
            foreach (var field in checkable)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var form = new FormUrlEncodedContent(new[]
                {
                    new KeyValuePair<string, string>("api_key", apiKey),
                    new KeyValuePair<string, string>("language", Language),
                    new KeyValuePair<string, string>("text", field.Text),
                });

                using var response = await _http.PostAsync(Endpoint, form, cancellationToken);
                var body = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                    return GrammarReviewResult.Failed(DescribeHttpError((int)response.StatusCode));

                var matches = ParseMatches(body);
                if (matches is null)
                    return GrammarReviewResult.Failed("GrammarBot's response was not in the expected shape.");

                suggestions.AddRange(GrammarBotMapper.Map(field.FieldId, field.Text, matches));
            }
        }
        catch (OperationCanceledException)
        {
            return GrammarReviewResult.Failed("The grammar check was cancelled.");
        }
        catch (HttpRequestException)
        {
            return GrammarReviewResult.Failed("Couldn't reach GrammarBot. Check your internet connection.");
        }
        catch (Exception)
        {
            return GrammarReviewResult.Failed("Something went wrong talking to GrammarBot.");
        }

        return GrammarReviewResult.Ok(suggestions);
    }

    private static string DescribeHttpError(int status) => status switch
    {
        401 or 403 => $"GrammarBot rejected the API key ({status}). Check the key in Settings.",
        429 => "GrammarBot is rate-limiting requests (429). Wait a moment and try again.",
        >= 500 => $"GrammarBot had a server error ({status}). Try again shortly.",
        _ => $"GrammarBot returned an error ({status}).",
    };

    /// <summary>
    /// Pulls the matches out of a GrammarBot /v2/check envelope into the pure
    /// mapper's input shape. Returns null when the JSON is unparseable or has no
    /// "matches" array (distinct from an empty array, which is a valid "nothing
    /// to change"). Resilient: a match missing fields is skipped, not fatal.
    /// </summary>
    private static List<GrammarBotMatch>? ParseMatches(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("matches", out var matchesEl)
                || matchesEl.ValueKind != JsonValueKind.Array)
                return null;

            var outList = new List<GrammarBotMatch>();
            foreach (var m in matchesEl.EnumerateArray())
            {
                if (!m.TryGetProperty("offset", out var offEl) || offEl.ValueKind != JsonValueKind.Number) continue;
                if (!m.TryGetProperty("length", out var lenEl) || lenEl.ValueKind != JsonValueKind.Number) continue;

                var reps = new List<string>();
                if (m.TryGetProperty("replacements", out var repsEl) && repsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var r in repsEl.EnumerateArray())
                        if (r.TryGetProperty("value", out var vEl) && vEl.ValueKind == JsonValueKind.String)
                            reps.Add(vEl.GetString()!);
                }

                string? message = null;
                if (m.TryGetProperty("message", out var msgEl) && msgEl.ValueKind == JsonValueKind.String)
                    message = msgEl.GetString();

                outList.Add(new GrammarBotMatch
                {
                    Offset = offEl.GetInt32(),
                    Length = lenEl.GetInt32(),
                    Message = message,
                    Replacements = reps,
                });
            }

            return outList;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
