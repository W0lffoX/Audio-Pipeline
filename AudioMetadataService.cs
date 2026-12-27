using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TagLibSharp2.Aiff;
using TagLibSharp2.Core;
using TagLibSharp2.Id3.Id3v2.Frames;
using TagLibSharp2.Mp4;
using TagLibSharp2.Mpeg;
using TagLibSharp2.Ogg;
using TagLibSharp2.Riff;
using TagLibSharp2.Xiph;

namespace W0lffoXAudioPipeline
{
    public sealed record AudioMetadata(
        string? Title,
        string? Artist,
        string? Album,
        string? Genre,
        string? Composer,
        uint? Track,
        uint? DiscNumber,
        byte[]? CoverBytes,
        string? CoverMimeType,
        bool SupportsWrite,
        bool SupportsCoverWrite,
        string? CompatibilityNote);

    public sealed record AudioSaveRequest(
        string InputPath,
        string DestinationPath,
        string? Title,
        string? Artist,
        string? Album,
        string? Genre,
        string? Composer,
        uint? Track,
        uint? DiscNumber,
        bool CoverModified,
        byte[]? CoverBytes,
        string? CoverMimeType);

    public static class AudioMetadataService
    {
        public static readonly string[] SupportedExtensions =
        [
            ".mp3", ".flac", ".ogg", ".oga", ".opus", ".m4a", ".mp4", ".wav", ".aiff", ".aif"
        ];

        public static string FileDialogFilter =>
            "Аудиофайлы (*.mp3;*.flac;*.ogg;*.oga;*.opus;*.m4a;*.mp4;*.wav;*.aiff;*.aif)|*.mp3;*.flac;*.ogg;*.oga;*.opus;*.m4a;*.mp4;*.wav;*.aiff;*.aif|" +
            "MP3 (*.mp3)|*.mp3|" +
            "FLAC (*.flac)|*.flac|" +
            "OGG (*.ogg;*.oga)|*.ogg;*.oga|" +
            "Opus (*.opus)|*.opus|" +
            "M4A (*.m4a)|*.m4a|" +
            "MP4 (*.mp4)|*.mp4|" +
            "WAV (*.wav)|*.wav|" +
            "AIFF (*.aiff;*.aif)|*.aiff;*.aif";

        public static bool IsSupportedAudio(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return Array.IndexOf(SupportedExtensions, ext) >= 0;
        }

        public static string GetDefaultOutputPath(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            string dir = Path.GetDirectoryName(path) ?? string.Empty;
            string name = Path.GetFileNameWithoutExtension(path);
            return Path.Combine(dir, name + "_tagged" + ext);
        }

        public static string GetCompatibilityNote(string ext) => ext.ToLowerInvariant() switch
        {
            ".mp3" => "MP3: метаданные и обложки через TagLibSharp2.",
            ".flac" => "FLAC: метаданные и обложки через TagLibSharp2.",
            ".ogg" or ".oga" or ".opus" => "Ogg: метаданные и обложки через TagLibSharp2.",
            ".m4a" or ".mp4" => "MP4: метаданные и обложки через TagLibSharp2.",
            ".wav" => "WAV: метаданные и обложки через TagLibSharp2.",
            ".aiff" or ".aif" => "AIFF: метаданные и обложки через TagLibSharp2.",
            _ => "Формат не поддерживается."
        };

        public static AudioMetadata Read(string path)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("Аудиофайл не найден.", path);

            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (!IsSupportedAudio(path))
                throw new NotSupportedException($"Формат {ext} не поддерживается.");

            var result = MediaFile.Read(path);
            if (!result.IsSuccess || result.File is null)
                throw new InvalidOperationException(result.Error ?? "Не удалось открыть аудиофайл.");

            var file = (IMediaFile)result.File;
            var tag = result.Tag ?? file.Tag;
            if (tag is null)
                throw new NotSupportedException("В этом файле не найдено поддерживаемое хранилище метаданных.");

            var picture = tag.Pictures?.FirstOrDefault(p => p.PictureType == PictureType.FrontCover)
                ?? tag.Pictures?.FirstOrDefault();

            return new AudioMetadata(
                tag.Title,
                tag.Artist,
                tag.Album,
                tag.Genre,
                tag.Composer,
                tag.Track,
                tag.DiscNumber,
                picture is null ? null : ExtractPictureBytes(picture),
                picture?.MimeType,
                SupportsWrite: true,
                SupportsCoverWrite: true,
                CompatibilityNote: GetCompatibilityNote(ext));
        }

        private static byte[]? ExtractPictureBytes(IPicture pic)
        {
            var type = pic.GetType();
            var prop = type.GetProperty("PictureData")
                ?? type.GetProperty("Data")
                ?? type.GetProperty("Bytes");

            object? val = prop?.GetValue(pic);
            if (val is byte[] bytes)
                return bytes;

            if (val != null)
            {
                var toArray = val.GetType().GetMethod("ToArray", Type.EmptyTypes);
                if (toArray?.Invoke(val, null) is byte[] arr)
                    return arr;
            }

            return null;
        }

