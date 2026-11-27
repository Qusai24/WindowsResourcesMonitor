using System.Net;
using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;

namespace WindowsResourceMonitor.Services;

internal static class Retry
{
    public static async Task ExecuteAsync(
        Func<CancellationToken, Task> action,
        Func<Exception, bool> isTransient,
        CancellationToken ct,
        int maxAttempts = 3,
        TimeSpan? initialDelay = null)
    {
        var delay = initialDelay ?? TimeSpan.FromSeconds(1);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await action(ct).ConfigureAwait(false);
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts && !ct.IsCancellationRequested && isTransient(ex))
            {
                await Task.Delay(delay, ct).ConfigureAwait(false);
                delay *= 2;
            }
        }
    }

    public static bool IsTransientHttp(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: null } => true,
        HttpRequestException h => h.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
                                  || (int)h.StatusCode!.Value >= 500,
        TaskCanceledException => true, // HttpClient timeout (caller cancellation is filtered out by the retry loop)
        _ => false
    };

    public static bool IsTransientSmtp(Exception ex) => ex switch
    {
        SmtpCommandException c => (int)c.StatusCode is >= 400 and < 500,
        SmtpProtocolException => true,
        ServiceNotConnectedException => true,
        IOException => true,
        SocketException => true,
        TimeoutException => true,
        _ => false
    };
}
