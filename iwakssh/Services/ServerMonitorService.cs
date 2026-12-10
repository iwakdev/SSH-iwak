using System.Globalization;
using iwakssh.Models;

namespace iwakssh.Services;

/// <summary>
/// Collects CPU, Memory, Storage, and Process telemetry from a live Linux VPS over SSH,
/// or generates realistic live Ubuntu demo telemetry when no live SSH connection is active.
/// </summary>
public sealed class ServerMonitorService
{
    private readonly Random _rng = new();
    private double _demoCpu = 18.4;
    private double _demoMem = 3.2;

    private const string TelemetryScript =
        "LC_ALL=C sh -c '" +
        "echo \"===NPROC===\"; nproc; " +
        "echo \"===LOAD===\"; cat /proc/loadavg; " +
        "echo \"===UPTIME===\"; uptime -p 2>/dev/null || echo \"up\"; " +
        "echo \"===CPU===\"; top -bn1 | grep -i \"Cpu(s)\" | head -n1; " +
        "echo \"===MEM===\"; free -b; " +
        "echo \"===DF===\"; df -B1 -P -x tmpfs -x devtmpfs -x squashfs 2>/dev/null; " +
        "echo \"===PS===\"; ps -eo pid,user:16,pcpu,pmem,rss,stat,comm --sort=-pcpu | head -n 32" +
        "'";

    public async Task<ServerTelemetrySnapshot> CollectAsync(SshTabSession? session, CancellationToken ct = default)
    {
        if (session is { IsLiveSshConnected: true })
        {
            try
            {
                string raw = await session.ExecuteRemoteCommandAsync(TelemetryScript, ct);
                return ParseLiveTelemetry(raw);
            }
            catch
            {
                // Fall back gracefully if telemetry command fails transiently.
            }
        }

        return GenerateDemoSnapshot(session?.Profile.Username ?? "root");
    }

    public async Task<bool> KillProcessAsync(SshTabSession? session, int pid, bool force = false, CancellationToken ct = default)
    {
        if (session is not { IsLiveSshConnected: true })
            return false;

        string signal = force ? "-9" : "-15";
        await session.ExecuteRemoteCommandAsync($"kill {signal} {pid}", ct);
        return true;
    }

    private static ServerTelemetrySnapshot ParseLiveTelemetry(string raw)
    {
        var sections = SplitSections(raw);

        int cores = 1;
        if (sections.TryGetValue("NPROC", out var nprocLines) && nprocLines.Count > 0)
        {
            int.TryParse(nprocLines[0].Trim(), out cores);
            cores = Math.Max(1, cores);
        }

        string loadAvg = "0.00, 0.00, 0.00";
        if (sections.TryGetValue("LOAD", out var loadLines) && loadLines.Count > 0)
        {
            var parts = loadLines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3)
                loadAvg = $"{parts[0]}, {parts[1]}, {parts[2]}";
        }

        string uptime = sections.TryGetValue("UPTIME", out var upLines) && upLines.Count > 0
            ? upLines[0].Trim()
            : "online";

        double userCpu = 0, sysCpu = 0, totalCpu = 0;
        if (sections.TryGetValue("CPU", out var cpuLines) && cpuLines.Count > 0)
        {
            (totalCpu, userCpu, sysCpu) = ParseTopCpuLine(cpuLines[0]);
        }

        double memUsedGb = 0, memTotalGb = 0, swapUsedGb = 0, swapTotalGb = 0;
        if (sections.TryGetValue("MEM", out var memLines))
        {
            foreach (string line in memLines)
            {
                var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (p.Length >= 3 && p[0].StartsWith("Mem:", StringComparison.OrdinalIgnoreCase))
                {
                    if (double.TryParse(p[1], NumberStyles.Any, CultureInfo.InvariantCulture, out double total) &&
                        double.TryParse(p[2], NumberStyles.Any, CultureInfo.InvariantCulture, out double used))
                    {
                        memTotalGb = total / 1_073_741_824.0;
                        memUsedGb = used / 1_073_741_824.0;
                    }
                }
                else if (p.Length >= 3 && p[0].StartsWith("Swap:", StringComparison.OrdinalIgnoreCase))
                {
                    if (double.TryParse(p[1], NumberStyles.Any, CultureInfo.InvariantCulture, out double total) &&
                        double.TryParse(p[2], NumberStyles.Any, CultureInfo.InvariantCulture, out double used))
                    {
                        swapTotalGb = total / 1_073_741_824.0;
                        swapUsedGb = used / 1_073_741_824.0;
                    }
                }
            }
        }

