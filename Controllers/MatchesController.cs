using KrikbuzzLive.Data;
using KrikbuzzLive.DTOs;
using KrikbuzzLive.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KrikbuzzLive.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class MatchesController(AppDbContext db, MatchService matchService) : ControllerBase
    {

        [HttpGet]
        public async Task<IActionResult> GetMatches()
        {
            var matches = await db.Matches.AsNoTracking().ToListAsync();
            var result = matches.Select(m => new MatchSummaryDto(
                m.Id, m.TeamA, m.TeamB, m.Status, m.CurrentInnings,
                m.Runs, m.Wickets,
                MatchService.FormatOvers(m.LegalBalls),
                MatchService.CalcRunRate(m.Runs, m.LegalBalls),
                m.LastSeq
            ));
            return Ok(result);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetMatch(string id)
        {
            var m = await db.Matches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (m is null) return NotFound(new { error = "Match not found." });

            var recentBalls = await db.Balls
                .AsNoTracking()
                .Where(b => b.MatchId == id)
                .OrderByDescending(b => b.Seq)
                .Take(12)
                .OrderBy(b => b.Seq)
                .Select(b => new BallDto(
                    b.Seq, b.MatchId, b.Innings, b.OverNumber, b.BallInOver,
                    b.Batter, b.Bowler, b.RunsScored, b.IsLegal, b.IsWicket,
                    b.WicketType, b.Commentary, b.CreatedAt))
                .ToListAsync();

            return Ok(new
            {
                match = new MatchSummaryDto(
                    m.Id, m.TeamA, m.TeamB, m.Status, m.CurrentInnings,
                    m.Runs, m.Wickets,
                    MatchService.FormatOvers(m.LegalBalls),
                    MatchService.CalcRunRate(m.Runs, m.LegalBalls),
                    m.LastSeq),
                recentBalls
            });
        }

        [HttpGet("{id}/balls")]
        public async Task<IActionResult> GetBalls(string id, [FromQuery] int since = 0)
        {
            var balls = await db.Balls
                .AsNoTracking()
                .Where(b => b.MatchId == id && b.Seq > since)
                .OrderBy(b => b.Seq)
                .Select(b => new BallDto(
                    b.Seq, b.MatchId, b.Innings, b.OverNumber, b.BallInOver,
                    b.Batter, b.Bowler, b.RunsScored, b.IsLegal, b.IsWicket,
                    b.WicketType, b.Commentary, b.CreatedAt))
                .ToListAsync();

            return Ok(balls);
        }

        [Authorize(Roles = "admin")]
        [HttpPost("{id}/balls")]
        public async Task<IActionResult> PostBall(string id, [FromBody] IngestBallRequest req)
        {
            try
            {
                var ball = await matchService.RecordBallAsync(id, req);
                return Ok(ball);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { error = ex.Message });
            }
        }
    }
}
