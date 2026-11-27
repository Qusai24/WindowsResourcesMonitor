using System.Globalization;
using System.Net;
using System.Text;
using WindowsResourceMonitor.Models;

namespace WindowsResourceMonitor.Services;

/// <summary>Provider-neutral text formatting for alerts and a few shared display helpers.</summary>
public static class AlertFormatter
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Title(AlertEvent a) =>
        a.IsTest ? $"[TEST] {a.Title} on {a.Hostname}" : $"{a.Title} on {a.Hostname}";

    public static string FormatTimestamp(DateTimeOffset t) =>
        t.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", Inv);

    public static string FormatValue(double value, string? unit) =>
        unit is null ? value.ToString("0.#", Inv) : $"{value.ToString("0.#", Inv)} {unit}";

    public static string Bytes(long bytes)
    {
        const double gb = 1024.0 * 1024 * 1024;
        return bytes >= gb
            ? $"{(bytes / gb).ToString("0.0", Inv)} GB"
            : $"{(bytes / 1048576.0).ToString("0", Inv)} MB";
    }

    public static string Duration(TimeSpan t) => $"{(int)t.TotalDays}d {t.Hours}h {t.Minutes}m";

    /// <summary>HTTP header values must be printable ASCII; replace anything else.</summary>
    public static string ToHeaderSafe(string value)
    {
        var chars = value.Select(c => c is >= ' ' and <= '~' ? c : '?').ToArray();
        return new string(chars);
    }

    public static string ToPlainText(AlertEvent a)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Title(a));
        sb.AppendLine($"Severity: {a.Severity}");
        sb.AppendLine($"Alert type: {a.Type}");
        sb.AppendLine($"Host: {a.Hostname}");
        sb.AppendLine($"Time: {FormatTimestamp(a.Timestamp)}");
        sb.AppendLine();
        sb.AppendLine(a.Message);
        sb.AppendLine();

        if (a.CurrentValue is { } current) sb.AppendLine($"Current value: {FormatValue(current, a.Unit)}");
        if (a.Threshold is { } threshold) sb.AppendLine($"Threshold: {FormatValue(threshold, a.Unit)}");
        if (!string.IsNullOrEmpty(a.DriverName)) sb.AppendLine($"Driver: {a.DriverName}");

        if (a.Context.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Context:");
            foreach (var (key, value) in a.Context)
                sb.AppendLine($"  {key}: {value}");
        }

        if (!string.IsNullOrEmpty(a.DashboardUrl))
        {
            sb.AppendLine();
            sb.AppendLine($"Dashboard (on the monitored host): {a.DashboardUrl}");
        }

        return sb.ToString().TrimEnd();
    }

    public static string ToHtml(AlertEvent a)
    {
        var color = a.Severity switch
        {
            AlertSeverity.Critical => "#dc2626",
            AlertSeverity.Warning => "#d97706",
            _ => "#2563eb"
        };

        var sb = new StringBuilder();
        static string E(string s) => WebUtility.HtmlEncode(s);

        void Row(string key, string value) => sb.Append(
            "<tr><td style=\"background:#f3f4f6;border:1px solid #e5e7eb;padding:6px 10px\"><b>" + E(key) +
            "</b></td><td style=\"border:1px solid #e5e7eb;padding:6px 10px\">" + E(value) + "</td></tr>");

        sb.Append("<html><body style=\"font-family:Segoe UI,Arial,sans-serif;color:#1f2937\">");
        sb.Append("<h2 style=\"color:").Append(color).Append("\">").Append(E(Title(a))).Append("</h2>");
        sb.Append("<p>").Append(E(a.Message)).Append("</p>");
        sb.Append("<table style=\"border-collapse:collapse;border:1px solid #e5e7eb\">");

        Row("Severity", a.Severity.ToString());
        Row("Alert type", a.Type.ToString());
        Row("Host", a.Hostname);
        Row("Time", FormatTimestamp(a.Timestamp));
        if (a.CurrentValue is { } current) Row("Current value", FormatValue(current, a.Unit));
        if (a.Threshold is { } threshold) Row("Threshold", FormatValue(threshold, a.Unit));
        if (!string.IsNullOrEmpty(a.DriverName)) Row("Driver", a.DriverName);
        foreach (var (key, value) in a.Context) Row(key, value);

        sb.Append("</table>");
        if (!string.IsNullOrEmpty(a.DashboardUrl))
            sb.Append("<p style=\"color:#6b7280\">Dashboard (on the monitored host): ").Append(E(a.DashboardUrl)).Append("</p>");
        sb.Append("</body></html>");

        return sb.ToString();
    }
}
