using System.Diagnostics;

namespace FrameForge.Infrastructure;

internal static class ChildProcessEnvironment
{
    public static void Apply(ProcessStartInfo startInfo)
    {
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        startInfo.Environment["DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE"] = "true";
        startInfo.Environment["DOTNET_GENERATE_ASPNET_CERTIFICATE"] = "false";
        startInfo.Environment["DOTNET_ADD_GLOBAL_TOOLS_TO_PATH"] = "false";
        if (Path.IsPathFullyQualified(startInfo.FileName)
            && Path.GetFileName(startInfo.FileName) is "dotnet" or "node")
        {
            var directory = Path.GetDirectoryName(startInfo.FileName)!;
            startInfo.Environment.TryGetValue("PATH", out var path);
            startInfo.Environment["PATH"] = string.IsNullOrEmpty(path)
                ? directory
                : directory + Path.PathSeparator + path;
        }
    }
}