        public static void Write(AudioSaveRequest req)
        {
            if (!File.Exists(req.InputPath))
                throw new FileNotFoundException("Исходный аудиофайл не найден.", req.InputPath);
            if (!IsSupportedAudio(req.InputPath))
                throw new NotSupportedException("Исходный формат не поддерживается.");
            if (!IsSupportedAudio(req.DestinationPath))
                throw new NotSupportedException("Формат назначения не поддерживается.");

            string sourcePath = Path.GetFullPath(req.InputPath);
            string destinationPath = Path.GetFullPath(req.DestinationPath);
            if (string.Equals(sourcePath, destinationPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Путь сохранения совпадает с исходным — выберите другой файл.");

            string sourceExt = Path.GetExtension(sourcePath).ToLowerInvariant();
            string destinationExt = Path.GetExtension(destinationPath).ToLowerInvariant();
            string? tempPath = null;

            try
            {
                tempPath = GetTemporaryPath(destinationPath, destinationExt);

                if (sourceExt == destinationExt)
                {
                    File.Copy(sourcePath, tempPath, true);
                }
                else
                {
                    FfmpegService.Convert(sourcePath, tempPath, destinationExt);
                    // При конвертации обложка всегда переносится из текущего состояния UI,
                    // даже если пользователь её не менял вручную.
                    req = req with { CoverModified = true };
                }

                ApplyMetadataAndSave(tempPath, req);
                File.Move(tempPath, destinationPath, true);
            }
            finally
            {
                if (tempPath is not null && File.Exists(tempPath))
                    File.Delete(tempPath);
            }
        }

        private static string GetTemporaryPath(string destinationPath, string extension)
        {
            string directory = Path.GetDirectoryName(destinationPath) ?? Directory.GetCurrentDirectory();
            Directory.CreateDirectory(directory);
            return Path.Combine(directory, $".w0lffox-{Guid.NewGuid():N}{extension}");
        }

        private static void ApplyMetadataAndSave(string path, AudioSaveRequest req)
        {
            var result = MediaFile.Read(path);
            if (!result.IsSuccess || result.File is null)
                throw new InvalidOperationException(result.Error ?? "Не удалось открыть файл для записи метаданных.");

            var file = (IMediaFile)result.File;
            var tag = result.Tag ?? file.Tag;
            if (tag is null)
                throw new NotSupportedException("В целевом файле не найдено поддерживаемое хранилище метаданных.");

            tag.Title = req.Title;
            tag.Artist = req.Artist;
            tag.Album = req.Album;
            tag.Genre = req.Genre;
            tag.Composer = req.Composer;
            tag.Track = req.Track;
            tag.DiscNumber = req.DiscNumber;

            if (req.CoverModified)
            {
                tag.Pictures = Array.Empty<IPicture>();
                if (req.CoverBytes is { Length: > 0 })
                {
                    var picture = CreatePicture(file, req);
                    if (picture is not null)
                        tag.Pictures = new[] { picture };
                }
            }

            SaveInPlace(file);
        }

        private static IPicture? CreatePicture(IMediaFile file, AudioSaveRequest req)
        {
            if (req.CoverBytes is not { Length: > 0 }) return null;

            if (file is Mp4File)
            {
                bool isJpeg = string.Equals(req.CoverMimeType, "image/jpeg", StringComparison.OrdinalIgnoreCase);
                return new Mp4Picture(req.CoverBytes, isJpeg);
            }

            if (file is Mp3File or WavFile or AiffFile)
            {
                return new PictureFrame(
                    req.CoverMimeType ?? "image/jpeg",
                    PictureType.FrontCover,
                    "Album Art",
                    req.CoverBytes);
            }

            return FlacPicture.FromBytes(req.CoverBytes, PictureType.FrontCover, "Album Art");
        }

        private static void SaveInPlace(IMediaFile file)
        {
            object? saveResult = file switch
            {
                Mp3File mp3 => mp3.SaveToFile(),
                Mp4File mp4 => mp4.SaveToFile(),
                FlacFile flac => flac.SaveToFile(),
                OggVorbisFile ogg => ogg.SaveToFile(),
                OggOpusFile opus => opus.SaveToFile(),
                WavFile wav => wav.SaveToFile(),
                AiffFile aiff => aiff.SaveToFile(),
                _ => throw new NotSupportedException("Библиотека не умеет сохранять метаданные для этого формата.")
            };

            EnsureSaveSucceeded(saveResult);
        }

        private static void EnsureSaveSucceeded(object? saveResult)
        {
            if (saveResult is null) return;
            if (saveResult is bool success && !success)
                throw new InvalidOperationException("Не удалось сохранить метаданные.");

            var type = saveResult.GetType();
            if (type.GetProperty("IsSuccess")?.GetValue(saveResult) is bool isSuccess && !isSuccess)
            {
                string? error = type.GetProperty("Error")?.GetValue(saveResult) as string;
                throw new InvalidOperationException(error ?? "Не удалось сохранить метаданные.");
            }
        }
    }
}
