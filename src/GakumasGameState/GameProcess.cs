using System.ComponentModel;
using System.Diagnostics;
using GakumasProcesses;

namespace GakumasGameState;

internal static class GameProcess
{
    public static (DateTime? StartedAt, bool AccessFailed) Find(string executablePath)
    {
        DateTime? latest = null;
        var accessFailed = false;
        foreach (var process in Process.GetProcessesByName("gakumas"))
        {
            using (process)
            {
                try
                {
                    if (!string.Equals(ProcessExecutable.ReadPath(process.Id), executablePath, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var startedAt = process.StartTime.ToUniversalTime();
                    if (latest is null || startedAt > latest)
                        latest = startedAt;
                }
                catch (InvalidOperationException) { }
                catch (Win32Exception error) when (error.NativeErrorCode == ProcessExecutable.ProcessNotFound) { }
                catch (Win32Exception) { accessFailed = true; }
            }
        }

        return (latest, accessFailed);
    }
}
