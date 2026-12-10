using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using iwakssh.Models;
using iwakssh.Services;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace iwakssh.ViewModels;

public enum NavSection
{
    Connections,
    Monitor,
    History,
    Settings,
    About
}

public enum AppThemeVariant
{
    LiquidGlass,
    ClearAcrylic,
    RedAcrylic,
    BubbleOil,
    FrostedDark,
    FrostedLight
}

public enum ProcessSortField
{
    Cpu,
    Memory,
    Pid
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly ProfileStorageService _storage = new();
    private readonly ServerMonitorService _monitorService = new();
    private readonly DispatcherTimer _clockTimer;
    private readonly List<double> _sparklineSamples = [24, 18, 22, 16, 20, 12, 24, 18, 22, 10, 19, 14];
    private readonly List<double> _cpuHistorySamples = Enumerable.Repeat(18.0, 24).ToList();
    private CancellationTokenSource? _islandCts;
    private int _tickCounter;
    private bool _isCollectingTelemetry;

    public ObservableCollection<SshTabSession> Tabs { get; } = [];
    public ObservableCollection<SshProfile> SavedProfiles { get; } = [];
    public ObservableCollection<ConnectionHistoryItem> HistoryItems { get; } = [];
    public ObservableCollection<StorageMountInfo> StorageMounts { get; } = [];
    public ObservableCollection<LinuxProcessInfo> FilteredProcesses { get; } = [];

    private List<LinuxProcessInfo> _latestProcesses = [];

    [ObservableProperty]
    private SshTabSession? _selectedTab;

    [ObservableProperty]
    private NavSection _activeNav = NavSection.Connections;

    [ObservableProperty]
    private AppThemeVariant _themeVariant = AppThemeVariant.LiquidGlass;

    [ObservableProperty]
    private bool _isDarkMode = true;

    [ObservableProperty]
    private bool _isSplitView;

    [ObservableProperty]
    private bool _isFullscreen;

    [ObservableProperty]
    private string _currentTimeText = DateTime.Now.ToString("HH:mm:ss");

    [ObservableProperty]
    private PointCollection _sparklinePoints = new();

    [ObservableProperty]
    private PointCollection _cpuHistoryPoints = new();

    [ObservableProperty]
    private bool _autoScrollTerminal = true;

    [ObservableProperty]
    private int _defaultSshPort = 22;

    // Telemetry / Task Manager Properties
    [ObservableProperty]
    private ServerTelemetrySnapshot _telemetry = new();

    [ObservableProperty]
    private bool _autoRefreshTelemetry = true;

    [ObservableProperty]
    private string _processSearchText = string.Empty;

    [ObservableProperty]
    private ProcessSortField _processSortField = ProcessSortField.Cpu;

    [ObservableProperty]
    private LinuxProcessInfo? _selectedProcess;

    // Dynamic Island Morphing State
    [ObservableProperty]
    private string _islandTitle = "SSH Ready";

    [ObservableProperty]
    private string _islandSubtitle = "192.168.1.10:22";

    [ObservableProperty]
    private bool _isIslandExpanded;

    [ObservableProperty]
    private Brush _islandAccentBrush = CreateFrozenBrush("#38BDF8");

    public bool IsConnectionsSelected => ActiveNav == NavSection.Connections;
    public bool IsMonitorSelected => ActiveNav == NavSection.Monitor;
    public bool IsHistorySelected => ActiveNav == NavSection.History;
    public bool IsSettingsSelected => ActiveNav == NavSection.Settings;
    public bool IsAboutSelected => ActiveNav == NavSection.About;

    public bool IsLiquidGlassTheme => ThemeVariant == AppThemeVariant.LiquidGlass;
    public bool IsClearAcrylicTheme => ThemeVariant == AppThemeVariant.ClearAcrylic;
    public bool IsRedAcrylicTheme => ThemeVariant == AppThemeVariant.RedAcrylic;
    public bool IsBubbleOilTheme => ThemeVariant == AppThemeVariant.BubbleOil;
    public bool IsFrostedDarkTheme => ThemeVariant == AppThemeVariant.FrostedDark;
    public bool IsFrostedLightTheme => ThemeVariant == AppThemeVariant.FrostedLight;

    public int ConnectionCount => Tabs.Count;
    public int ProcessCount => FilteredProcesses.Count;

