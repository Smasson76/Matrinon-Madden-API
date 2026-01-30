using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Madden.API.Models;

public static class TeamLookup
{
    public static readonly Dictionary<long, string> TeamNames = new();

    static TeamLookup()
    {
        var candidatePaths = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Data", "teams.json"),
            Path.Combine(AppContext.BaseDirectory, "Madden.API", "Data", "teams.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "Data", "teams.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "Madden.API", "Data", "teams.json")
        };

        foreach (var path in candidatePaths)
        {
            if (!File.Exists(path))
                continue;

            try
            {
                var json = File.ReadAllText(path);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                foreach (var prop in root.EnumerateObject())
                {
                    if (!long.TryParse(prop.Name, out var teamId))
                        continue;

                    if (prop.Value.TryGetProperty("teamName", out var teamNameProp) && teamNameProp.ValueKind == JsonValueKind.String)
                    {
                        var name = teamNameProp.GetString();
                        if (!string.IsNullOrEmpty(name))
                            TeamNames[teamId] = name;
                    }
                    else if (prop.Value.TryGetProperty("displayName", out var displayNameProp) && displayNameProp.ValueKind == JsonValueKind.String)
                    {
                        var name = displayNameProp.GetString();
                        if (!string.IsNullOrEmpty(name))
                            TeamNames[teamId] = name;
                    }
                }

                //Successfully loaded — stop checking other locations
                if (TeamNames.Count > 0)
                    return;
            }
            catch
            {
                //If parsing fails for this file, try next candidate.
            }
        }

        //Fallback mappings (keep existing manual entries so lookups still work when file isn't present)
        TeamNames[775553053] = "Raiders";
        TeamNames[775553056] = "Chiefs";
        TeamNames[775553040] = "Bills";
        TeamNames[775553037] = "Dolphins";
        TeamNames[775553049] = "Bengals";
        TeamNames[775553025] = "Steelers";
    }

    public static string GetTeamName(long teamId)
        => TeamNames.TryGetValue(teamId, out var name) ? name : $"Team {teamId}";
}
