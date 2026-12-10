using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using iwakssh.Services;

namespace iwakssh.Models;

public sealed partial class SshTabSession : ObservableObject, IDisposable
{
    private readonly SshSessionService _sshService = new();
    private readonly AnsiTerminalParser _parser = new();
    private readonly List<string> _commandHistory = [];
    private int _historyIndex = -1;

    private long _pendingRxBytes;
    private long _pendingTxBytes;

    public SshProfile Profile { get; }
    public FlowDocument Document { get; }

    public event Action<SshTabSession>? OutputAppended;
    public event Action<SshTabSession, string, string>? ConnectionLogged;

    [ObservableProperty]
    private ConnectionState _state;

    [ObservableProperty]
    private string _statusText = "Connected";

    [ObservableProperty]
    private string _commandInput = string.Empty;

    [ObservableProperty]
    private double _uploadKBps;

    [ObservableProperty]
    private double _downloadKBps;

    public bool IsStatusGreen => State is ConnectionState.Connected or ConnectionState.Demo;
    public bool IsLiveSshConnected => _sshService.IsConnected;

    public Task<string> ExecuteRemoteCommandAsync(string command, CancellationToken ct = default)
        => _sshService.ExecuteCommandTextAsync(command, ct);

    public Brush StatusDotBrush => State switch
    {
        ConnectionState.Connected or ConnectionState.Demo => CreateFrozenBrush("#22C55E"),
        ConnectionState.Connecting => CreateFrozenBrush("#F59E0B"),
        ConnectionState.Error => CreateFrozenBrush("#EF4444"),
        _ => CreateFrozenBrush("#64748B")
    };

    public Brush StatusPillBackground => State switch
    {
        ConnectionState.Connected or ConnectionState.Demo => CreateFrozenBrush("#2822C55E"),
        ConnectionState.Connecting => CreateFrozenBrush("#28F59E0B"),
        ConnectionState.Error => CreateFrozenBrush("#28EF4444"),
        _ => CreateFrozenBrush("#2464748B")
    };

    public Brush StatusPillBorder => State switch
    {
        ConnectionState.Connected or ConnectionState.Demo => CreateFrozenBrush("#6022C55E"),
        ConnectionState.Connecting => CreateFrozenBrush("#60F59E0B"),
        ConnectionState.Error => CreateFrozenBrush("#60EF4444"),
        _ => CreateFrozenBrush("#4594A3B8")
    };

    public string Name => Profile.Name;
    public string EndpointDisplay => Profile.EndpointDisplay;
    public string HostPortDisplay => Profile.HostPortDisplay;
    public SessionIconKind IconKind => Profile.IconKind;

    public SshTabSession(SshProfile profile, bool startAsConnectedDemo = false)
    {
        Profile = profile;
        Document = AnsiTerminalParser.CreateTerminalDocument();

        _sshService.OutputReceived += OnSshOutputReceived;
        _sshService.BytesSent += bytes => Interlocked.Add(ref _pendingTxBytes, bytes);
        _sshService.Disconnected += OnSshDisconnected;

        if (startAsConnectedDemo)
        {
            State = ConnectionState.Demo;
            StatusText = "Connected";
            AnsiTerminalParser.RenderDemoScreen(Document, profile.Username, profile.Name);
        }
        else
        {
            State = ConnectionState.Disconnected;
            StatusText = "Disconnected";
            AnsiTerminalParser.AppendSystemLine(
                Document,
                $"[{profile.Name}] Ready to connect to {profile.EndpointDisplay}. Type 'connect' or click Connect.",
                "#94A3B8");
        }
    }

    partial void OnStateChanged(ConnectionState value)
    {
        OnPropertyChanged(nameof(IsStatusGreen));
        OnPropertyChanged(nameof(StatusDotBrush));
        OnPropertyChanged(nameof(StatusPillBackground));
        OnPropertyChanged(nameof(StatusPillBorder));
    }

    public async Task ConnectAsync()
    {
        if (State == ConnectionState.Connecting)
            return;

        if (Profile.AuthMethod == SshAuthMethod.Password && string.IsNullOrEmpty(Profile.Password))
        {
            State = ConnectionState.Disconnected;
            StatusText = "Password required";
            AnsiTerminalParser.AppendSystemLine(
                Document,
                $"No password set for {Profile.EndpointDisplay}. Use '+' or Edit Profile to enter credentials.",
                "#FACC15");
            OutputAppended?.Invoke(this);
            return;
        }

        State = ConnectionState.Connecting;
        StatusText = "Connecting...";
        _parser.ResetFormatting();
        AnsiTerminalParser.AppendSystemLine(Document, $"Connecting to {Profile.EndpointDisplay} via SSH...", "#60A5FA");
        OutputAppended?.Invoke(this);

        try
        {
            await _sshService.ConnectAsync(Profile);
            Profile.LastConnectedAt = DateTime.Now;
            State = ConnectionState.Connected;
            StatusText = "Connected";
            ConnectionLogged?.Invoke(this, "Connected", "SSH shell established");
        }
        catch (Exception ex)
        {
            State = ConnectionState.Error;
            StatusText = "Connection failed";
            AnsiTerminalParser.AppendSystemLine(Document, $"SSH Error: {ex.Message}", "#F87171");
            ConnectionLogged?.Invoke(this, "Error", ex.Message);
            OutputAppended?.Invoke(this);
        }
    }

