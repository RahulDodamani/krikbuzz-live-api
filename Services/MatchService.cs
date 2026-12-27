using KrikbuzzLive.Data;
using KrikbuzzLive.DTOs;
using KrikbuzzLive.Models;
using Microsoft.EntityFrameworkCore;

namespace KrikbuzzLive.Services;

public class MatchService(AppDbContext db, MatchWebSocketHub hub, CommentaryQueue commentaryQueue)
{
    public static string FormatOvers(int legalBalls) => $"{legalBalls / 6}.{legalBalls % 6}";

    public static double CalcRunRate(int runs, int legalBalls) =>
        legalBalls == 0 ? 0.0 : Math.Round(runs / (legalBalls / 6.0), 2);

    public async Task<BallDto> RecordBallAsync(string matchId, IngestBallRequest req)
    {
        var match = await db.Matches.FirstOrDefaultAsync(m => m.Id == matchId)
            ?? throw new KeyNotFoundException($"Match '{matchId}' not found.");

        int overNumber = (match.LegalBalls / 6) + 1;
        int ballInOver = (match.LegalBalls % 6) + 1;

        match.LastSeq += 1;
        match.Runs += req.RunsScored;
        if (req.IsWicket) match.Wickets += 1;
        if (req.IsLegal) match.LegalBalls += 1;

        var ball = new Ball
        {
            MatchId = match.Id,
            Seq = match.LastSeq,
            Innings = match.CurrentInnings,
            OverNumber = overNumber,
            BallInOver = ballInOver,
            Batter = req.Batter,
            Bowler = req.Bowler,
            RunsScored = req.RunsScored,
            IsLegal = req.IsLegal,
            IsWicket = req.IsWicket,
            WicketType = req.IsWicket ? (req.WicketType ?? "Caught") : null
        };

        db.Balls.Add(ball);
        await db.SaveChangesAsync();

        // Queue async AI commentary generation without blocking live ball broadcast
        await commentaryQueue.EnqueueAsync(ball.Id);

        var dto = new BallDto(
            ball.Seq, ball.MatchId, ball.Innings, ball.OverNumber, ball.BallInOver,
            ball.Batter, ball.Bowler, ball.RunsScored, ball.IsLegal, ball.IsWicket,
            ball.WicketType, ball.Commentary, ball.CreatedAt);

        await hub.BroadcastAsync(match.Id, new
        {
            type = "ball",
            seq = ball.Seq,
            data = dto,
            score = new
            {
                runs = match.Runs,
                wickets = match.Wickets,
                overs = FormatOvers(match.LegalBalls),
                runRate = CalcRunRate(match.Runs, match.LegalBalls)
            }
        });

        // If the 6th legal ball of the over just finished, score predictions for this over
        if (req.IsLegal && match.LegalBalls % 6 == 0)
        {
            await ScoreCompletedOverAsync(match.Id, match.CurrentInnings, overNumber);
        }

        return dto;
    }

    private async Task ScoreCompletedOverAsync(string matchId, int innings, int completedOver)
    {
        var pendingPredictions = await db.Predictions
            .Where(p => p.MatchId == matchId && p.Innings == innings && p.Over == completedOver && p.PointsAwarded == null)
            .ToListAsync();

        if (pendingPredictions.Count == 0) return;

        int overRuns = await db.Balls
            .Where(b => b.MatchId == matchId && b.Innings == innings && b.OverNumber == completedOver)
            .SumAsync(b => b.RunsScored);

        string actualBucket = overRuns <= 5 ? "0-5" : (overRuns <= 10 ? "6-10" : "11+");

        foreach (var pred in pendingPredictions)
        {
            pred.PointsAwarded = CalculateBucketPoints(pred.Bucket, actualBucket);
        }

        await db.SaveChangesAsync();

        var leaderboard = await GetLeaderboardAsync(matchId);
        await hub.BroadcastAsync(matchId, new
        {
            type = "leaderboard",
            over = completedOver,
            overRuns,
            actualBucket,
            leaderboard
        });
    }

    private static int CalculateBucketPoints(string predicted, string actual)
    {
        if (predicted == actual) return 10;

        bool isAdjacent =
            (predicted == "0-5" && actual == "6-10") ||
            (predicted == "6-10" && (actual == "0-5" || actual == "11+")) ||
            (predicted == "11+" && actual == "6-10");

        return isAdjacent ? 3 : 0;
    }

    public async Task<List<LeaderboardEntryDto>> GetLeaderboardAsync(string matchId)
    {
        var raw = await db.Predictions
            .AsNoTracking()
            .Where(p => p.MatchId == matchId && p.PointsAwarded != null)
            .GroupBy(p => new { p.UserId, p.User!.Name })
            .Select(g => new
            {
                g.Key.UserId,
                g.Key.Name,
                TotalPoints = g.Sum(x => x.PointsAwarded ?? 0),
                CorrectPredictions = g.Count(x => x.PointsAwarded == 10)
            })
            .OrderByDescending(x => x.TotalPoints)
            .ThenByDescending(x => x.CorrectPredictions)
            .Take(20)
            .ToListAsync();

        return raw.Select((x, idx) => new LeaderboardEntryDto(
            idx + 1, x.UserId, x.Name, x.TotalPoints, x.CorrectPredictions
        )).ToList();
    }
}
