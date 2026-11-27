namespace WindowsResourceMonitor.Configuration;

public sealed class DiscordOptions
{
    public const string SectionName = "Discord";

    public bool Enabled { get; set; }

    /// <summary>The webhook URL is a secret. Prefer an environment variable (Discord__WebhookUrl).</summary>
    public string WebhookUrl { get; set; } = string.Empty;
}