    public async Task DisconnectAsync()
    {
        await _sshService.DisconnectAsync();
        State = ConnectionState.Disconnected;
        StatusText = "Disconnected";
        AnsiTerminalParser.AppendSystemLine(Document, $"Disconnected from {Profile.EndpointDisplay}.", "#94A3B8");
        ConnectionLogged?.Invoke(this, "Disconnected", "Session closed by user");
        OutputAppended?.Invoke(this);
    }

    public async Task ExecuteCommandAsync(string? commandOverride = null)
    {
        string cmd = commandOverride ?? CommandInput;
        if (commandOverride == null)
        {
            CommandInput = string.Empty;
        }

        if (!string.IsNullOrWhiteSpace(cmd))
        {
            _commandHistory.Add(cmd);
            _historyIndex = _commandHistory.Count;
        }

        if (_sshService.IsConnected)
        {
            await _sshService.SendLineAsync(cmd);
            return;
        }

        HandleLocalPreviewCommand(cmd);
    }

    public async Task SendCtrlCAsync()
    {
        if (_sshService.IsConnected)
        {
            await _sshService.SendTextAsync("\x03");
        }
        else
        {
            AnsiTerminalParser.AppendSystemLine(Document, "^C", "#F87171");
            OutputAppended?.Invoke(this);
        }
    }

    public void RecallPreviousCommand()
    {
        if (_commandHistory.Count == 0)
            return;

        _historyIndex = Math.Max(0, _historyIndex - 1);
        CommandInput = _commandHistory[_historyIndex];
    }

    public void RecallNextCommand()
    {
        if (_commandHistory.Count == 0)
            return;

        _historyIndex = Math.Min(_commandHistory.Count, _historyIndex + 1);
        CommandInput = _historyIndex < _commandHistory.Count ? _commandHistory[_historyIndex] : string.Empty;
    }

    public void ClearTerminal()
    {
        Document.Blocks.Clear();
        Document.Blocks.Add(new Paragraph { Margin = new Thickness(0) });
        if (State == ConnectionState.Demo)
        {
            AnsiTerminalParser.AppendSystemLine(
                Document,
                $"{Profile.Username}@ubuntu:~# ",
                "#4ADE80");
        }
        OutputAppended?.Invoke(this);
    }

    public void SampleTraffic(double intervalSeconds)
    {
        if (intervalSeconds <= 0)
            return;

        long rx = Interlocked.Exchange(ref _pendingRxBytes, 0);
        long tx = Interlocked.Exchange(ref _pendingTxBytes, 0);
        DownloadKBps = Math.Round(rx / 1024.0 / intervalSeconds, 1);
        UploadKBps = Math.Round(tx / 1024.0 / intervalSeconds, 1);
    }

    private void HandleLocalPreviewCommand(string cmd)
    {
        string trimmed = cmd.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            AnsiTerminalParser.AppendSystemLine(Document, $"{Profile.Username}@ubuntu:~#", "#4ADE80");
            OutputAppended?.Invoke(this);
            return;
        }

        AnsiTerminalParser.AppendSystemLine(Document, $"{Profile.Username}@ubuntu:~# {trimmed}", "#4ADE80");

        switch (trimmed.ToLowerInvariant())
        {
            case "clear":
                ClearTerminal();
                return;
            case "neofetch":
                AnsiTerminalParser.RenderDemoScreen(Document, Profile.Username, Profile.Name);
                break;
            case "help":
                AnsiTerminalParser.AppendSystemLine(
                    Document,
                    "Local preview commands: help, neofetch, clear. Click '+' to connect to a real Linux VPS over SSH.",
                    "#CBD5E1");
                break;
            case "whoami":
                AnsiTerminalParser.AppendSystemLine(Document, Profile.Username, "#DCE4F7");
                break;
            case "uname -a":
                AnsiTerminalParser.AppendSystemLine(
                    Document,
                    "Linux ubuntu 6.8.0-45-generic #45-Ubuntu SMP PREEMPT_DYNAMIC x86_64 GNU/Linux",
                    "#DCE4F7");
                break;
            default:
                AnsiTerminalParser.AppendSystemLine(
                    Document,
                    $"[Preview Mode] Not connected to live SSH server. Add or connect a VPS profile to run '{trimmed}' remotely.",
                    "#FACC15");
                break;
        }

        OutputAppended?.Invoke(this);
    }

    private void OnSshOutputReceived(string text, int byteCount)
    {
        Interlocked.Add(ref _pendingRxBytes, byteCount);
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            _parser.AppendAnsiText(Document, text);
            OutputAppended?.Invoke(this);
        });
    }

    private void OnSshDisconnected(string reason)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (State == ConnectionState.Disconnected)
                return;

            State = ConnectionState.Disconnected;
            StatusText = "Disconnected";
            AnsiTerminalParser.AppendSystemLine(Document, $"SSH Disconnected: {reason}", "#F87171");
            ConnectionLogged?.Invoke(this, "Disconnected", reason);
            OutputAppended?.Invoke(this);
        });
    }

    private static Brush CreateFrozenBrush(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }

    public void Dispose()
    {
        _sshService.OutputReceived -= OnSshOutputReceived;
        _sshService.Disconnected -= OnSshDisconnected;
        _sshService.Dispose();
    }
}

