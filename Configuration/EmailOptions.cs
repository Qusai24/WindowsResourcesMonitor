namespace WindowsResourceMonitor.Configuration;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public bool Enabled { get; set; }
    public string Host { get; set; } = "smtp.gmail.com";
    public int Port { get; set; } = 587;

    /// <summary>Explicit STARTTLS (port 587). The connection is refused if TLS cannot be negotiated.</summary>
    public bool UseStartTls { get; set; } = true;

    /// <summary>Implicit TLS from the first byte (port 465). Takes precedence over UseStartTls.</summary>
    public bool UseSslOnConnect { get; set; }

    public string Username { get; set; } = string.Empty;

    /// <summary>Gmail App Password. Prefer an environment variable (Email__Password).</summary>
    public string Password { get; set; } = string.Empty;

    public string From { get; set; } = string.Empty;
    public string[] Recipients { get; set; } = [];
}
