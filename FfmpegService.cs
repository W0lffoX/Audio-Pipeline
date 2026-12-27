using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace W0lffoXAudioPipeline
{
    internal static class FfmpegService
    {
        public static void Convert(string inputPath, string outputPath, string outputExtension)
        {
            string executable = ResolveExecutable();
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
            startInfo.ArgumentList.Add("-i");
            startInfo.ArgumentList.Add(inputPath);
            startInfo.ArgumentList.Add("-map");
            startInfo.ArgumentList.Add("0:a:0");
            startInfo.ArgumentList.Add("-vn");
            startInfo.ArgumentList.Add("-sn");
            startInfo.ArgumentList.Add("-dn");
            startInfo.ArgumentList.Add("-map_metadata");
            startInfo.ArgumentList.Add("-1");
            startInfo.ArgumentList.Add("-c:a");
            startInfo.ArgumentList.Add(GetCodec(outputExtension));
            AddQualityArguments(startInfo, outputExtension);
            startInfo.ArgumentList.Add(outputPath);

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Не удалось запустить FFmpeg.");

            Task<string> errorTask = process.StandardError.ReadToEndAsync();
            Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
            process.WaitForExit();
            Task.WaitAll(errorTask, outputTask);

            if (process.ExitCode != 0)
            {
                string details = errorTask.Result.Trim();
                if (details.Length > 4000) details = details[^4000..];
                throw new InvalidOperationException(
                    $"FFmpeg завершился с кодом {process.ExitCode}." +
                    (string.IsNullOrWhiteSpace(details) ? string.Empty : $"\n{details}"));
            }

            if (!File.Exists(outputPath) || new FileInfo(outputPath).Length == 0)
                throw new InvalidOperationException("FFmpeg не создал выходной аудиофайл.");
        }

        private static string GetCodec(string extension) => extension.ToLowerInvariant() switch
        {
            ".mp3" => "libmp3lame",
            ".mp4" or ".m4a" => "aac",
            ".flac" => "flac",
            ".ogg" or ".oga" => "libvorbis",
            ".opus" => "libopus",
            ".wav" => "pcm_s16le",
            ".aiff" or ".aif" => "pcm_s16le",
            _ => throw new NotSupportedException($"Конвертация в {extension} не поддерживается.")
        };

        private static void AddQualityArguments(ProcessStartInfo startInfo, string extension)
        {
            switch (extension.ToLowerInvariant())
            {
                case ".mp3":
                    startInfo.ArgumentList.Add("-q:a");
                    startInfo.ArgumentList.Add("2");
                    break;
                case ".mp4":
                case ".m4a":
                    startInfo.ArgumentList.Add("-b:a");
                    startInfo.ArgumentList.Add("192k");
                    break;
                case ".ogg":
                case ".oga":
                    startInfo.ArgumentList.Add("-q:a");
                    startInfo.ArgumentList.Add("6");
                    break;
                case ".opus":
                    startInfo.ArgumentList.Add("-b:a");
                    startInfo.ArgumentList.Add("128k");
                    break;
            }
        }

        private static string ResolveExecutable()
        {
            string local = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
            if (File.Exists(local)) return local;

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

            throw new FileNotFoundException(
                "FFmpeg не найден. Установите FFmpeg и добавьте ffmpeg.exe в PATH, " +
                "поместите его рядом с программой или укажите путь в переменной W0lffoX_FFMPEG.");
        }
    }
}
