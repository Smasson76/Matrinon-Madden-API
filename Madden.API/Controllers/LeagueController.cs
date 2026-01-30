using System.Text;
using System.Text.Json;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using Madden.API.Models;
using Madden.API.Services;
using Madden.API.Utilities;
using Microsoft.AspNetCore.Mvc;

namespace Madden.API.Controllers;

[ApiController]
[Route("api/league")]
public class LeagueController : ControllerBase
{
    private readonly DiscordService _discord;
    private readonly MaddenJsonService _madden;
    private const string WebhookUrl = "https://discordapp.com/api/webhooks/1464726491043598498/1ef0Z4N_DIY39qEud7p1sDeT7Ho6vLS7W4nmZ-QDDloEHNymFgWwQa3L8VNoQhUBy6b2";

    public LeagueController(DiscordService discord, MaddenJsonService madden) {
        _discord = discord;
        _madden = madden;
    }

    [HttpPost("week/{week}/schedule")]
    public async Task<IActionResult> PostSchedule(int week)
    {
        if (week < 1)
            return BadRequest("Week must be 1 or greater.");

        var scheduleRoot = _madden.ReadJson<ScheduleRoot>("Data/schedules.json");

        var allGames = scheduleRoot.Reg.SelectMany(d => d.Values).ToList();

        //Convert requested week number to zero-based WeekIndex
        var weekIndex = week - 1;

        var weekGames = allGames.Where(g => g.WeekIndex == weekIndex).ToList();

        if (!weekGames.Any())
            return NotFound($"No Week {week} games found.");

        // Build description
        var description = string.Join("\n", weekGames.Select(g => {
            var away = TeamLookup.GetTeamName(g.AwayTeamId);
            var home = TeamLookup.GetTeamName(g.HomeTeamId);
            var status = StatusHelper.GetStatusEmoji(g.Status, g.HomeScore, g.AwayScore);
            return $"**{away} @ {home}** — {status}";
        }));

        var embed = new DiscordEmbed {
            Title = $"🏈 Week {week} Schedule",
            Description = description,
            Color = 0x1E90FF
        };

        await _discord.SendEmbedAsync(WebhookUrl, embed);

        return Ok($"Week {week} schedule posted to Discord.");
    }

    // Returns minimal team list for populating a dropdown (id, display name, abbr).
    [HttpGet("teams")]
    public IActionResult GetTeamsForDropdown()
    {
        var teams = _madden.ReadJson<Dictionary<string, JsonElement>>("Data/teams.json");
        if (teams == null || !teams.Any())
            return NotFound("No teams found in Data/teams.json.");

        var list = teams.Select(kv =>
        {
            var el = kv.Value;
            string displayName = el.TryGetProperty("displayName", out var pDisplay) && pDisplay.ValueKind == JsonValueKind.String ? pDisplay.GetString()! : null;
            string abbr = el.TryGetProperty("abbrName", out var pAbbr) && pAbbr.ValueKind == JsonValueKind.String ? pAbbr.GetString()! : null;
            string teamName = el.TryGetProperty("teamName", out var pTeam) && pTeam.ValueKind == JsonValueKind.String ? pTeam.GetString()! : null;

            return new {
                Id = kv.Key,
                DisplayName = displayName ?? teamName ?? abbr ?? kv.Key,
                Abbr = abbr
            };
        })
        .OrderBy(t => t.DisplayName)
        .ToList();

        return Ok(list);
    }

