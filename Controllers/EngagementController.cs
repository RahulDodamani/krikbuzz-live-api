using System.Collections.Concurrent;
using System.Security.Claims;
using KrikbuzzLive.Data;
using KrikbuzzLive.DTOs;
using KrikbuzzLive.Models;
using KrikbuzzLive.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KrikbuzzLive.Controllers;

[ApiController]
[Route("api/matches/{matchId}")]
public class EngagementController(
    AppDbContext db,
    GeminiAiService aiService,
    MatchWebSocketHub hub) : ControllerBase
{
    // Sliding window rate limiter: max 5 messages per 10 seconds per user
    private static readonly ConcurrentDictionary<Guid, Queue<DateTime>> RateWindows = new();

    [HttpGet("chat")]
    public async Task<IActionResult> GetRecentChat(string matchId)
    {
        var messages = await db.ChatMessages
            .AsNoTracking()
            .Where(c => c.MatchId == matchId)
            .OrderByDescending(c => c.Id)
            .Take(50)
            .OrderBy(c => c.Id)
            .Select(c => new ChatMessageDto(c.Id, c.MatchId, c.UserId, c.UserName, c.Text, c.CreatedAt))
            .ToListAsync();

        return Ok(messages);
    }

    [Authorize]
    [HttpPost("chat")]
    public async Task<IActionResult> PostChat(string matchId, [FromBody] ChatRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Text) || req.Text.Length > 300)
            return BadRequest(new { error = "Message must be between 1 and 300 characters." });

        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var userName = User.FindFirstValue(ClaimTypes.Name) ?? "Fan";
        if (!Guid.TryParse(userIdStr, out var userId))
            return Unauthorized();

        // 1. Check 5 messages / 10 seconds rate limit
        if (IsRateLimited(userId))
            return StatusCode(StatusCodes.Status429TooManyRequests, new { error = "Rate limit exceeded (max 5 messages per 10 seconds)." });

        // 2. AI Moderation check
        if (await aiService.IsChatAbusiveAsync(req.Text))
            return UnprocessableEntity(new { error = "Message blocked by moderation policy." });

        var msg = new ChatMessage
        {
            MatchId = matchId,
            UserId = userId,
            UserName = userName,
            Text = req.Text.Trim()
        };

        db.ChatMessages.Add(msg);
        await db.SaveChangesAsync();

        var dto = new ChatMessageDto(msg.Id, msg.MatchId, msg.UserId, msg.UserName, msg.Text, msg.CreatedAt);
        await hub.BroadcastAsync(matchId, new { type = "chat", data = dto });

        return Ok(dto);
    }

    [HttpPost("ask")]
    public async Task<IActionResult> AskMatch(string matchId, [FromBody] AskRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Question))
            return BadRequest(new { error = "Question is required." });

        var match = await db.Matches.AsNoTracking().FirstOrDefaultAsync(m => m.Id == matchId);
        if (match is null)
            return NotFound(new { error = "Match not found." });

        var balls = await db.Balls
            .AsNoTracking()
            .Where(b => b.MatchId == matchId && b.Innings == match.CurrentInnings)
            .OrderBy(b => b.Seq)
            .ToListAsync();

        var topBatters = balls
            .GroupBy(b => b.Batter)
            .Select(g => new { batter = g.Key, runs = g.Sum(x => x.RunsScored), balls = g.Count(x => x.IsLegal) })
            .OrderByDescending(x => x.runs)
            .Take(3)
            .ToList();

        var topBowlers = balls
            .GroupBy(b => b.Bowler)
            .Select(g => new { bowler = g.Key, wickets = g.Count(x => x.IsWicket), runsConceded = g.Sum(x => x.RunsScored) })
            .OrderByDescending(x => x.wickets)
            .ThenBy(x => x.runsConceded)
            .Take(3)
            .ToList();

        var recentSix = balls.TakeLast(6).Select(b =>
            $"{b.OverNumber}.{b.BallInOver}: {b.Bowler} to {b.Batter} -> {(b.IsWicket ? "WICKET" : b.RunsScored + " runs")}"
        ).ToList();

        var groundedStats = new
        {
            match = $"{match.TeamA} vs {match.TeamB}",
            innings = match.CurrentInnings,
            score = $"{match.Runs}/{match.Wickets}",
            overs = MatchService.FormatOvers(match.LegalBalls),
            runRate = MatchService.CalcRunRate(match.Runs, match.LegalBalls),
            topBatters,
            topBowlers,
            lastSixBalls = recentSix
        };

        var answer = await aiService.AnswerMatchQuestionAsync(req.Question, groundedStats);
        return Ok(new AskResponse(answer, groundedStats));
    }

    private static bool IsRateLimited(Guid userId)
    {
        var now = DateTime.UtcNow;
        var queue = RateWindows.GetOrAdd(userId, _ => new Queue<DateTime>());

        lock (queue)
        {
            while (queue.Count > 0 && (now - queue.Peek()).TotalSeconds > 10)
                queue.Dequeue();

            if (queue.Count >= 5)
                return true;

            queue.Enqueue(now);
            return false;
        }
    }
}
