using System.Text.Json;
using Madden.API.Models;

namespace Madden.API.Services;

public class ScheduleService
{
    private readonly List<ScheduleGame> _games = new();

    public ScheduleService()
    {
        LoadSchedule();
    }

    private void LoadSchedule()
    {
        var candidatePaths = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Data", "schedule.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "Data", "schedule.json"),
            Path.Combine(AppContext.BaseDirectory, "Madden.API", "Data", "schedule.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "Madden.API", "Data", "schedule.json")
        };

        foreach (var path in candidatePaths)
        {
            if (!File.Exists(path)) continue;
            try
            {
                var json = File.ReadAllText(path);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in root.EnumerateArray())
                        TryAddGameFromElement(el);
                }
                else if (root.ValueKind == JsonValueKind.Object)
                {
                    // If schedule is an object with game-id keys, enumerate properties
                    foreach (var prop in root.EnumerateObject())
                    {
                        if (prop.Value.ValueKind == JsonValueKind.Object)
                            TryAddGameFromElement(prop.Value);
                    }
                }

                // stop at first successful load
                if (_games.Count > 0) return;
            }
            catch
            {
                // ignore and try next candidate
            }
        }
    }

    // Robust property extraction: try a few common names
    private void TryAddGameFromElement(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object) return;

        long GetLong(params string[] names)
        {
            foreach (var n in names)
            {
                if (el.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt64(out var v))
                    return v;
                if (el.TryGetProperty(n, out p) && p.ValueKind == JsonValueKind.String && long.TryParse(p.GetString(), out var sv))
                    return sv;
            }
            return 0;
        }

        int GetInt(params string[] names)
        {
            foreach (var n in names)
            {
                if (el.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var v))
                    return v;
                if (el.TryGetProperty(n, out p) && p.ValueKind == JsonValueKind.String && int.TryParse(p.GetString(), out var sv))
                    return sv;
            }
            return 0;
        }

        DateTimeOffset GetDate(params string[] names)
        {
            foreach (var n in names)
            {
                if (el.TryGetProperty(n, out var p))
                {
                    if (p.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(p.GetString(), out var dto))
                        return dto;
                    if (p.ValueKind == JsonValueKind.Number && p.TryGetInt64(out var ts))
                    {
                        try { return DateTimeOffset.FromUnixTimeSeconds(ts); } catch { }
                        try { return DateTimeOffset.FromUnixTimeMilliseconds(ts); } catch { }
                    }
                }
            }
            return DateTimeOffset.MinValue;
        }

        var awayId = GetLong("awayTeamId", "awayId", "away_team_id", "away_teamId");
        var homeId = GetLong("homeTeamId", "homeId", "home_team_id", "home_teamId");
        var week = GetInt("weekIndex", "week", "weekIndex");
        var start = GetDate("startTime", "startDate", "utcStart", "start");

        if ((awayId == 0 && homeId == 0) || week == 0) return;

        if (start == DateTimeOffset.MinValue)
            start = DateTimeOffset.UtcNow;

        _games.Add(new ScheduleGame
        {
            AwayTeamId = awayId,
            HomeTeamId = homeId,
            WeekIndex = week,
        });
    }

    public IReadOnlyList<ScheduleGame> GetGamesForWeek(int week)
        => _games.FindAll(g => g.WeekIndex == week);
}
