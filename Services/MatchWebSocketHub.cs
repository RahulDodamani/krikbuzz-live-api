using KrikbuzzLive.Data;
using KrikbuzzLive.DTOs;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace KrikbuzzLive.Services
{
    public class MatchWebSocketHub(IServiceScopeFactory scopeFactory)
    {
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<Guid, WebSocket>> _rooms = new();
        private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

        public async Task HandleConnectionAsync(HttpContext context)
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            var matchId = context.Request.Query["matchId"].ToString();
            if (string.IsNullOrWhiteSpace(matchId))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync("matchId query parameter is required.");
                return;
            }

            int.TryParse(context.Request.Query["since"], out var since);

            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            var clientId = Guid.NewGuid();
            var room = _rooms.GetOrAdd(matchId, _ => new ConcurrentDictionary<Guid, WebSocket>());

            try
            {
                // 1. Replay missed balls first if 'since' was provided
                if (context.Request.Query.ContainsKey("since"))
                {
                    using var scope = scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                    var missedBalls = await db.Balls
                        .AsNoTracking()
                        .Where(b => b.MatchId == matchId && b.Seq > since)
                        .OrderBy(b => b.Seq)
                        .ToListAsync(context.RequestAborted);

                    foreach (var b in missedBalls)
                    {
                        var dto = new BallDto(
                            b.Seq, b.MatchId, b.Innings, b.OverNumber, b.BallInOver,
                            b.Batter, b.Bowler, b.RunsScored, b.IsLegal, b.IsWicket,
                            b.WicketType, b.Commentary, b.CreatedAt);

                        await SendJsonAsync(socket, new { type = "ball", seq = b.Seq, data = dto }, context.RequestAborted);
                    }
                }

                // 2. Register socket for live broadcasts
                room[clientId] = socket;

                // 3. Keep connection alive until client disconnects
                var buffer = new byte[1024];
                while (socket.State == WebSocketState.Open)
                {
                    var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), context.RequestAborted);
                    if (result.MessageType == WebSocketMessageType.Close)
                        break;
                }
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
            finally
            {
                room.TryRemove(clientId, out _);
                if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                {
                    try { await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closed", CancellationToken.None); }
                    catch { /* ignore close race */ }
                }
            }
        }

        public async Task BroadcastAsync(string matchId, object payload)
        {
            if (!_rooms.TryGetValue(matchId, out var room) || room.IsEmpty)
                return;

            var json = JsonSerializer.Serialize(payload, JsonOpts);
            var bytes = Encoding.UTF8.GetBytes(json);
            var segment = new ArraySegment<byte>(bytes);

            var deadClients = new List<Guid>();

            foreach (var (id, ws) in room)
            {
                if (ws.State != WebSocketState.Open)
                {
                    deadClients.Add(id);
                    continue;
                }

                try
                {
                    await ws.SendAsync(segment, WebSocketMessageType.Text, true, CancellationToken.None);
                }
                catch
                {
                    deadClients.Add(id);
                }
            }

            foreach (var id in deadClients)
                room.TryRemove(id, out _);
        }

        private static Task SendJsonAsync(WebSocket socket, object payload, CancellationToken ct)
        {
            var json = JsonSerializer.Serialize(payload, JsonOpts);
            var bytes = Encoding.UTF8.GetBytes(json);
            return socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, ct);
        }
    }
}
