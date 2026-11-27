using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using WindowsResourceMonitor.Configuration;
using WindowsResourceMonitor.Models;

namespace WindowsResourceMonitor.Services;

public sealed class EmailNotificationProvider(IOptionsMonitor<EmailOptions> options) : INotificationProvider
{
    private const int SmtpTimeoutMilliseconds = 20_000;

    public string Name => "Email";
    public bool IsEnabled => options.CurrentValue.Enabled;

    public async Task SendAsync(AlertEvent alert, CancellationToken ct)
    {
        var o = options.CurrentValue;
        using var message = BuildMessage(o, alert);

        var socketOptions = o.UseSslOnConnect ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;

        try
        {
            await Retry.ExecuteAsync(async t =>
            {
                // SmtpClient is not thread-safe and is cheap relative to the alert rate: use one per delivery.
                using var client = new SmtpClient { Timeout = SmtpTimeoutMilliseconds };

                await client.ConnectAsync(o.Host, o.Port, socketOptions, t).ConfigureAwait(false);

                if (!string.IsNullOrEmpty(o.Username))
                    await client.AuthenticateAsync(o.Username, o.Password, t).ConfigureAwait(false);

                await client.SendAsync(message, t).ConfigureAwait(false);
                await client.DisconnectAsync(true, t).ConfigureAwait(false);
            }, Retry.IsTransientSmtp, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (MailKit.Security.AuthenticationException)
        {
            throw new NotificationException(
                "SMTP authentication failed. For Gmail use an App Password (2-Step Verification required).");
        }
        catch (SmtpCommandException ex)
        {
            throw new NotificationException($"SMTP server rejected the request ({ex.StatusCode}).");
        }
        catch (SslHandshakeException)
        {
            throw new NotificationException("TLS handshake with the SMTP server failed.");
        }
        catch (Exception ex)
        {
            // Type name only: never forward exception text that might contain connection details.
            throw new NotificationException($"SMTP delivery failed ({ex.GetType().Name}).");
        }
    }

    private static MimeMessage BuildMessage(EmailOptions o, AlertEvent alert)
    {
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(o.From));
        foreach (var recipient in o.Recipients)
            message.To.Add(MailboxAddress.Parse(recipient));

        var subject = $"[{alert.Severity.ToString().ToUpperInvariant()}] {AlertFormatter.Title(alert)}";
        message.Subject = subject.Replace('\r', ' ').Replace('\n', ' ');
        message.Priority = alert.Severity == AlertSeverity.Critical ? MessagePriority.Urgent : MessagePriority.Normal;

        var body = new BodyBuilder
        {
            TextBody = AlertFormatter.ToPlainText(alert),
            HtmlBody = AlertFormatter.ToHtml(alert)
        };
        message.Body = body.ToMessageBody();
        return message;
    }
}
