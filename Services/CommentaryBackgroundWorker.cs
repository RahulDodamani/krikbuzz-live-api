using System.Threading.Channels;
using KrikbuzzLive.Data;
using Microsoft.EntityFrameworkCore;

namespace KrikbuzzLive.Services;

public class CommentaryQueue
{
    private readonly Channel<int> _channel = Channel.CreateUnbounded<int>();
    public ValueTask EnqueueAsync(int ballId) => _channel.Writer.WriteAsync(ballId);
    public IAsyncEnumerable<int> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}

public class CommentaryBackgroundWorker(
    CommentaryQueue queue,
    IServiceScopeFactory scopeFactory,
    MatchWebSocketHub hub,
    ILogger<CommentaryBackgroundWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var ballId in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var ai = scope.ServiceProvider.GetRequiredService<GeminiAiService>();

                var ball = await db.Balls.FirstOrDefaultAsync(b => b.Id == ballId, stoppingToken);
                if (ball is null) continue;

                var match = await db.Matches.AsNoTracking().FirstOrDefaultAsync(m => m.Id == ball.MatchId, stoppingToken);
                var commentary = await ai.GenerateBallCommentaryAsync(
                    ball, match?.TeamA ?? "Team A", match?.TeamB ?? "Team B");

                ball.Commentary = commentary;
                await db.SaveChangesAsync(stoppingToken);

                await hub.BroadcastAsync(ball.MatchId, new
                {
                    type = "commentary",
                    seq = ball.Seq,
                    text = commentary
                });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to generate async commentary for ball {BallId}", ballId);
            }
        }
    }
}
