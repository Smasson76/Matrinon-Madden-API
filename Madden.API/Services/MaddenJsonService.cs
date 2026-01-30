using System.Text.Json;

namespace Madden.API.Services;

public class MaddenJsonService {
    private readonly JsonSerializerOptions _options;

    public MaddenJsonService() {
        // Optional: ignore case in JSON property names
        _options = new JsonSerializerOptions {
            PropertyNameCaseInsensitive = true
        };
    }

    /// <summary>
    /// Reads a JSON file and deserializes it into the specified type.
    /// </summary>
    /// <typeparam name="T">Type to deserialize to</typeparam>
    /// <param name="filePath">Path to JSON file</param>
    /// <returns>Deserialized object</returns>
    public T ReadJson<T>(string filePath) {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"JSON file not found: {filePath}");

        var json = File.ReadAllText(filePath);
        return JsonSerializer.Deserialize<T>(json, _options)
               ?? throw new InvalidOperationException($"Failed to deserialize {filePath}");
    }

    /// <summary>
    /// Reads the Madden schedule JSON (schedule.json) into ScheduleRoot
    /// </summary>
    public Models.ScheduleRoot ReadSchedule(string filePath = "Data/schedule.json") {
        return ReadJson<Models.ScheduleRoot>(filePath);
    }

    /// <summary>
    /// Reads the Madden team info JSON (teamInfo.json) into a dictionary
    /// </summary>
    public Dictionary<long, string> ReadTeams(string filePath = "Data/teams.json") {
        return ReadJson<Dictionary<long, string>>(filePath);
    }
}
