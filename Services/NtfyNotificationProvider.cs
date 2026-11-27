using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Options;
using WindowsResourceMonitor.Configuration;
using WindowsResourceMonitor.Models;

namespace WindowsResourceMonitor.Services;

public sealed class NtfyNotificationProvider(IHttpClientFactory httpClientFactory, IOptions<NtfyOptions> options)
    : INotificationProvider
{
    public const string HttpClientName = "ntfy";

    public string Name => "ntfy";
    public bool IsEnabled => options.Value.Enabled;

    public async Task SendAsync(AlertEvent alert, CancellationToken ct)
    {
        var o = options.Value;
        var url = $"{o.BaseUrl.TrimEnd('/')}/{Uri.EscapeDataString(o.Topic)}";
        var body = AlertFormatter.ToPlainText(alert);

        var (priority, tags) = alert.Severity switch
        {
            AlertSeverity.Critical => ("urgent", "rotating_light"),
            AlertSeverity.Warning => ("high", "warning"),
            _ => ("default", "white_check_mark")
        };

        var client = httpClientFactory.CreateClient(HttpClientName);

        try
        {
            await Retry.ExecuteAsync(async t =>
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(body, Encoding.UTF8, "text/plain")
                };
                request.Headers.TryAddWithoutValidation("Title", AlertFormatter.ToHeaderSafe(AlertFormatter.Title(alert)));
                request.Headers.TryAddWithoutValidation("Priority", priority);
                request.Headers.TryAddWithoutValidation("Tags", tags);

                if (!string.IsNullOrWhiteSpace(o.Token))
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.Token);

                using var response = await client.SendAsync(request, t).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
            }, Retry.IsTransientHttp, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            throw new NotificationException($"ntfy request failed (HTTP {(int?)ex.StatusCode ?? 0}).");
        }
        catch (TaskCanceledException)
        {
            throw new NotificationException("ntfy request timed out.");
        }
    }
}
