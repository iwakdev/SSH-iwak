namespace iwakssh.Models;

public sealed class ServerTelemetrySnapshot
{
    public bool IsLiveSsh { get; init; }
    public string SourceBadge => IsLiveSsh ? "Live SSH Telemetry" : "Live Demo Telemetry";
    public DateTime CapturedAt { get; init; } = DateTime.Now;

    // CPU
    public double CpuPercent { get; init; }
    public double UserCpuPercent { get; init; }
    public double SystemCpuPercent { get; init; }
    public int CpuCores { get; init; } = 4;
    public string LoadAverage { get; init; } = "0.42, 0.38, 0.31";
    public string UptimeText { get; init; } = "up 12 mins";

    // Memory
    public double MemoryUsedGB { get; init; }
    public double MemoryTotalGB { get; init; }
    public double MemoryPercent => MemoryTotalGB > 0 ? Math.Round(MemoryUsedGB / MemoryTotalGB * 100.0, 1) : 0;
    public string MemoryDisplay => $"{MemoryUsedGB:0.0} / {MemoryTotalGB:0.0} GB";

    public double SwapUsedGB { get; init; }
    public double SwapTotalGB { get; init; }
    public string SwapDisplay => SwapTotalGB > 0 ? $"{SwapUsedGB:0.0} / {SwapTotalGB:0.0} GB" : "0.0 / 0.0 GB";

    // Storage & Processes
    public List<StorageMountInfo> StorageMounts { get; init; } = [];
    public List<LinuxProcessInfo> Processes { get; init; } = [];
}

public sealed class StorageMountInfo
{
    public string Filesystem { get; init; } = string.Empty;
    public string MountPoint { get; init; } = "/";
    public double UsedGB { get; init; }
    public double TotalGB { get; init; }
    public double AvailableGB { get; init; }
    public double UsedPercent { get; init; }

    public string SummaryText => $"{UsedGB:0.0} GB / {TotalGB:0.0} GB ({UsedPercent:0}%)";
    public string FreeText => $"{AvailableGB:0.0} GB free";
}

public sealed class LinuxProcessInfo
{
    public int Pid { get; init; }
    public string User { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public double CpuPercent { get; init; }
    public double MemoryPercent { get; init; }
    public double MemoryMB { get; init; }
    public string State { get; init; } = "S";

    public string CpuText => $"{CpuPercent:0.0}%";
    public string MemText => $"{MemoryPercent:0.0}%";
    public string RssText => MemoryMB >= 1024 ? $"{MemoryMB / 1024.0:0.0} GB" : $"{MemoryMB:0.0} MB";
    public string StateLabel => State switch
    {
        var s when s.StartsWith('R') => "Running",
        var s when s.StartsWith('S') => "Sleeping",
        var s when s.StartsWith('D') => "Disk I/O",
        var s when s.StartsWith('Z') => "Zombie",
        var s when s.StartsWith('T') => "Stopped",
        _ => State
    };
}

