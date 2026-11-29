using System.Runtime.InteropServices;
using System.Text.Json;

namespace Doorstop;

public static class Entrypoint
{
    public static void Start() => File.WriteAllText(Environment.GetEnvironmentVariable("GAKUMAS_CORECLR_RESULT")!,
        JsonSerializer.Serialize(new { Version = Environment.Version.ToString(), Framework = RuntimeInformation.FrameworkDescription,
            CoreLib = typeof(object).Assembly.Location }));
}
