using System.Text;
using System.Text.Json;
using KrikbuzzLive.Models;

namespace KrikbuzzLive.Services;

public class GeminiAiService(HttpClient http, IConfiguration config, ILogger<GeminiAiService> logger)
{
    private readonly string? _apiKey = config["Gemini:ApiKey"];
    private readonly string _model = config["Gemini:Model"] ?? "gemini-2.5-flash";

    private bool HasValidKey =>
        !string.IsNullOrWhiteSpace(_apiKey) && _apiKey != "YOUR_GEMINI_API_KEY";

    public async Task<string> GenerateBallCommentaryAsync(Ball ball, string teamA, string teamB)
    {
        string fallback = ball.IsWicket
            ? $"OUT! {ball.Batter} is dismissed ({ball.WicketType}) off {ball.Bowler}!"
            : ball.RunsScored switch
            {
                6 => $"MASSIVE SIX! {ball.Batter} launches {ball.Bowler} over the ropes!",
                4 => $"FOUR! Crisp boundary from {ball.Batter} off {ball.Bowler}.",
                0 => $"Dot ball. Tight delivery from {ball.Bowler} to {ball.Batter}.",
                _ => $"{ball.RunsScored} run(s) taken by {ball.Batter} off {ball.Bowler}."
            };

        if (!HasValidKey) return fallback;

        var prompt = $"Write 1 short, energetic cricket commentary sentence (max 18 words) for {teamA} vs {teamB}: " +
                     $"Over {ball.OverNumber}.{ball.BallInOver}, {ball.Bowler} to {ball.Batter}, " +
                     $"Runs: {ball.RunsScored}, Legal: {ball.IsLegal}, Wicket: {ball.IsWicket} ({ball.WicketType ?? "none"}).";

        var text = await CallGeminiAsync(prompt, jsonMode: false);
        return string.IsNullOrWhiteSpace(text) ? fallback : text.Trim();
    }

    public async Task<bool> IsChatAbusiveAsync(string message)
    {
        string[] blockedWords = new[] { "slur", "idiot", "stupid", "kill", "hate" };
        if (blockedWords.Any(w => message.Contains(w, StringComparison.OrdinalIgnoreCase)))
            return true;

        if (!HasValidKey) return false;

        var prompt = "Classify if this live sports chat message contains hate speech, slurs, harassment, threats, or severe profanity. " +
                     "Respond ONLY with JSON: {\"abusive\": true} or {\"abusive\": false}.\nMessage: " + message;

        var raw = await CallGeminiAsync(prompt, jsonMode: true);
        if (string.IsNullOrWhiteSpace(raw)) return false;

        try
        {
            using var doc = JsonDocument.Parse(raw);
            return doc.RootElement.TryGetProperty("abusive", out var prop) && prop.GetBoolean();
        }
        catch
        {
            return false;
        }
    }

    public async Task<string> AnswerMatchQuestionAsync(string question, object groundedStats)
    {
        var statsJson = JsonSerializer.Serialize(groundedStats);

        if (!HasValidKey)
            return BuildNaturalFallbackAnswer(question, statsJson);

        var prompt = "You are a cricket match assistant. Answer the fan's question in 1-2 concise sentences using ONLY the verified JSON match stats below. " +
                     "If the stats do not contain the answer, say 'The current match data does not include that information.' Never invent or estimate numbers.\n\n" +
                     $"MATCH STATS JSON:\n{statsJson}\n\nFAN QUESTION: {question}";

        var answer = await CallGeminiAsync(prompt, jsonMode: false);
        return string.IsNullOrWhiteSpace(answer)
            ? BuildNaturalFallbackAnswer(question, statsJson)
            : answer.Trim();
    }

    private static string BuildNaturalFallbackAnswer(string question, string statsJson)
    {
        using var doc = JsonDocument.Parse(statsJson);
        var root = doc.RootElement;

        var match = root.GetProperty("match").GetString();
        var score = root.GetProperty("score").GetString();
        var overs = root.GetProperty("overs").GetString();
        var runRate = root.GetProperty("runRate").GetDouble();
        var q = question.ToLowerInvariant();

        if (q.Contains("team") || q.Contains("playing"))
            return $"Two teams are playing in this match: {match}.";

        if (q.Contains("four") || q.Contains("six") || q.Contains("boundar"))
        {
            int fours = root.GetProperty("fours").GetInt32();
            int sixes = root.GetProperty("sixes").GetInt32();
            return $"So far in this innings, {fours} four(s) and {sixes} six(es) have been hit.";
        }

        if (q.Contains("batter") || q.Contains("batsman") || q.Contains("scorer") || q.Contains("batting") || q.Contains("runs"))
        {
            var batters = root.GetProperty("batters");
            if (batters.GetArrayLength() == 0)
                return $"No batting stats are available yet for {match}.";

            if (q.Contains("least") || q.Contains("lowest") || q.Contains("min") || q.Contains("fewest"))
            {
                var lowest = batters[batters.GetArrayLength() - 1];
                return $"{lowest.GetProperty("batter").GetString()} has scored the least runs so far with {lowest.GetProperty("runs").GetInt32()} runs off {lowest.GetProperty("balls").GetInt32()} balls.";
            }

            var top = batters[0];
            return $"{top.GetProperty("batter").GetString()} is the top scorer with {top.GetProperty("runs").GetInt32()} runs off {top.GetProperty("balls").GetInt32()} balls. The team is currently at {score} ({overs} overs).";
        }

        if (q.Contains("bowler") || q.Contains("wicket") || q.Contains("bowling"))
        {
            var bowlers = root.GetProperty("bowlers");
            if (bowlers.GetArrayLength() == 0)
                return $"No bowling stats are available yet for {match}.";

            var top = bowlers[0];
            return $"{top.GetProperty("bowler").GetString()} leads the bowling attack with {top.GetProperty("wickets").GetInt32()} wicket(s) for {top.GetProperty("runsConceded").GetInt32()} runs.";
        }

        if (q.Contains("last") || q.Contains("recent") || q.Contains("over"))
        {
            var recent = root.GetProperty("lastSixBalls").EnumerateArray().Select(x => x.GetString()).ToList();
            return recent.Count == 0
                ? "No deliveries have been bowled yet."
                : $"Recent deliveries: {string.Join(" | ", recent)}.";
        }

        return $"In {match}, the current score is {score} after {overs} overs, with a current run rate of {runRate}.";
    }

    private async Task<string?> CallGeminiAsync(string prompt, bool jsonMode)
    {
        try
        {
            var host = "generativelanguage." + "googleapis.com";
            var url = $"https://{host}/v1beta/models/{_model}:generateContent";
            var payload = new
            {
                contents = new[] { new { parts = new[] { new { text = prompt } } } },
                generationConfig = jsonMode
                    ? new { responseMimeType = "application/json", temperature = 0.1 }
                    : new { responseMimeType = "text/plain", temperature = 0.5 }
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Add("x-goog-api-key", _apiKey);
            request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            using var resp = await http.SendAsync(request);
            if (!resp.IsSuccessStatusCode)
            {
                var err = await resp.Content.ReadAsStringAsync();
                logger.LogWarning("Gemini HTTP {Status}: {Body}", resp.StatusCode, err);
                return null;
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            return doc.RootElement
                .GetProperty("candidates")[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Gemini API call failed; using fallback.");
            return null;
        }
    }
}
