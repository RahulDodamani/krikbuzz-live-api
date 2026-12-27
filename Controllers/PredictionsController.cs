using KrikbuzzLive.Data;
using KrikbuzzLive.DTOs;
using KrikbuzzLive.Models;
using KrikbuzzLive.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace KrikbuzzLive.Controllers
{
    [Route("api/matches/{matchId}")]
    [ApiController]
    public class PredictionsController(AppDbContext db, MatchService matchService) : ControllerBase
    {
        private static readonly HashSet<string> ValidBuckets = ["0-5", "6-10", "11+"];

        [Authorize]
        [HttpPost("predictions")]
        public async Task<IActionResult> SubmitPrediction(string matchId, [FromBody] CreatePredictionRequest req)
        {
            if (!ValidBuckets.Contains(req.Bucket))
                return BadRequest(new { error = "Bucket must be one of: '0-5', '6-10', '11+'." });

            var match = await db.Matches.AsNoTracking().FirstOrDefaultAsync(m => m.Id == matchId);
            if (match is null)
                return NotFound(new { error = "Match not found." });

            // Lock rule: once an over has started (or passed), predictions for it are closed
            int currentOver = (match.LegalBalls / 6) + 1;
            if (req.Innings < match.CurrentInnings || (req.Innings == match.CurrentInnings && req.Over <= currentOver))
                return BadRequest(new { error = $"Predictions for Over {req.Over} are locked (current over is {currentOver})." });

            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out var userId))
                return Unauthorized();

            bool alreadyExists = await db.Predictions.AnyAsync(p =>
                p.MatchId == matchId && p.UserId == userId && p.Innings == req.Innings && p.Over == req.Over);

            if (alreadyExists)
                return Conflict(new { error = "You have already submitted a prediction for this over." });

            var prediction = new Prediction
            {
                MatchId = matchId,
                UserId = userId,
                Innings = req.Innings,
                Over = req.Over,
                Bucket = req.Bucket
            };

            db.Predictions.Add(prediction);
            await db.SaveChangesAsync();

            return Ok(new PredictionDto(
                prediction.Id, prediction.MatchId, prediction.UserId,
                prediction.Innings, prediction.Over, prediction.Bucket,
                prediction.PointsAwarded, prediction.CreatedAt));
        }

        [Authorize]
        [HttpGet("predictions/me")]
        public async Task<IActionResult> GetMyPredictions(string matchId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out var userId))
                return Unauthorized();

            var list = await db.Predictions
                .AsNoTracking()
                .Where(p => p.MatchId == matchId && p.UserId == userId)
                .OrderByDescending(p => p.Innings)
                .ThenByDescending(p => p.Over)
                .Select(p => new PredictionDto(
                    p.Id, p.MatchId, p.UserId, p.Innings, p.Over,
                    p.Bucket, p.PointsAwarded, p.CreatedAt))
                .ToListAsync();

            return Ok(list);
        }

        [HttpGet("leaderboard")]
        public async Task<IActionResult> GetLeaderboard(string matchId)
        {
            var leaderboard = await matchService.GetLeaderboardAsync(matchId);
            return Ok(leaderboard);
        }
    }
}
