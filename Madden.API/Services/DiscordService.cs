using Madden.API.Models;

namespace Madden.API.Services;
public class DiscordService 
{
    private readonly HttpClient _http;

    public DiscordService(HttpClient http) 
    {
        _http = http;
    }

    public async Task SendEmbedAsync(string webhookUrl, DiscordEmbed embed) 
    {
        var payload = new { embeds = new[] { embed } };
        await _http.PostAsJsonAsync(webhookUrl, payload);
    }
}
