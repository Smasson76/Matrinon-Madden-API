namespace Madden.API.Utilities;

public static class StatusHelper {
    public static string GetStatusEmoji(int status, int homeScore, int awayScore)
        => status switch {
            1 => "🕒 Not Played",
            2 => "⏳ In Progress",
            3 => $"✅ Final {awayScore}-{homeScore}",
            _ => "❓ Unknown"
        };
}
