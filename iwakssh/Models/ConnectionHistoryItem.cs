namespace iwakssh.Models;

public sealed class ConnectionHistoryItem
{
    public string ProfileName { get; set; } = string.Empty;
    public string Endpoint { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string Status { get; set; } = "Connected";
    public string Note { get; set; } = string.Empty;

    public string TimeDisplay => Timestamp.ToString("dd MMM yyyy HH:mm:ss");
}

