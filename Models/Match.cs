namespace KrikbuzzLive.Models
{
    public class Match
    {
        public string Id { get; set; } = string.Empty; // e.g., "demo"
        public string TeamA { get; set; } = "India";
        public string TeamB { get; set; } = "Australia";
        public string Status { get; set; } = "live"; // "live", "completed"
        public int CurrentInnings { get; set; } = 1;
        public int Runs { get; set; } = 0;
        public int Wickets { get; set; } = 0;
        public int LegalBalls { get; set; } = 0; // 14 legal balls = 2.2 overs
        public int LastSeq { get; set; } = 0;
    }
}
