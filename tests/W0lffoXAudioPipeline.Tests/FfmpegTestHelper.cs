using System.Diagnostics;
using Xunit;

namespace W0lffoXAudioPipeline.Tests;

public sealed class FfmpegFactAttribute : FactAttribute
{
    public FfmpegFactAttribute()
    {
        if (!FfmpegTestHelper.IsAvailable)
            Skip = "FFmpeg is not installed or W0lffoX_FFMPEG is not configured.";
    }
}

internal static class FfmpegTestHelper
{
    public static bool IsAvailable => ResolveExecutable() is not null;

    public static void CreateMp3(string outputPath)
    {
        string executable = ResolveExecutable()
            ?? throw new InvalidOperationException("FFmpeg is not available.");

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-hide_banner");
        startInfo.ArgumentList.Add("-loglevel");
        startInfo.ArgumentList.Add("error");
        startInfo.ArgumentList.Add("-y");
        startInfo.ArgumentList.Add("-f");
        startInfo.ArgumentList.Add("lavfi");
        startInfo.ArgumentList.Add("-i");
        startInfo.ArgumentList.Add("sine=frequency=440:duration=1");
        startInfo.ArgumentList.Add("-c:a");
        startInfo.ArgumentList.Add("libmp3lame");
        startInfo.ArgumentList.Add("-q:a");
        startInfo.ArgumentList.Add("2");
        startInfo.ArgumentList.Add(outputPath);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Could not start FFmpeg.");
        Task<string> errorTask = process.StandardError.ReadToEndAsync();
        Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
        process.WaitForExit();
        Task.WaitAll(errorTask, outputTask);

        if (process.ExitCode != 0)
            throw new InvalidOperationException($"FFmpeg failed: {errorTask.Result}");
    }

    private static string? ResolveExecutable()
    {
        string? configured = Environment.GetEnvironmentVariable("W0lffoX_FFMPEG");
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
            return configured;

        string? path = Environment.GetEnvironmentVariable("PATH");
        foreach (string directory in (path ?? string.Empty).Split(
                     Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (string name in new[] { "ffmpeg.exe", "ffmpeg" })
            {
                string candidate = Path.Combine(directory, name);
                if (File.Exists(candidate)) return candidate;
            }
        }

        return null;
    }
}
