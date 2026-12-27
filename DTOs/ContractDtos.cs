namespace KrikbuzzLive.DTOs;

public class ContractDtos
{
    public record SignupRequest(string Email, string Password, string Name, string? Role = "fan");
    public record LoginRequest(string Email, string Password);
    public record UserDto(Guid Id, string Email, string Name, string Role);
    public record AuthResponse(string Token, UserDto User);
}

public record MatchSummaryDto(
    string Id,
    string TeamA,
    string TeamB,
    string Status,
    int CurrentInnings,
    int Runs,
    int Wickets,
    string Overs,
    double RunRate,
    int LastSeq
);

public record BallDto(
    int Seq,
    string MatchId,
    int Innings,
    int OverNumber,
    int BallInOver,
    string Batter,
    string Bowler,
    int RunsScored,
    bool IsLegal,
    bool IsWicket,
    string? WicketType,
    string? Commentary,
    DateTime CreatedAt
);

public record IngestBallRequest(
    string Batter,
    string Bowler,
    int RunsScored,
    bool IsLegal = true,
    bool IsWicket = false,
    string? WicketType = null
);

public record CreatePredictionRequest(int Innings, int Over, string Bucket);

public record PredictionDto(
    int Id,
    string MatchId,
    Guid UserId,
    int Innings,
    int Over,
    string Bucket,
    int? PointsAwarded,
    DateTime CreatedAt
);

public record LeaderboardEntryDto(
    int Rank,
    Guid UserId,
    string Name,
    int TotalPoints,
    int CorrectPredictions
);

public record ChatRequest(string Text);

public record ChatMessageDto(
    int Id,
    string MatchId,
    Guid UserId,
    string UserName,
    string Text,
    DateTime CreatedAt
);

public record AskRequest(string Question);

public record AskResponse(string Answer, object GroundedStats);
