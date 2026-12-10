using System.IO;
using System.Text;
using iwakssh.Models;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace iwakssh.Services;

/// <summary>
/// Manages an asynchronous SSH.NET connection and interactive Linux ShellStream.
/// </summary>
public sealed class SshSessionService : IDisposable
{
    private SshClient? _client;
    private ShellStream? _shell;
    private CancellationTokenSource? _readCts;
    private Task? _readTask;

    public event Action<string, int>? OutputReceived;
    public event Action<int>? BytesSent;
    public event Action<string>? Disconnected;

    public bool IsConnected => _client?.IsConnected == true && _shell != null;

    public async Task ConnectAsync(SshProfile profile, CancellationToken ct = default)
    {
        await DisconnectAsync();

        var connectionInfo = BuildConnectionInfo(profile);
        connectionInfo.Timeout = TimeSpan.FromSeconds(15);

        _client = new SshClient(connectionInfo);
        _client.ErrorOccurred += OnClientErrorOccurred;

        await Task.Run(() => _client.Connect(), ct);

        _shell = await Task.Run(
            () => _client.CreateShellStream("xterm-256color", 120, 34, 960, 640, 4096),
            ct);

        _readCts = new CancellationTokenSource();
        _readTask = Task.Run(() => ReadLoopAsync(_shell, _readCts.Token));
    }

    public async Task SendTextAsync(string text, CancellationToken ct = default)
    {
        if (_shell == null || !IsConnected)
            return;

        byte[] payload = Encoding.UTF8.GetBytes(text);
        await _shell.WriteAsync(payload, 0, payload.Length, ct);
        await _shell.FlushAsync(ct);
        BytesSent?.Invoke(payload.Length);
    }

    public async Task SendLineAsync(string command, CancellationToken ct = default)
    {
        await SendTextAsync(command + "\n", ct);
    }

    /// <summary>
    /// Executes a non-interactive Linux command on the connected SSH session (e.g., telemetry or process kill).
    /// </summary>
    public async Task<string> ExecuteCommandTextAsync(string command, CancellationToken ct = default)
    {
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SSH session is not connected.");

        return await Task.Run(() =>
        {
            using var cmd = _client.CreateCommand(command);
            cmd.CommandTimeout = TimeSpan.FromSeconds(8);
            string result = cmd.Execute();
            return string.IsNullOrEmpty(result) ? cmd.Error : result;
        }, ct);
    }

    public async Task DisconnectAsync()
    {
        if (_readCts != null)
        {
            await _readCts.CancelAsync();
            _readCts.Dispose();
            _readCts = null;
        }

        if (_readTask != null)
        {
            try
            {
                await _readTask.WaitAsync(TimeSpan.FromMilliseconds(500));
            }
            catch
            {
                // Ignore read cancellation during teardown.
            }
            _readTask = null;
        }

        _shell?.Dispose();
        _shell = null;

        if (_client != null)
        {
            _client.ErrorOccurred -= OnClientErrorOccurred;
            if (_client.IsConnected)
                _client.Disconnect();
            _client.Dispose();
            _client = null;
        }
    }

    private async Task ReadLoopAsync(ShellStream shell, CancellationToken ct)
    {
        byte[] buffer = new byte[4096];
        var decoder = Encoding.UTF8.GetDecoder();
        char[] charBuffer = new char[4096];

        try
        {
            while (!ct.IsCancellationRequested && _client?.IsConnected == true)
            {
                int read = await shell.ReadAsync(buffer, 0, buffer.Length, ct);
                if (read == 0)
                {
                    Disconnected?.Invoke("Remote host closed the SSH stream.");
                    break;
                }

                int charCount = decoder.GetChars(buffer, 0, read, charBuffer, 0, flush: false);
                if (charCount > 0)
                {
                    OutputReceived?.Invoke(new string(charBuffer, 0, charCount), read);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            Disconnected?.Invoke(ex.Message);
        }
    }

    private void OnClientErrorOccurred(object? sender, ExceptionEventArgs e)
    {
        Disconnected?.Invoke(e.Exception.Message);
    }

    private static ConnectionInfo BuildConnectionInfo(SshProfile profile)
    {
        AuthenticationMethod authMethod = profile.AuthMethod switch
        {
            SshAuthMethod.PrivateKey => CreatePrivateKeyAuth(profile),
            _ => new PasswordAuthenticationMethod(profile.Username, profile.Password)
        };

        return new ConnectionInfo(profile.Host, profile.Port, profile.Username, authMethod);
    }

    private static PrivateKeyAuthenticationMethod CreatePrivateKeyAuth(SshProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.PrivateKeyPath) || !File.Exists(profile.PrivateKeyPath))
        {
            throw new FileNotFoundException("SSH private key file not found.", profile.PrivateKeyPath);
        }

        PrivateKeyFile keyFile = string.IsNullOrEmpty(profile.KeyPassphrase)
            ? new PrivateKeyFile(profile.PrivateKeyPath)
            : new PrivateKeyFile(profile.PrivateKeyPath, profile.KeyPassphrase);

        return new PrivateKeyAuthenticationMethod(profile.Username, keyFile);
    }

    public void Dispose()
    {
        _readCts?.Cancel();
        _readCts?.Dispose();
        _shell?.Dispose();
        if (_client != null)
        {
            _client.ErrorOccurred -= OnClientErrorOccurred;
            _client.Dispose();
        }
    }
}

