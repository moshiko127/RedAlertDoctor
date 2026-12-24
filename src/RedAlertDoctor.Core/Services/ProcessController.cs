using System.Diagnostics;

namespace RedAlertDoctor.Core.Services;

public sealed record RunningProcessInfo(int ProcessId, string ProcessName, DateTimeOffset? StartTimeUtc);

public interface IProcessController
{
    IReadOnlyList<RunningProcessInfo> GetRunningBattleNetProcesses();
    IReadOnlyList<RunningProcessInfo> GetRunningGameProcesses();
    int StopBattleNetClients(int gracefulWaitMs = 2500);
}

public sealed class WindowsProcessController : IProcessController
{
    public static readonly string[] BattleNetProcessNames =
    [
        "Ra3.BattleNet.Desktop",
        "Ra3.BattleNet.Client",
        "红色警戒3快速启动器"
    ];

    public static readonly string[] GameProcessNames =
    [
        "ra3_1.12.game",
        "ra3_1.13.game",
        "ra3_1.12",
        "ra3_1.13"
    ];

    public IReadOnlyList<RunningProcessInfo> GetRunningBattleNetProcesses() =>
        FindProcesses(BattleNetProcessNames);

    public IReadOnlyList<RunningProcessInfo> GetRunningGameProcesses() =>
        FindProcesses(GameProcessNames);

    public int StopBattleNetClients(int gracefulWaitMs = 2500)
    {
        int stopped = 0;
        var targets = new List<Process>();

        foreach (var name in BattleNetProcessNames)
        {
            try
            {
                targets.AddRange(Process.GetProcessesByName(name));
            }
            catch { }
        }

        // First request graceful shutdown so WebView2 / logs flush cleanly
        foreach (var proc in targets)
        {
            try
            {
                if (!proc.HasExited && proc.MainWindowHandle != IntPtr.Zero)
                    proc.CloseMainWindow();
            }
            catch { }
        }

        var deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(200, gracefulWaitMs));
        foreach (var proc in targets)
        {
            try
            {
                var remaining = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                if (!proc.HasExited && remaining > 0)
                    proc.WaitForExit(remaining);

                if (!proc.HasExited)
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(3000);
                }
                stopped++;
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }

        return stopped;
    }

    private static List<RunningProcessInfo> FindProcesses(string[] names)
    {
        var results = new List<RunningProcessInfo>();
        foreach (var name in names)
        {
            try
            {
                foreach (var proc in Process.GetProcessesByName(name))
                {
                    try
                    {
                        if (proc.HasExited) continue;
                        DateTimeOffset? startUtc = null;
                        try { startUtc = new DateTimeOffset(proc.StartTime.ToUniversalTime(), TimeSpan.Zero); } catch { }
                        results.Add(new RunningProcessInfo(proc.Id, proc.ProcessName, startUtc));
                    }
                    finally
                    {
                        proc.Dispose();
                    }
                }
            }
            catch { }
        }
        return results;
    }
}
