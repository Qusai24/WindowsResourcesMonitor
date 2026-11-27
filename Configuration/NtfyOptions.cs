namespace WindowsResourceMonitor.Configuration;

public sealed class NtfyOptions
{
    public const string SectionName = "Ntfy";

    public bool Enabled { get; set; }
    public string BaseUrl { get; set; } = "https://ntfy.sh";
    public string Topic { get; set; } = string.Empty;

    /// <summary>Optional access token (sent as a Bearer token). Prefer an environment variable.</summary>
    public string Token { get; set; } = string.Empty;
}
