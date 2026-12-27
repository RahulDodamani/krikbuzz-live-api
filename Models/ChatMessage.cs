namespace KrikbuzzLive.Models
{
    public class ChatMessage
    {
        public int Id { get; set; }
        public string MatchId { get; set; } = string.Empty;
        public Guid UserId { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
