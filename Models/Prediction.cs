namespace KrikbuzzLive.Models
{
    public class Prediction
    {
        public int Id { get; set; }
        public string MatchId { get; set; } = string.Empty;
        public Guid UserId { get; set; }
        public User? User { get; set; }
        public int Innings { get; set; }
        public int Over { get; set; }
        public string Bucket { get; set; } = string.Empty; // "0-5", "6-10", "11+"
        public int? PointsAwarded { get; set; } // Null until over completes (10, 3, or 0)
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