    public string TrafficUpText => $"{SelectedTab?.UploadKBps ?? 0.0:0.0} KB/s";
    public string TrafficDownText => $"{SelectedTab?.DownloadKBps ?? 0.0:0.0} KB/s";

    public event Action<SshTabSession>? ActiveDocumentChanged;
    public event Action<SshTabSession>? TerminalScrollRequested;
    public event Action<NavSection>? NavigationTransitionRequested;
    public event Action<bool>? DynamicIslandMorphed;

    public MainViewModel()
    {
        LoadInitialData();
        RebuildSparklinePoints();
        RebuildCpuHistoryPoints();

        _clockTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _clockTimer.Tick += OnTimerTick;
        _clockTimer.Start();

        _ = RefreshTelemetryAsync();
    }

    private void LoadInitialData()
    {
        var settings = _storage.LoadSettings();
        AutoScrollTerminal = settings.AutoScrollTerminal;
        DefaultSshPort = settings.DefaultSshPort > 0 ? settings.DefaultSshPort : 22;
        if (Enum.TryParse<AppThemeVariant>(settings.ThemeVariant, out var savedTheme))
        {
            ThemeVariant = savedTheme;
        }

        var profiles = _storage.LoadProfiles();
        foreach (var profile in profiles)
        {
            SavedProfiles.Add(profile);
        }

        foreach (var item in _storage.LoadHistory())
        {
            HistoryItems.Add(item);
        }

        for (int i = 0; i < SavedProfiles.Count; i++)
        {
            var profile = SavedProfiles[i];
            // First profile shows Ubuntu demo welcome screen only if it has no saved credentials yet.
            bool showDemo = i == 0 && !profile.HasSavedCredentials;
            OpenTab(profile, startAsConnectedDemo: showDemo, select: i == 0);
        }
    }

    public SshTabSession OpenTab(SshProfile profile, bool startAsConnectedDemo = false, bool select = true)
    {
        var session = new SshTabSession(profile, startAsConnectedDemo);
        session.OutputAppended += OnSessionOutputAppended;
        session.ConnectionLogged += OnSessionConnectionLogged;
        session.PropertyChanged += (_, e) =>
        {
            if (session == SelectedTab &&
                e.PropertyName is nameof(SshTabSession.UploadKBps) or nameof(SshTabSession.DownloadKBps))
            {
                OnPropertyChanged(nameof(TrafficUpText));
                OnPropertyChanged(nameof(TrafficDownText));
            }
        };

        Tabs.Add(session);
        OnPropertyChanged(nameof(ConnectionCount));

        if (select)
        {
            SelectedTab = session;
        }

        return session;
    }

    public async Task AddAndConnectProfileAsync(SshProfile profile, bool connectImmediately)
    {
        var existingIndex = -1;
        for (int i = 0; i < SavedProfiles.Count; i++)
        {
            if (SavedProfiles[i].Id == profile.Id)
            {
                existingIndex = i;
                break;
            }
        }

        if (existingIndex >= 0)
        {
            SavedProfiles[existingIndex] = profile;
        }
        else
        {
            SavedProfiles.Add(profile);
        }

        _storage.SaveProfiles(SavedProfiles);

        ActiveNav = NavSection.Connections;
        var existingTab = Tabs.FirstOrDefault(t => t.Profile.Id == profile.Id);
        SshTabSession tab;
        if (existingTab != null)
        {
            int idx = Tabs.IndexOf(existingTab);
            await existingTab.DisconnectAsync();
            existingTab.Dispose();
            Tabs.RemoveAt(idx);

            tab = OpenTab(profile, startAsConnectedDemo: false, select: false);
            Tabs.Move(Tabs.Count - 1, idx);
            SelectedTab = tab;
        }
        else
        {
            tab = OpenTab(profile, startAsConnectedDemo: false, select: true);
        }

        if (connectImmediately)
        {
            ShowIslandActivity("Connecting SSH", profile.EndpointDisplay, "#F59E0B", durationSeconds: 4);
            await tab.ConnectAsync();
            if (tab.IsLiveSshConnected)
            {
                ShowIslandActivity("Connected", profile.EndpointDisplay, "#22C55E", durationSeconds: 3);
                _ = RefreshTelemetryAsync();
            }
        }
        else
        {
            ShowIslandActivity("Profile Saved", profile.Name, "#22C55E", durationSeconds: 2.4);
        }
    }