        var mounts = new List<StorageMountInfo>();
        if (sections.TryGetValue("DF", out var dfLines))
        {
            foreach (string line in dfLines.Skip(1))
            {
                var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 6) continue;
                if (!double.TryParse(p[1], NumberStyles.Any, CultureInfo.InvariantCulture, out double totalBytes)) continue;
                if (!double.TryParse(p[2], NumberStyles.Any, CultureInfo.InvariantCulture, out double usedBytes)) continue;
                if (!double.TryParse(p[3], NumberStyles.Any, CultureInfo.InvariantCulture, out double availBytes)) continue;
                double.TryParse(p[4].TrimEnd('%'), NumberStyles.Any, CultureInfo.InvariantCulture, out double pct);

                mounts.Add(new StorageMountInfo
                {
                    Filesystem = p[0],
                    TotalGB = totalBytes / 1_073_741_824.0,
                    UsedGB = usedBytes / 1_073_741_824.0,
                    AvailableGB = availBytes / 1_073_741_824.0,
                    UsedPercent = pct,
                    MountPoint = p[5]
                });
            }
        }

        var processes = new List<LinuxProcessInfo>();
        if (sections.TryGetValue("PS", out var psLines))
        {
            foreach (string line in psLines.Skip(1))
            {
                var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 7) continue;
                if (!int.TryParse(p[0], out int pid)) continue;
                double.TryParse(p[2], NumberStyles.Any, CultureInfo.InvariantCulture, out double pcpu);
                double.TryParse(p[3], NumberStyles.Any, CultureInfo.InvariantCulture, out double pmem);
                double.TryParse(p[4], NumberStyles.Any, CultureInfo.InvariantCulture, out double rssKb);

                processes.Add(new LinuxProcessInfo
                {
                    Pid = pid,
                    User = p[1],
                    CpuPercent = pcpu,
                    MemoryPercent = pmem,
                    MemoryMB = rssKb / 1024.0,
                    State = p[5],
                    Name = string.Join(' ', p.Skip(6))
                });
            }
        }

        return new ServerTelemetrySnapshot
        {
            IsLiveSsh = true,
            CpuPercent = Math.Round(totalCpu, 1),
            UserCpuPercent = Math.Round(userCpu, 1),
            SystemCpuPercent = Math.Round(sysCpu, 1),
            CpuCores = cores,
            LoadAverage = loadAvg,
            UptimeText = uptime,
            MemoryUsedGB = Math.Round(memUsedGb, 2),
            MemoryTotalGB = Math.Round(memTotalGb, 2),
            SwapUsedGB = Math.Round(swapUsedGb, 2),
            SwapTotalGB = Math.Round(swapTotalGb, 2),
            StorageMounts = mounts,
            Processes = processes
        };
    }

    private static (double total, double user, double sys) ParseTopCpuLine(string line)
    {
        // Format: %Cpu(s):  5.2 us,  2.1 sy,  0.0 ni, 92.4 id, ...
        double user = ExtractTokenBefore(line, "us");
        double sys = ExtractTokenBefore(line, "sy");
        double idle = ExtractTokenBefore(line, "id");
        double total = idle > 0 ? Math.Clamp(100.0 - idle, 0, 100) : Math.Clamp(user + sys, 0, 100);
        return (total, user, sys);
    }

    private static double ExtractTokenBefore(string line, string marker)
    {
        int idx = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (idx <= 0) return 0;

        string prefix = line[..idx].TrimEnd();
        int lastSpace = prefix.LastIndexOfAny([' ', ',', ':']);
        string numStr = lastSpace >= 0 ? prefix[(lastSpace + 1)..] : prefix;
        return double.TryParse(numStr, NumberStyles.Any, CultureInfo.InvariantCulture, out double val) ? val : 0;
    }

    private static Dictionary<string, List<string>> SplitSections(string raw)
    {
        var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        string? current = null;

        foreach (string rawLine in raw.Replace("\r\n", "\n").Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.StartsWith("===") && line.EndsWith("==="))
            {
                current = line.Trim('=');
                if (!map.ContainsKey(current))
                    map[current] = [];
                continue;
            }

            if (current != null && !string.IsNullOrWhiteSpace(line))
            {
                map[current].Add(line);
            }
        }

        return map;
    }

    private ServerTelemetrySnapshot GenerateDemoSnapshot(string username)
    {
        _demoCpu = Math.Clamp(_demoCpu + (_rng.NextDouble() - 0.48) * 5.2, 6.5, 68.0);
        _demoMem = Math.Clamp(_demoMem + (_rng.NextDouble() - 0.5) * 0.14, 2.8, 5.4);

        double userCpu = Math.Round(_demoCpu * 0.72, 1);
        double sysCpu = Math.Round(_demoCpu * 0.28, 1);

        return new ServerTelemetrySnapshot
        {
            IsLiveSsh = false,
            CpuPercent = Math.Round(_demoCpu, 1),
            UserCpuPercent = userCpu,
            SystemCpuPercent = sysCpu,
            CpuCores = 4,
            LoadAverage = $"{_demoCpu / 45.0:0.00}, 0.41, 0.34",
            UptimeText = "up 12 minutes",
            MemoryUsedGB = Math.Round(_demoMem, 2),
            MemoryTotalGB = 8.0,
            SwapUsedGB = 0.2,
            SwapTotalGB = 2.0,
            StorageMounts =
            [
                new StorageMountInfo { Filesystem = "/dev/sda2", MountPoint = "/", UsedGB = 28.4, TotalGB = 80.0, AvailableGB = 51.6, UsedPercent = 35.5 },
                new StorageMountInfo { Filesystem = "/dev/sdb1", MountPoint = "/var/www", UsedGB = 64.2, TotalGB = 120.0, AvailableGB = 55.8, UsedPercent = 53.5 },
                new StorageMountInfo { Filesystem = "/dev/sda1", MountPoint = "/boot/efi", UsedGB = 0.18, TotalGB = 0.5, AvailableGB = 0.32, UsedPercent = 36.0 }
            ],
            Processes =
            [
                new LinuxProcessInfo { Pid = 1142, User = "www-data", Name = "nginx: worker", CpuPercent = Math.Round(_demoCpu * 0.34, 1), MemoryPercent = 6.8, MemoryMB = 558, State = "R" },
                new LinuxProcessInfo { Pid = 892, User = "postgres", Name = "postgres: writer", CpuPercent = Math.Round(_demoCpu * 0.22, 1), MemoryPercent = 11.4, MemoryMB = 934, State = "S" },
                new LinuxProcessInfo { Pid = 2410, User = username, Name = "node server.js", CpuPercent = Math.Round(_demoCpu * 0.18, 1), MemoryPercent = 8.9, MemoryMB = 729, State = "S" },
                new LinuxProcessInfo { Pid = 640, User = "root", Name = "dockerd", CpuPercent = 2.4, MemoryPercent = 5.1, MemoryMB = 418, State = "S" },
                new LinuxProcessInfo { Pid = 1588, User = "redis", Name = "redis-server", CpuPercent = 1.6, MemoryPercent = 2.9, MemoryMB = 238, State = "S" },
                new LinuxProcessInfo { Pid = 412, User = "root", Name = "sshd", CpuPercent = 0.8, MemoryPercent = 0.7, MemoryMB = 57, State = "S" },
                new LinuxProcessInfo { Pid = 1, User = "root", Name = "systemd", CpuPercent = 0.3, MemoryPercent = 0.5, MemoryMB = 41, State = "S" },
                new LinuxProcessInfo { Pid = 1894, User = "mysql", Name = "mariadbd", CpuPercent = 1.9, MemoryPercent = 7.2, MemoryMB = 590, State = "S" },
                new LinuxProcessInfo { Pid = 2501, User = username, Name = "bash", CpuPercent = 0.1, MemoryPercent = 0.2, MemoryMB = 16, State = "S" }
            ]
        };
    }
}

