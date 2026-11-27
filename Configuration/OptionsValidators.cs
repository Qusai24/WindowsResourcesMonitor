using System.Text.RegularExpressions;
using MimeKit;
using Microsoft.Extensions.Options;

namespace WindowsResourceMonitor.Configuration;

public sealed class NtfyOptionsValidator : IValidateOptions<NtfyOptions>
{
    private static readonly Regex TopicPattern = new("^[A-Za-z0-9_-]{1,64}$", RegexOptions.Compiled);

    public ValidateOptionsResult Validate(string? name, NtfyOptions options)
    {
        if (!options.Enabled) return ValidateOptionsResult.Success;

        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Topic))
            failures.Add("Ntfy:Topic is required when Ntfy:Enabled is true.");
        else if (!TopicPattern.IsMatch(options.Topic))
            failures.Add("Ntfy:Topic may only contain letters, digits, '_' and '-' (max 64 characters).");

        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            failures.Add("Ntfy:BaseUrl must be an absolute http(s) URL, e.g. https://ntfy.sh.");

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

public sealed class DiscordOptionsValidator : IValidateOptions<DiscordOptions>
{
    private static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "discord.com", "ptb.discord.com", "canary.discord.com", "discordapp.com"
    };

    public ValidateOptionsResult Validate(string? name, DiscordOptions options)
    {
        if (!options.Enabled) return ValidateOptionsResult.Success;

        if (!Uri.TryCreate(options.WebhookUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !AllowedHosts.Contains(uri.Host) ||
            !uri.AbsolutePath.StartsWith("/api/webhooks/", StringComparison.Ordinal))
        {
            return ValidateOptionsResult.Fail(
                "Discord:WebhookUrl must be an https://discord.com/api/webhooks/... URL when Discord:Enabled is true.");
        }

        return ValidateOptionsResult.Success;
    }
}

public sealed class EmailOptionsValidator : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options)
    {
        if (!options.Enabled) return ValidateOptionsResult.Success;

        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Host))
            failures.Add("Email:Host is required when Email:Enabled is true.");

        if (options.Port is < 1 or > 65535)
            failures.Add("Email:Port must be between 1 and 65535.");

        if (!options.UseStartTls && !options.UseSslOnConnect)
            failures.Add("Email: TLS is mandatory. Set Email:UseStartTls (port 587) or Email:UseSslOnConnect (port 465) to true.");

        if (!string.IsNullOrEmpty(options.Username) && string.IsNullOrEmpty(options.Password))
            failures.Add("Email:Password is required when Email:Username is set (use a Gmail App Password).");

        if (!MailboxAddress.TryParse(options.From, out _))
            failures.Add("Email:From must be a valid email address.");

        if (options.Recipients is null || options.Recipients.Length == 0)
            failures.Add("Email:Recipients must contain at least one address.");
        else
            foreach (var recipient in options.Recipients)
                if (!MailboxAddress.TryParse(recipient, out _))
                    failures.Add($"Email:Recipients contains an invalid address: '{recipient}'.");

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

public sealed class DashboardOptionsValidator : IValidateOptions<DashboardOptions>
{
    public ValidateOptionsResult Validate(string? name, DashboardOptions options)
    {
        if (!Uri.TryCreate(options.Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttp)
            return ValidateOptionsResult.Fail("Dashboard:Url must be an absolute http URL such as http://localhost:5000.");

        if (!uri.IsLoopback && !options.AllowNonLoopback)
            return ValidateOptionsResult.Fail(
                "Dashboard:Url is not a loopback address. Set Dashboard:AllowNonLoopback to true only if you " +
                "understand that the dashboard has no authentication (see README).");

        return ValidateOptionsResult.Success;
    }
}