    // Posts all teams or a single selected team.
    // If `teamId` query parameter is provided (the dictionary key from Data/teams.json),
    // only that team is posted; otherwise all teams are posted.
    [HttpPost("teams/post")]
    public async Task<IActionResult> PostAllTeams([FromQuery] string? teamId)
    {
        var teams = _madden.ReadJson<Dictionary<string, JsonElement>>("Data/teams.json");
        if (teams == null || !teams.Any())
            return NotFound("No teams found in Data/teams.json.");

        // If a specific teamId was requested, validate and reduce the set
        IEnumerable<KeyValuePair<string, JsonElement>> toPost;
        if (!string.IsNullOrWhiteSpace(teamId))
        {
            if (!teams.TryGetValue(teamId, out var single))
                return NotFound($"Team with id '{teamId}' not found.");

            toPost = new[] { new KeyValuePair<string, JsonElement>(teamId, single) };
        }
        else
        {
            toPost = teams;
        }

        foreach (var kv in toPost)
        {
            var element = kv.Value;

            string displayName = element.TryGetProperty("displayName", out var pDisplay) && pDisplay.ValueKind == JsonValueKind.String ? pDisplay.GetString()! : null;
            string teamName = element.TryGetProperty("teamName", out var pTeam) && pTeam.ValueKind == JsonValueKind.String ? pTeam.GetString()! : null;
            string abbr = element.TryGetProperty("abbrName", out var pAbbr) && pAbbr.ValueKind == JsonValueKind.String ? pAbbr.GetString()! : null;
            string city = element.TryGetProperty("cityName", out var pCity) && pCity.ValueKind == JsonValueKind.String ? pCity.GetString()! : null;

            int teamOvr = element.TryGetProperty("teamOvr", out var pOvr) && pOvr.ValueKind == JsonValueKind.Number ? pOvr.GetInt32() : 0;
            int wins = element.TryGetProperty("totalWins", out var pW) && pW.ValueKind == JsonValueKind.Number ? pW.GetInt32() : 0;
            int losses = element.TryGetProperty("totalLosses", out var pL) && pL.ValueKind == JsonValueKind.Number ? pL.GetInt32() : 0;
            long capAvailable = 0;
            if (element.TryGetProperty("capAvailable", out var pCap) && pCap.ValueKind == JsonValueKind.Number)
            {
                if (pCap.TryGetInt64(out var capVal)) capAvailable = capVal;
                else if (pCap.TryGetDouble(out var capD)) capAvailable = (long)capD;
            }

            int primaryColor = element.TryGetProperty("primaryColor", out var pColor) && pColor.ValueKind == JsonValueKind.Number ? pColor.GetInt32() : 0;

            var descLines = new List<string>();
            if (!string.IsNullOrEmpty(city)) descLines.Add($"City: {city}");
            if (!string.IsNullOrEmpty(teamName)) descLines.Add($"Name: {teamName}");
            if (!string.IsNullOrEmpty(abbr)) descLines.Add($"Abbr: {abbr}");
            descLines.Add($"OVR: {teamOvr}");
            descLines.Add($"Record: {wins}-{losses}");
            descLines.Add($"Cap Available: {capAvailable:N0}");
            var description = string.Join("\n", descLines);

            var embed = new DiscordEmbed
            {
                Title = !string.IsNullOrEmpty(displayName) ? $"{displayName} ({abbr})" : $"Team {kv.Key}",
                Description = description,
                Color = primaryColor
            };

            //Send one embed per team. Add a small delay to avoid hitting rate limits.
            await _discord.SendEmbedAsync(WebhookUrl, embed);
            await Task.Delay(150);
        }

        return Ok(teamId is null ? $"Posted {teams.Count} teams to Discord." : $"Posted team {teamId} to Discord.");
    }

    // New endpoint: create Discord channels for every game in the schedule (or a single week).
    // Usage:
    // POST /api/league/discord/create-channels-for-schedule?guildId=GUILD_ID&week=16
    // If `week` omitted, channels will be created for every game in the schedule file.
    [HttpPost("discord/create-channels-for-schedule")]
    public async Task<IActionResult> CreateChannelsForSchedule([FromQuery] string? guildId, [FromQuery] int? week = null, [FromQuery] string? parentId = null)
    {
        if (string.IsNullOrWhiteSpace(guildId))
            return BadRequest("Query parameter 'guildId' is required.");

        var botToken = Environment.GetEnvironmentVariable("DISCORD_BOT_TOKEN");
        if (string.IsNullOrWhiteSpace(botToken))
            return StatusCode(500, "Discord bot token not configured. Set DISCORD_BOT_TOKEN environment variable.");

        var scheduleRoot = _madden.ReadJson<ScheduleRoot>("Data/schedules.json");
        if (scheduleRoot == null) return NotFound("schedules.json not found or invalid.");

        var allGames = scheduleRoot.Reg.SelectMany(d => d.Values).ToList();

        // Filter by week if specified, then keep only games that have not been played (Status == 1).
        var gamesQuery = week.HasValue
            ? allGames.Where(g => g.WeekIndex == week.Value - 1)
            : allGames.AsEnumerable();

        var gamesToCreate = gamesQuery.Where(g => g.Status == 1).ToList();

        if (!gamesToCreate.Any())
            return NotFound("No unplayed games found for the requested week or schedule.");

        // Load teams.json so we can read configured Discord role IDs for teams (optional).
        var teamsJson = _madden.ReadJson<Dictionary<string, JsonElement>>("Data/teams.json");

        using var client = new HttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bot", botToken);

        // Fetch guild roles once so we can try to match team names to role names when there's no explicit mapping
        List<(string Id, string Name)> guildRoles = new();
        try
        {
            var rolesUrl = $"https://discord.com/api/v10/guilds/{guildId}/roles";
            var rolesRes = await client.GetAsync(rolesUrl);
            if (rolesRes.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await rolesRes.Content.ReadAsStringAsync());
                foreach (var r in doc.RootElement.EnumerateArray())
                {
                    var id = r.TryGetProperty("id", out var pId) && pId.ValueKind == JsonValueKind.String ? pId.GetString()! : null;
                    var name = r.TryGetProperty("name", out var pName) && pName.ValueKind == JsonValueKind.String ? pName.GetString()! : null;
                    if (!string.IsNullOrWhiteSpace(id) && name != null)
                        guildRoles.Add((id, name));
                }
            }
        }
        catch
        {
            // Ignore; role-matching fallback will simply not work if this fails
        }

