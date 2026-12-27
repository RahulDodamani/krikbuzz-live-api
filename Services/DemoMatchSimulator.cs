using KrikbuzzLive.Data;
using KrikbuzzLive.DTOs;
using KrikbuzzLive.Models;
using Microsoft.EntityFrameworkCore;

namespace KrikbuzzLive.Services
{
    public class DemoMatchSimulator(IServiceScopeFactory scopeFactory, ILogger<DemoMatchSimulator> logger) : BackgroundService
    {
        private static readonly string[] Batters = new[] { "R. Sharma", "V. Kohli", "S. Gill", "S. Yadav", "H. Pandya", "R. Jadeja" };
        private static readonly string[] Bowlers = new[] { "M. Starc", "P. Cummins", "J. Hazlewood", "A. Zampa", "G. Maxwell" };
        private static readonly string[] WicketTypes = new[] { "Caught", "Bowled", "LBW", "Run Out" };

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(1500, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    var matchService = scope.ServiceProvider.GetRequiredService<MatchService>();

                    var demo = await db.Matches.FirstOrDefaultAsync(m => m.Id == "demo", stoppingToken);
                    if (demo is null)
                    {
                        demo = new Match { Id = "demo", TeamA = "India", TeamB = "Australia", Status = "live" };
                        db.Matches.Add(demo);
                        await db.SaveChangesAsync(stoppingToken);
                    }

                    if (demo.LegalBalls >= 120 || demo.Wickets >= 10)
                    {
                        await db.Balls.Where(b => b.MatchId == "demo").ExecuteDeleteAsync(stoppingToken);
                        demo.Runs = 0;
                        demo.Wickets = 0;
                        demo.LegalBalls = 0;
                        demo.LastSeq = 0;
                        demo.CurrentInnings = demo.CurrentInnings == 1 ? 2 : 1;
                        await db.SaveChangesAsync(stoppingToken);
                    }

                    var req = GenerateNextBall(demo);
                    await matchService.RecordBallAsync("demo", req);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error in DemoMatchSimulator tick.");
                }

                await Task.Delay(3000, stoppingToken);
            }
        }

        private static IngestBallRequest GenerateNextBall(Match match)
        {
            var rng = Random.Shared;
            var batter = Batters[Math.Min(match.Wickets, Batters.Length - 1)];
            var bowler = Bowlers[(match.LegalBalls / 6) % Bowlers.Length];

            int roll = rng.Next(100);
            if (roll < 6)
                return new IngestBallRequest(batter, bowler, 0, true, true, WicketTypes[rng.Next(WicketTypes.Length)]);
            if (roll < 11)
                return new IngestBallRequest(batter, bowler, 1, false, false, null);
            if (roll < 23)
                return new IngestBallRequest(batter, bowler, 4, true, false, null);
            if (roll < 30)
                return new IngestBallRequest(batter, bowler, 6, true, false, null);

            int[] singles = new[] { 0, 1, 1, 2, 0, 1 };
            return new IngestBallRequest(batter, bowler, singles[rng.Next(singles.Length)], true, false, null);
        }
    }
}
