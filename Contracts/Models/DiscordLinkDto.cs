using System;

namespace MagitekMonsters.Models;

public sealed class DiscordLinkDto
{
    public string? RequestId { get; set; }
    public string? Code { get; set; }
    public string? DiscordId { get; set; }
    public string? Username { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public bool Linked { get; set; }
}