        // Always try to find the "Commish" role in the guild so it can be added to every game channel.
        var commishRole = guildRoles.FirstOrDefault(r => string.Equals(r.Name, "Commish", StringComparison.OrdinalIgnoreCase));
        string? commishRoleId = !string.IsNullOrWhiteSpace(commishRole.Id) ? commishRole.Id : null;

        string? GetDiscordRoleIdForTeam(long teamId)
        {
            // 1) Check explicit mapping in Data/teams.json -> "discordRoleId"
            if (teamsJson != null)
            {
                var key = teamId.ToString();
                if (teamsJson.TryGetValue(key, out var el))
                {
                    if (el.TryGetProperty("discordRoleId", out var p) && p.ValueKind == JsonValueKind.String)
                        return p.GetString();
                    if (el.TryGetProperty("discordRoleId", out var pNum) && pNum.ValueKind == JsonValueKind.Number)
                        return pNum.GetRawText();
                }
            }

            // 2) Try to match a guild role by team display name / abbr
            var teamName = TeamLookup.GetTeamName(teamId) ?? string.Empty;
            string? abbr = null;
            if (teamsJson != null && teamsJson.TryGetValue(teamId.ToString(), out var teamEl))
            {
                if (teamEl.TryGetProperty("abbrName", out var pAbbr) && pAbbr.ValueKind == JsonValueKind.String)
                    abbr = pAbbr.GetString();
                if (abbr == null && teamEl.TryGetProperty("displayName", out var pDisp) && pDisp.ValueKind == JsonValueKind.String)
                    abbr = pDisp.GetString();
            }

            // Case-insensitive exact or contains match
            var match = guildRoles.FirstOrDefault(r =>
                !string.IsNullOrEmpty(r.Name) &&
                (string.Equals(r.Name, teamName, StringComparison.OrdinalIgnoreCase)
                 || (!string.IsNullOrEmpty(abbr) && string.Equals(r.Name, abbr, StringComparison.OrdinalIgnoreCase))
                 || r.Name.IndexOf(teamName, StringComparison.OrdinalIgnoreCase) >= 0));

            return match.Id;
        }

        var created = new List<object>();

        foreach (var g in gamesToCreate)
        {
            var away = TeamLookup.GetTeamName(g.AwayTeamId) ?? $"team-{g.AwayTeamId}";
            var home = TeamLookup.GetTeamName(g.HomeTeamId) ?? $"team-{g.HomeTeamId}";

            var channelName = MakeGameChannelName(away, home);

            // Try to find role IDs for each team (configured or matched by name)
            var awayRoleId = GetDiscordRoleIdForTeam(g.AwayTeamId);
            var homeRoleId = GetDiscordRoleIdForTeam(g.HomeTeamId);

            // Build permission overwrites: include Commish always (if found) plus any team roles.
            var permissionOverwrites = new List<Dictionary<string, object>>();
            var foundRoleIds = new List<string>();
            if (!string.IsNullOrWhiteSpace(awayRoleId)) foundRoleIds.Add(awayRoleId);
            if (!string.IsNullOrWhiteSpace(homeRoleId) && homeRoleId != awayRoleId) foundRoleIds.Add(homeRoleId);

            // Ensure Commish is included in every channel if the role exists in the guild.
            if (!string.IsNullOrWhiteSpace(commishRoleId) && !foundRoleIds.Contains(commishRoleId))
                foundRoleIds.Add(commishRoleId);

            if (foundRoleIds.Any())
            {
                // VIEW_CHANNEL bit = 1024
                // Deny VIEW_CHANNEL to @everyone (role id == guild id)
                permissionOverwrites.Add(new Dictionary<string, object>
                {
                    ["id"] = guildId,
                    ["type"] = 0, // role
                    ["allow"] = "0",
                    ["deny"] = "1024"
                });

                foreach (var rid in foundRoleIds.Distinct())
                {
                    permissionOverwrites.Add(new Dictionary<string, object>
                    {
                        ["id"] = rid,
                        ["type"] = 0,
                        ["allow"] = "1024",
                        ["deny"] = "0"
                    });
                }
            }

            var payload = new Dictionary<string, object>
            {
                ["name"] = channelName,
                ["type"] = 0 // GUILD_TEXT
            };
            if (!string.IsNullOrWhiteSpace(parentId)) payload["parent_id"] = parentId;
            if (permissionOverwrites.Any()) payload["permission_overwrites"] = permissionOverwrites;

            var json = JsonSerializer.Serialize(payload);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");

            var url = $"https://discord.com/api/v10/guilds/{guildId}/channels";
            var res = await client.PostAsync(url, content);
            var body = await res.Content.ReadAsStringAsync();

            if (res.IsSuccessStatusCode)
            {
                created.Add(new { channel = channelName, response = JsonDocument.Parse(body).RootElement });
            }
            else
            {
                // include Discord's error for debugging
                created.Add(new { channel = channelName, status = (int)res.StatusCode, error = body });
            }

            // small delay to reduce chance of hitting rate limits
            await Task.Delay(350);
        }