    public void ShowIslandActivity(string title, string subtitle, string hexAccent = "#38BDF8", double durationSeconds = 2.8)
    {
        _islandCts?.Cancel();
        _islandCts?.Dispose();
        _islandCts = new CancellationTokenSource();
        var token = _islandCts.Token;

        IslandTitle = title;
        IslandSubtitle = subtitle;
        IslandAccentBrush = CreateFrozenBrush(hexAccent);
        IsIslandExpanded = true;
        DynamicIslandMorphed?.Invoke(true);

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(durationSeconds), token);
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    IsIslandExpanded = false;
                    IslandTitle = SelectedTab?.StatusText ?? "SSH Ready";
                    IslandSubtitle = SelectedTab?.HostPortDisplay ?? "No active session";
                    IslandAccentBrush = CreateFrozenBrush(SelectedTab?.IsStatusGreen == true ? "#22C55E" : "#38BDF8");
                    DynamicIslandMorphed?.Invoke(false);
                });
            }
            catch (OperationCanceledException)
            {
                // Replaced by a newer island activity.
            }
        }, token);
    }

    partial void OnActiveNavChanged(NavSection value)
    {
        OnPropertyChanged(nameof(IsConnectionsSelected));
        OnPropertyChanged(nameof(IsMonitorSelected));
        OnPropertyChanged(nameof(IsHistorySelected));
        OnPropertyChanged(nameof(IsSettingsSelected));
        OnPropertyChanged(nameof(IsAboutSelected));
        NavigationTransitionRequested?.Invoke(value);

        if (value == NavSection.Monitor)
        {
            _ = RefreshTelemetryAsync();
        }
    }

    partial void OnSelectedTabChanged(SshTabSession? value)
    {
        if (value != null)
        {
            ActiveDocumentChanged?.Invoke(value);
            if (!IsIslandExpanded)
            {
                IslandTitle = value.StatusText;
                IslandSubtitle = value.HostPortDisplay;
                IslandAccentBrush = CreateFrozenBrush(value.IsStatusGreen ? "#22C55E" : "#64748B");
            }
        }
        OnPropertyChanged(nameof(TrafficUpText));
        OnPropertyChanged(nameof(TrafficDownText));
        _ = RefreshTelemetryAsync();
    }

    partial void OnThemeVariantChanged(AppThemeVariant value)
    {
        OnPropertyChanged(nameof(IsLiquidGlassTheme));
        OnPropertyChanged(nameof(IsClearAcrylicTheme));
        OnPropertyChanged(nameof(IsRedAcrylicTheme));
        OnPropertyChanged(nameof(IsBubbleOilTheme));
        OnPropertyChanged(nameof(IsFrostedDarkTheme));
        OnPropertyChanged(nameof(IsFrostedLightTheme));

        bool dark = value != AppThemeVariant.FrostedLight;
        if (IsDarkMode != dark)
        {
            IsDarkMode = dark;
        }

        SaveUserSettings();
    }

    partial void OnAutoScrollTerminalChanged(bool value) => SaveUserSettings();
    partial void OnDefaultSshPortChanged(int value) => SaveUserSettings();

    private void SaveUserSettings()
    {
        _storage.SaveSettings(new AppUserSettings
        {
            ThemeVariant = ThemeVariant.ToString(),
            AutoScrollTerminal = AutoScrollTerminal,
            DefaultSshPort = DefaultSshPort
        });
    }

    partial void OnIsDarkModeChanged(bool value)
    {
        if (value && ThemeVariant == AppThemeVariant.FrostedLight)
        {
            ThemeVariant = AppThemeVariant.LiquidGlass;
        }
        else if (!value && ThemeVariant != AppThemeVariant.FrostedLight)
        {
            ThemeVariant = AppThemeVariant.FrostedLight;
        }
    }

    partial void OnProcessSearchTextChanged(string value) => ApplyProcessFilterAndSort();
    partial void OnProcessSortFieldChanged(ProcessSortField value) => ApplyProcessFilterAndSort();

    [RelayCommand]
    private void SelectNav(NavSection section) => ActiveNav = section;

    [RelayCommand]
    private void SelectTheme(AppThemeVariant variant)
    {
        ThemeVariant = variant;
        ShowIslandActivity("Theme Applied", variant switch
        {
            AppThemeVariant.LiquidGlass => "Apple Liquid Glass",
            AppThemeVariant.ClearAcrylic => "Clear Acrylic (Low Blur)",
            AppThemeVariant.RedAcrylic => "Red Acrylic",
            AppThemeVariant.BubbleOil => "Bubble Oil (No Acrylic)",
            AppThemeVariant.FrostedDark => "Frosted Dark",
            _ => "Frosted Light"
        }, variant == AppThemeVariant.RedAcrylic ? "#FB7185" : "#C084FC", 2.2);
    }

    [RelayCommand]
    private void SelectTab(SshTabSession? tab)
    {
        if (tab != null)
        {
            SelectedTab = tab;
            if (ActiveNav != NavSection.Monitor)
            {
                ActiveNav = NavSection.Connections;
            }
        }
    }

    [RelayCommand]
    private async Task CloseTabAsync(SshTabSession? tab)
    {
        if (tab == null)
            return;

        int index = Tabs.IndexOf(tab);
        tab.OutputAppended -= OnSessionOutputAppended;
        tab.ConnectionLogged -= OnSessionConnectionLogged;
        await tab.DisconnectAsync();
        tab.Dispose();
        Tabs.Remove(tab);
        OnPropertyChanged(nameof(ConnectionCount));

        if (SelectedTab == tab)
        {
            SelectedTab = Tabs.Count > 0
                ? Tabs[Math.Clamp(index - 1, 0, Tabs.Count - 1)]
                : null;
        }
    }

    [RelayCommand]
    private async Task SendCommandAsync()
    {
        if (SelectedTab == null)
            return;

        await SelectedTab.ExecuteCommandAsync();
    }

    [RelayCommand]
    private async Task RunQuickCommandAsync(string? command)
    {
        if (SelectedTab == null || string.IsNullOrWhiteSpace(command))
            return;

        await SelectedTab.ExecuteCommandAsync(command);
    }

    [RelayCommand]
    private async Task ConnectSelectedAsync()
    {
        if (SelectedTab == null)
            return;

        ShowIslandActivity("Connecting SSH", SelectedTab.EndpointDisplay, "#F59E0B", 4.0);
        await SelectedTab.ConnectAsync();
        if (SelectedTab.IsLiveSshConnected)
        {
            ShowIslandActivity("Connected", SelectedTab.EndpointDisplay, "#22C55E", 3.0);
            await RefreshTelemetryAsync();
        }
    }

    [RelayCommand]
    private async Task DisconnectSelectedAsync()
    {
        if (SelectedTab == null)
            return;

        await SelectedTab.DisconnectAsync();
        ShowIslandActivity("Disconnected", SelectedTab.HostPortDisplay, "#94A3B8", 2.5);
    }

    [RelayCommand]
    private void ClearTerminal() => SelectedTab?.ClearTerminal();

    [RelayCommand]
    private void ToggleSplitView() => IsSplitView = !IsSplitView;

    [RelayCommand]
    private async Task RefreshTelemetryAsync()
    {
        if (_isCollectingTelemetry)
            return;

        _isCollectingTelemetry = true;
        try
        {
            var snapshot = await _monitorService.CollectAsync(SelectedTab);
            Telemetry = snapshot;

            StorageMounts.Clear();
            foreach (var mount in snapshot.StorageMounts)
            {
                StorageMounts.Add(mount);
            }

            _latestProcesses = snapshot.Processes;
            ApplyProcessFilterAndSort();

            _cpuHistorySamples.RemoveAt(0);
            _cpuHistorySamples.Add(snapshot.CpuPercent);
            RebuildCpuHistoryPoints();
        }
        finally
        {
            _isCollectingTelemetry = false;
        }
    }

    [RelayCommand]
    private void SortProcesses(ProcessSortField field) => ProcessSortField = field;

    [RelayCommand]
    private async Task KillSelectedProcessAsync()
    {
        if (SelectedProcess == null)
            return;

        var proc = SelectedProcess;
        if (SelectedTab is not { IsLiveSshConnected: true })
        {
            ShowIslandActivity("Demo Mode", $"Connect SSH to terminate PID {proc.Pid}", "#F59E0B", 3.0);
            return;
        }

        bool ok = await _monitorService.KillProcessAsync(SelectedTab, proc.Pid);
        if (ok)
        {
            ShowIslandActivity("Process Terminated", $"{proc.Name} (PID {proc.Pid})", "#EF4444", 3.0);
            await RefreshTelemetryAsync();
        }
    }

    [RelayCommand]
    private void DeleteProfile(SshProfile? profile)
    {
        if (profile == null)
            return;

        SavedProfiles.Remove(profile);
        _storage.SaveProfiles(SavedProfiles);
    }

    [RelayCommand]
    private void ClearHistory()
    {
        HistoryItems.Clear();
        _storage.SaveHistory(HistoryItems);
    }

    private void ApplyProcessFilterAndSort()
    {
        IEnumerable<LinuxProcessInfo> query = _latestProcesses;
        if (!string.IsNullOrWhiteSpace(ProcessSearchText))
        {
            string term = ProcessSearchText.Trim();
            query = query.Where(p =>
                p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.User.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Pid.ToString().Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        query = ProcessSortField switch
        {
            ProcessSortField.Memory => query.OrderByDescending(p => p.MemoryPercent),
            ProcessSortField.Pid => query.OrderBy(p => p.Pid),
            _ => query.OrderByDescending(p => p.CpuPercent)
        };

        FilteredProcesses.Clear();
        foreach (var item in query)
        {
            FilteredProcesses.Add(item);
        }
        OnPropertyChanged(nameof(ProcessCount));
    }

    private void OnSessionOutputAppended(SshTabSession session)
    {
        if (session == SelectedTab && AutoScrollTerminal)
        {
            TerminalScrollRequested?.Invoke(session);
        }
    }

    private void OnSessionConnectionLogged(SshTabSession session, string status, string note)
    {
        HistoryItems.Insert(0, new ConnectionHistoryItem
        {
            ProfileName = session.Name,
            Endpoint = session.EndpointDisplay,
            Timestamp = DateTime.Now,
            Status = status,
            Note = note
        });
        _storage.SaveHistory(HistoryItems);
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        CurrentTimeText = DateTime.Now.ToString("HH:mm:ss");
        _tickCounter++;

        foreach (var tab in Tabs)
        {
            tab.SampleTraffic(1.0);
        }

        OnPropertyChanged(nameof(TrafficUpText));
        OnPropertyChanged(nameof(TrafficDownText));

        double activity = SelectedTab != null
            ? Math.Clamp(26 - (SelectedTab.DownloadKBps + SelectedTab.UploadKBps) * 1.5, 4, 24)
            : 22;
        if (SelectedTab?.IsStatusGreen == true && _tickCounter % 2 == 0)
        {
            activity = Math.Clamp(activity - (_tickCounter % 5) * 2.1, 5, 25);
        }

        _sparklineSamples.RemoveAt(0);
        _sparklineSamples.Add(activity);
        RebuildSparklinePoints();

        if (AutoRefreshTelemetry && ActiveNav == NavSection.Monitor && _tickCounter % 2 == 0)
        {
            _ = RefreshTelemetryAsync();
        }
    }

    private void RebuildSparklinePoints()
    {
        var points = new PointCollection(_sparklineSamples.Count);
        const double width = 62.0;
        double step = width / Math.Max(1, _sparklineSamples.Count - 1);

        for (int i = 0; i < _sparklineSamples.Count; i++)
        {
            points.Add(new Point(i * step, _sparklineSamples[i]));
        }

        points.Freeze();
        SparklinePoints = points;
    }

    private void RebuildCpuHistoryPoints()
    {
        var points = new PointCollection(_cpuHistorySamples.Count + 2);
        const double width = 220.0;
        const double height = 46.0;
        double step = width / Math.Max(1, _cpuHistorySamples.Count - 1);

        for (int i = 0; i < _cpuHistorySamples.Count; i++)
        {
            double pct = Math.Clamp(_cpuHistorySamples[i], 0, 100);
            double y = height - (pct / 100.0 * (height - 4)) - 2;
            points.Add(new Point(i * step, y));
        }

        points.Freeze();
        CpuHistoryPoints = points;
    }

    private static Brush CreateFrozenBrush(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }

    public void Dispose()
    {
        _clockTimer.Stop();
        _clockTimer.Tick -= OnTimerTick;
        _islandCts?.Cancel();
        _islandCts?.Dispose();
        foreach (var tab in Tabs)
        {
            tab.Dispose();
        }
    }
}
