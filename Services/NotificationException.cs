namespace WindowsResourceMonitor.Services;

/// <summary>
/// Thrown by notification providers with a curated, secret-free message.
/// Providers deliberately do not chain inner exceptions that could carry URLs or credentials.
/// </summary>
public sealed class NotificationException(string message) : Exception(message);