        return Ok(new { requested = gamesToCreate.Count, results = created });
    }

    // DELETE endpoint: remove all game channels for a given week.
    // Usage: DELETE /api/league/discord/delete-channels-for-week?guildId=GUILD_ID&week=16
    [HttpDelete("discord/delete-channels-for-week")]
    public async Task<IActionResult> DeleteChannelsForWeek([FromQuery] string? guildId, [FromQuery] int? week)
    {
        if (string.IsNullOrWhiteSpace(guildId))
            return BadRequest("Query parameter 'guildId' is required.");
        if (!week.HasValue || week.Value < 1)
            return BadRequest("Query parameter 'week' is required and must be 1 or greater.");

        var botToken = Environment.GetEnvironmentVariable("DISCORD_BOT_TOKEN");
        if (string.IsNullOrWhiteSpace(botToken))
            return StatusCode(500, "Discord bot token not configured. Set DISCORD_BOT_TOKEN environment variable.");

        var scheduleRoot = _madden.ReadJson<ScheduleRoot>("Data/schedules.json");
        if (scheduleRoot == null) return NotFound("schedules.json not found or invalid.");

        var allGames = scheduleRoot.Reg.SelectMany(d => d.Values).ToList();
        var weekIndex = week.Value - 1;
        var weekGames = allGames.Where(g => g.WeekIndex == weekIndex).ToList();
        if (!weekGames.Any())
            return NotFound($"No games found for week {week.Value}.");

        // Build set of expected channel names for the week
        var expectedNames = weekGames.Select(g =>
        {
            var away = TeamLookup.GetTeamName(g.AwayTeamId) ?? $"team-{g.AwayTeamId}";
            var home = TeamLookup.GetTeamName(g.HomeTeamId) ?? $"team-{g.HomeTeamId}";
            return MakeGameChannelName(away, home);
        }).ToHashSet(StringComparer.OrdinalIgnoreCase);

        using var client = new HttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bot", botToken);

        // Get guild channels
        var channelsUrl = $"https://discord.com/api/v10/guilds/{guildId}/channels";
        var channelsRes = await client.GetAsync(channelsUrl);
        if (!channelsRes.IsSuccessStatusCode)
        {
            var body = await channelsRes.Content.ReadAsStringAsync();
            return StatusCode((int)channelsRes.StatusCode, new { error = "Failed to fetch guild channels", details = body });
        }

        using var channelsDoc = JsonDocument.Parse(await channelsRes.Content.ReadAsStringAsync());
        var deleted = new List<object>();
        int foundMatches = 0;

        foreach (var ch in channelsDoc.RootElement.EnumerateArray())
        {
            var id = ch.TryGetProperty("id", out var pId) && pId.ValueKind == JsonValueKind.String ? pId.GetString() : null;
            var name = ch.TryGetProperty("name", out var pName) && pName.ValueKind == JsonValueKind.String ? pName.GetString() : null;
            var type = ch.TryGetProperty("type", out var pType) && pType.ValueKind == JsonValueKind.Number ? pType.GetInt32() : -1;

            // Only consider text channels (type 0)
            if (type != 0 || string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
                continue;

            if (expectedNames.Contains(name))
            {
                foundMatches++;
                // Attempt to delete channel
                try
                {
                    var delRes = await client.DeleteAsync($"https://discord.com/api/v10/channels/{id}");
                    var delBody = await delRes.Content.ReadAsStringAsync();
                    if (delRes.IsSuccessStatusCode)
                    {
                        deleted.Add(new { id, name, status = "deleted" });
                    }
                    else
                    {
                        deleted.Add(new { id, name, status = "error", code = (int)delRes.StatusCode, error = delBody });
                    }
                }
                catch (Exception ex)
                {
                    deleted.Add(new { id, name, status = "exception", error = ex.Message });
                }

                // small delay to reduce chance of hitting rate limits
                await Task.Delay(250);
            }
        }

        return Ok(new
        {
            week = week.Value,
            requested = expectedNames.Count,
            found = foundMatches,
            processed = deleted.Count,
            results = deleted
        });
    }

    // Normalizes team names into a Discord friendly channel slug: "Packers-vs-Bengals"
    private static string MakeGameChannelName(string teamA, string teamB)
    {
        string Sanitize(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "team";
            // remove accents, convert to ascii where possible (simple approach)
            s = s.Normalize(System.Text.NormalizationForm.FormD);
            s = Regex.Replace(s, @"\p{M}", ""); // strip diacritics
            // keep letters and numbers and spaces, replace all others with hyphen
            s = Regex.Replace(s, @"[^A-Za-z0-9\s-]", "");
            s = s.Trim();
            s = Regex.Replace(s, @"\s+", "-"); // spaces -> hyphen
            s = Regex.Replace(s, "-+", "-"); // collapse hyphens
            return s.ToLowerInvariant();
        }

        var a = Sanitize(teamA);
        var b = Sanitize(teamB);
        return $"{a}-vs-{b}";
    }

    public class ChannelCreateRequest
    {
        public string GuildId { get; set; } = "";
        public string Name { get; set; } = "";
        public int Type { get; set; } = 0;
        public string? Topic { get; set; }
        public string? ParentId { get; set; }
    }

    [HttpPost("player/post-to-channel")]
    public async Task<IActionResult> PostPlayerToChannel([FromQuery] string? team, [FromQuery] string? player, [FromQuery] string? channelId)
    {
        if (string.IsNullOrWhiteSpace(team))
            return BadRequest("Query parameter 'team' is required.");
        if (string.IsNullOrWhiteSpace(player))
            return BadRequest("Query parameter 'player' is required.");
        if (string.IsNullOrWhiteSpace(channelId))
            return BadRequest("Query parameter 'channelId' is required.");

        var botToken = Environment.GetEnvironmentVariable("DISCORD_BOT_TOKEN");
        if (string.IsNullOrWhiteSpace(botToken))
            return StatusCode(500, "Discord bot token not configured. Set DISCORD_BOT_TOKEN environment variable.");

        // Candidate roster file locations (adjust if your files are elsewhere)
        var candidates = new[]
        {
            Path.Combine("Data","roster.json"),
            Path.Combine("Data","teams.json"),
            Path.Combine("Data","roster", $"{team}.json"),
            Path.Combine("Data","roster", $"{team.ToLowerInvariant()}.json"),
            Path.Combine(AppContext.BaseDirectory, "Data", "roster.json"),
            Path.Combine(AppContext.BaseDirectory, "Data", "teams.json")
        }.Distinct();

        string? foundPlayerJson = null;
        string? foundTeamContext = null;

        foreach (var path in candidates)
        {
            if (!System.IO.File.Exists(path)) continue;

            try
            {
                using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(path));
                var root = doc.RootElement;

                if (root.ValueKind == JsonValueKind.Object)
                {
                    var teamProp = root.EnumerateObject().FirstOrDefault(p => string.Equals(p.Name, team, StringComparison.OrdinalIgnoreCase));
                    if (teamProp.Value.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var candidatePlayer in teamProp.Value.EnumerateArray())
                        {
                            if (PlayerMatches(candidatePlayer, player))
                            {
                                foundPlayerJson = candidatePlayer.GetRawText();
                                foundTeamContext = teamProp.Name;
                                break;
                            }
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(foundPlayerJson)) break;

                    foreach (var prop in root.EnumerateObject())
                    {
                        if (prop.Value.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var candidatePlayer in prop.Value.EnumerateArray())
                            {
                                if (PlayerMatches(candidatePlayer, player))
                                {
                                    if (PlayerMatchesTeam(candidatePlayer, team))
                                    {
                                        foundPlayerJson = candidatePlayer.GetRawText();
                                        foundTeamContext = prop.Name;
                                        break;
                                    }
                                    // accept by container if no explicit team inside player
                                    foundPlayerJson = candidatePlayer.GetRawText();
                                    foundTeamContext = prop.Name;
                                    break;
                                }
                            }
                        }
                        if (!string.IsNullOrWhiteSpace(foundPlayerJson)) break;
                    }
                }
                else if (root.ValueKind == JsonValueKind.Array)
                {
                    foreach (var candidatePlayer in root.EnumerateArray())
                    {
                        if (PlayerMatches(candidatePlayer, player) && PlayerMatchesTeam(candidatePlayer, team))
                        {
                            foundPlayerJson = candidatePlayer.GetRawText();
                            foundTeamContext = team;
                            break;
                        }
                    }

                    if (string.IsNullOrWhiteSpace(foundPlayerJson))
                    {
                        foreach (var candidatePlayer in root.EnumerateArray())
                        {
                            if (PlayerMatches(candidatePlayer, player))
                            {
                                foundPlayerJson = candidatePlayer.GetRawText();
                                break;
                            }
                        }
                    }
                }
            }
            catch
            {
                // ignore parse errors for this candidate and continue
            }

            if (!string.IsNullOrWhiteSpace(foundPlayerJson)) break;
        }

        if (string.IsNullOrWhiteSpace(foundPlayerJson))
            return NotFound($"Player '{player}' for team '{team}' was not found in roster files.");

        using var playerDoc = JsonDocument.Parse(foundPlayerJson);
        var playerEl = playerDoc.RootElement;

        // Player Name
        string? displayName = null;
        if (playerEl.TryGetProperty("displayName", out var pDisp) && pDisp.ValueKind == JsonValueKind.String)
            displayName = pDisp.GetString();
        else if (playerEl.TryGetProperty("name", out var pName) && pName.ValueKind == JsonValueKind.String)
            displayName = pName.GetString();
        else
        {
            var first = playerEl.TryGetProperty("firstName", out var pf) && pf.ValueKind == JsonValueKind.String ? pf.GetString() : null;
            var last = playerEl.TryGetProperty("lastName", out var pl) && pl.ValueKind == JsonValueKind.String ? pl.GetString() : null;
            displayName = string.Join(" ", new[] { first, last }.Where(s => !string.IsNullOrWhiteSpace(s)));
        }

        // Team
        string? teamName = foundTeamContext;
        if (string.IsNullOrWhiteSpace(teamName))
        {
            if (playerEl.TryGetProperty("team", out var pt) && pt.ValueKind == JsonValueKind.String) teamName = pt.GetString();
            else if (playerEl.TryGetProperty("teamName", out var ptn) && ptn.ValueKind == JsonValueKind.String) teamName = ptn.GetString();
        }

        // Age
        string? ageText = null;
        if (playerEl.TryGetProperty("age", out var pAge))
        {
            ageText = pAge.ValueKind == JsonValueKind.Number ? pAge.GetRawText() : (pAge.ValueKind == JsonValueKind.String ? pAge.GetString() : null);
        }
        else if (playerEl.TryGetProperty("birthDate", out var pBd) || playerEl.TryGetProperty("dob", out pBd))
        {
            if (pBd.ValueKind == JsonValueKind.String && DateTime.TryParse(pBd.GetString(), out var dob))
            {
                var today = DateTime.UtcNow;
                var years = today.Year - dob.Year;
                if (dob > today.AddYears(-years)) years--;
                ageText = years.ToString();
            }
        }

        // Position
        string? position = null;
        if (playerEl.TryGetProperty("position", out var pPos) && pPos.ValueKind == JsonValueKind.String) position = pPos.GetString();
        else if (playerEl.TryGetProperty("pos", out var pPos2) && pPos2.ValueKind == JsonValueKind.String) position = pPos2.GetString();
        else if (playerEl.TryGetProperty("primaryPosition", out var pPos3) && pPos3.ValueKind == JsonValueKind.String) position = pPos3.GetString();

        // Whitelist exactly as provided by user (we will select top 9 highest values from this list)
        var whitelist = new[]
        {
            "accelRating","agilityRating","awareRating","bCVRating","blockShedRating","breakSackRating","breakTackleRating",
            "cITRating","carryRating","catchRating","changeOfDirectionRating","finesseMovesRating","hitPowerRating","impactBlockRating",
            "jukeMoveRating","jumpRating","kickAccRating","kickPowerRating","kickRetRating","leadBlockRating","manCoverRating",
            "passBlockFinesseRating","passBlockPowerRating","passBlockRating","powerMovesRating","pursuitRating","pressRating",
            "releaseRating","routeRunDeepRating","routeRunMedRating","routeRunShortRating","runBlockFinesseRating","runBlockPowerRating",
            "runBlockRating","specCatchRating","spinMoveRating","stiffArmRating","stripBallTrait","strengthRating","tackleRating",
            "throwAccDeepRating","throwAccRating","throwAccMidRating","throwAccShortRating","throwAwayTrait","throwOnRunRating",
            "throwPowerRating","throwUnderPressureRating","truckRating","zoneCoverRating"
        };
        var whitelistSet = new HashSet<string>(whitelist, StringComparer.OrdinalIgnoreCase);

        // Financial blacklist (redundant given whitelist, but kept for safety)
        var financialKeywords = new[] {
            "salary","cap","capavailable","caphit","contract","signing","bonus","guarantee","guaranteed","pay","aav","avv"
        };
        bool IsFinancialKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;
            var lower = key.Replace("_", "").ToLowerInvariant();
            return financialKeywords.Any(k => lower.Contains(k));
        }

        // Helper to parse numeric rating values robustly
        static bool TryGetIntFromJsonElement(JsonElement el, out int val)
        {
            val = 0;
            if (el.ValueKind == JsonValueKind.Number)
            {
                if (el.TryGetInt32(out var i)) { val = i; return true; }
                if (el.TryGetDouble(out var d)) { val = (int)Math.Round(d); return true; }
            }
            else if (el.ValueKind == JsonValueKind.String)
            {
                var s = el.GetString();
                if (!string.IsNullOrWhiteSpace(s) && int.TryParse(s, out var i2)) { val = i2; return true; }
                if (!string.IsNullOrWhiteSpace(s) && double.TryParse(s, out var d2)) { val = (int)Math.Round(d2); return true; }
            }
            return false;
        }

        // Collect ratings from whitelist only
        var foundRatings = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int? speedValue = null;
        string speedKeyPretty = "Speed";

        void AddRatingIfWhitelisted(string rawName, JsonElement valueEl)
        {
            if (!whitelistSet.Contains(rawName) && !rawName.Equals("speed", StringComparison.OrdinalIgnoreCase) && !rawName.Equals("spd", StringComparison.OrdinalIgnoreCase)) return;
            if (IsFinancialKey(rawName) && !rawName.Equals("speed", StringComparison.OrdinalIgnoreCase)) return;
            if (TryGetIntFromJsonElement(valueEl, out var v))
            {
                var pretty = ToPrettyKey(rawName);
                // capture speed if this key represents it
                var lower = rawName.ToLowerInvariant();
                if (lower == "speed" || lower == "spd" || lower.Contains("speed") || lower == "accel" || lower == "accelrating")
                {
                    speedValue = speedValue ?? v;
                    speedKeyPretty = ToPrettyKey(rawName);
                }

                if (!rawName.Equals("speed", StringComparison.OrdinalIgnoreCase) && !string.Equals(rawName, "spd", StringComparison.OrdinalIgnoreCase))
                    foundRatings[pretty] = v;
            }
        }

        // Inspect teamRatings first
        if (playerEl.TryGetProperty("teamRatings", out var tr))
        {
            if (tr.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in tr.EnumerateObject())
                    AddRatingIfWhitelisted(prop.Name, prop.Value);
            }
            else if (tr.ValueKind == JsonValueKind.Array)
            {
                int idx = 0;
                foreach (var item in tr.EnumerateArray())
                {
                    if (TryGetIntFromJsonElement(item, out var v))
                        foundRatings[$"Rating{++idx}"] = v;
                }
            }
        }

        // Inspect top-level properties for whitelist matches
        foreach (var prop in playerEl.EnumerateObject())
        {
            var name = prop.Name;
            if (string.Equals(name, "playerBestOvr", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(name, "displayName", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(name, "name", StringComparison.OrdinalIgnoreCase)) continue;

            AddRatingIfWhitelisted(name, prop.Value);
        }

        // Ensure speed isn't duplicated in generic list (we handled it separately)
        if (speedValue.HasValue)
        {
            var keysToRemove = foundRatings.Keys.Where(k => string.Equals(k, speedKeyPretty, StringComparison.OrdinalIgnoreCase) || k.Equals("Spd", StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var k in keysToRemove) foundRatings.Remove(k);
        }

        // Select top 9 ratings by numeric value (highest first)
        var top9 = foundRatings
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Take(9)
            .ToList();

        // Build description
        var descLines = new List<string> { $"Team: {teamName ?? team}" };
        if (!string.IsNullOrWhiteSpace(ageText)) descLines.Add($"Age: {ageText}");
        if (!string.IsNullOrWhiteSpace(position)) descLines.Add($"Position: {position}");

        if (speedValue.HasValue || top9.Any())
        {
            descLines.Add("");
            descLines.Add("Ratings:");
            if (speedValue.HasValue)
                descLines.Add($"{(string.IsNullOrWhiteSpace(speedKeyPretty) ? "Speed" : speedKeyPretty)}: {speedValue.Value}");

            foreach (var r in top9)
                descLines.Add($"{r.Key}: {r.Value}");
        }

        var description = string.Join("\n", descLines);

        string ovrVal = "";
        if (playerEl.TryGetProperty("playerBestOvr", out var pOvr))
            ovrVal = pOvr.ValueKind == JsonValueKind.Number ? pOvr.GetRawText() : (pOvr.ValueKind == JsonValueKind.String ? pOvr.GetString() ?? "" : "");

        // Enforce Discord embed size limits:
        var title = $"{displayName ?? player} ({ovrVal}ovr)";
        const int TitleLimit = 256;
        const int DescriptionLimit = 4096;
        const int TotalEmbedLimit = 6000;

        if (title.Length > TitleLimit) title = title.Substring(0, TitleLimit - 3) + "...";

        var allowableDesc = Math.Min(DescriptionLimit, TotalEmbedLimit - title.Length);
        if (allowableDesc < 0) allowableDesc = 0;

        var truncated = false;
        if (description.Length > allowableDesc)
        {
            var take = Math.Max(0, allowableDesc - 14);
            description = description.Substring(0, take) + "\n... (truncated)";
            truncated = true;
        }

        var embedPayload = new Dictionary<string, object?>
        {
            ["title"] = title,
            ["description"] = description,
            ["color"] = 0x00FF7F
        };

        var messagePayload = new Dictionary<string, object?>
        {
            ["content"] = "",
            ["embeds"] = new[] { embedPayload }
        };

        using var client = new HttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bot", botToken);

        var url = $"https://discord.com/api/v10/channels/{channelId}/messages";
        var json = JsonSerializer.Serialize(messagePayload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        var res = await client.PostAsync(url, content);
        var resBody = await res.Content.ReadAsStringAsync();

        if (!res.IsSuccessStatusCode)
            return StatusCode((int)res.StatusCode, new { error = "Failed to post message", status = (int)res.StatusCode, details = resBody });

        return Ok(new
        {
            postedTo = channelId,
            truncated,
            player = JsonDocument.Parse(foundPlayerJson).RootElement
        });

        // Local helper functions
        static bool PlayerMatches(JsonElement candidatePlayer, string playerName)
        {
            if (candidatePlayer.ValueKind != JsonValueKind.Object) return false;
            if (candidatePlayer.TryGetProperty("displayName", out var pDisp) && pDisp.ValueKind == JsonValueKind.String &&
                string.Equals(pDisp.GetString(), playerName, StringComparison.OrdinalIgnoreCase))
                return true;
            if (candidatePlayer.TryGetProperty("name", out var pName) && pName.ValueKind == JsonValueKind.String &&
                string.Equals(pName.GetString(), playerName, StringComparison.OrdinalIgnoreCase))
                return true;

            string first = candidatePlayer.TryGetProperty("firstName", out var pf) && pf.ValueKind == JsonValueKind.String ? pf.GetString()! : "";
            string last = candidatePlayer.TryGetProperty("lastName", out var pl) && pl.ValueKind == JsonValueKind.String ? pl.GetString()! : "";
            var full = (first + " " + last).Trim();
            if (!string.IsNullOrEmpty(full) && string.Equals(full, playerName, StringComparison.OrdinalIgnoreCase))
                return true;

            if (!string.IsNullOrEmpty(playerName))
            {
                if (candidatePlayer.TryGetProperty("displayName", out var pDisp2) && pDisp2.ValueKind == JsonValueKind.String &&
                    pDisp2.GetString()!.IndexOf(playerName, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (candidatePlayer.TryGetProperty("name", out var pName2) && pName2.ValueKind == JsonValueKind.String &&
                    pName2.GetString()!.IndexOf(playerName, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }

            return false;
        }

        static bool PlayerMatchesTeam(JsonElement candidatePlayer, string teamName)
        {
            if (candidatePlayer.TryGetProperty("team", out var t) && t.ValueKind == JsonValueKind.String)
            {
                return string.Equals(t.GetString(), teamName, StringComparison.OrdinalIgnoreCase)
                       || t.GetString()!.IndexOf(teamName, StringComparison.OrdinalIgnoreCase) >= 0;
            }
            if (candidatePlayer.TryGetProperty("teamName", out var tn) && tn.ValueKind == JsonValueKind.String)
            {
                return string.Equals(tn.GetString(), teamName, StringComparison.OrdinalIgnoreCase)
                       || tn.GetString()!.IndexOf(teamName, StringComparison.OrdinalIgnoreCase) >= 0;
            }
            return false;
        }

        static string ToPrettyKey(string key)
        {
            key = key.Replace("_", " ");
            var parts = Regex.Matches(key, @"([A-Z]?[a-z]+|[0-9]+)").Select(m => m.Value).ToArray();
            if (parts.Length == 0) parts = new[] { key };
            return string.Join(" ", parts.Select(p => char.ToUpperInvariant(p[0]) + p.Substring(1)));
        }
    }
}