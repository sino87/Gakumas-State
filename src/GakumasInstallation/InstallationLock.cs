using System.Security.Cryptography;
using System.Text;

namespace GakumasInstallation;

public sealed class InstallationLock : IDisposable
{
    private readonly Mutex mutex;
    private InstallationLock(Mutex mutex) => this.mutex = mutex;

    public static InstallationLock? TryAcquire(string gameRoot)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameRoot)).ToUpperInvariant();
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
        var mutex = new Mutex(false, $@"Local\GakumasState.Setup.{name}");
        try
        {
            try
            {
                if (!mutex.WaitOne(0))
                {
                    mutex.Dispose();
                    return null;
                }
            }
            catch (AbandonedMutexException) { }
            return new(mutex);
        }
        catch
        {
            mutex.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        mutex.ReleaseMutex();
        mutex.Dispose();
    }
}
