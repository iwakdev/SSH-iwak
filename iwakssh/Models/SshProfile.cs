using System.Text.Json.Serialization;

namespace iwakssh.Models;

public enum SshAuthMethod
{
    Password,
    PrivateKey
}

public enum SessionIconKind
{
    LinuxTux,
    ServerStack
}

public enum ConnectionState
{
    Demo,
    Connecting,
    Connected,
    Disconnected,
    Error
}

public sealed class SshProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Linux Server";
    public string Host { get; set; } = "192.168.1.10";
    public int Port { get; set; } = 22;
    public string Username { get; set; } = "root";
    public SshAuthMethod AuthMethod { get; set; } = SshAuthMethod.Password;

    [JsonIgnore]
    public string Password { get; set; } = string.Empty;

    public string EncryptedPassword { get; set; } = string.Empty;

    public string PrivateKeyPath { get; set; } = string.Empty;

    [JsonIgnore]
    public string KeyPassphrase { get; set; } = string.Empty;

    public string EncryptedPassphrase { get; set; } = string.Empty;

    public SessionIconKind IconKind { get; set; } = SessionIconKind.LinuxTux;
    public DateTime? LastConnectedAt { get; set; }

    [JsonIgnore]
    public bool HasSavedCredentials =>
        AuthMethod == SshAuthMethod.PrivateKey
            ? !string.IsNullOrWhiteSpace(PrivateKeyPath)
            : !string.IsNullOrEmpty(Password);

    [JsonIgnore]
    public string EndpointDisplay => $"{Username}@{Host}:{Port}";

    [JsonIgnore]
    public string HostPortDisplay => $"{Host}:{Port}";
}
