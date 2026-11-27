namespace WindowsResourceMonitor.Configuration;

public sealed class DashboardOptions
{
    public const string SectionName = "Dashboard";

    /// <summary>The URL Kestrel listens on. Defaults to localhost only.</summary>
    public string Url { get; set; } = "http://localhost:5000";

    /// <summary>
    /// Safety switch. Must be set to true to listen on anything other than a loopback address.
    /// The dashboard has NO built-in authentication - see README before enabling.
    /// </summary>
    public bool AllowNonLoopback { get; set; }
}
