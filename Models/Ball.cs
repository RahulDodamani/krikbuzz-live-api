namespace KrikbuzzLive.Models
{
    public class Ball
    {
        public int Id { get; set; }
        public string MatchId { get; set; } = string.Empty;
        public int Seq { get; set; } // Strictly increasing per match (1, 2, 3...)
        public int Innings { get; set; }
        public int OverNumber { get; set; } // 1-indexed over (e.g., Over 1 = balls 0.1 to 0.6)
        public int BallInOver { get; set; } // 1 to 6
        public string Batter { get; set; } = string.Empty;
        public string Bowler { get; set; } = string.Empty;
        public int RunsScored { get; set; } // Runs off bat + extras
        public bool IsLegal { get; set; } = true; // False for wide/no-ball
        public bool IsWicket { get; set; } = false;
        public string? WicketType { get; set; }
        public string? Commentary { get; set; } // Filled asynchronously by AI
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
