using System.Text;
using Xunit;

namespace W0lffoXAudioPipeline.Tests;

public sealed class AudioMetadataServiceTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), "W0lffoXAudioPipeline.Tests", Guid.NewGuid().ToString("N"));

    public AudioMetadataServiceTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void WriteAndRead_Wav_PreservesMetadataAndCover()
    {
        string source = Path.Combine(_directory, "source.wav");
        string destination = Path.Combine(_directory, "destination.wav");
        WriteWav(source);
        byte[] cover = PngBytes();

        AudioMetadataService.Write(new AudioSaveRequest(
            source, destination, "Title", "Artist", "Album", "Genre", "Composer",
            3, 2, true, cover, "image/png"));

        var metadata = AudioMetadataService.Read(destination);
        Assert.Equal("Title", metadata.Title);
        Assert.Equal("Artist", metadata.Artist);
        Assert.Equal("Album", metadata.Album);
        Assert.Equal("Genre", metadata.Genre);
        Assert.Equal("Composer", metadata.Composer);
        Assert.Equal(3u, metadata.Track);
        Assert.Equal(2u, metadata.DiscNumber);
        Assert.NotNull(metadata.CoverBytes);
        Assert.Equal(cover, metadata.CoverBytes);
    }

    [Fact]
    public void RepeatedWrite_Wav_KeepsCover()
    {
        string source = Path.Combine(_directory, "source.wav");
        string first = Path.Combine(_directory, "first.wav");
        string second = Path.Combine(_directory, "second.wav");
        WriteWav(source);
        byte[] cover = PngBytes();

        AudioMetadataService.Write(new AudioSaveRequest(
            source, first, "First", "Artist", null, null, null,
            1, 1, true, cover, "image/png"));
        var firstMetadata = AudioMetadataService.Read(first);

        AudioMetadataService.Write(new AudioSaveRequest(
            first, second, "Second", firstMetadata.Artist, firstMetadata.Album,
            firstMetadata.Genre, firstMetadata.Composer, firstMetadata.Track,
            firstMetadata.DiscNumber, false, firstMetadata.CoverBytes,
            firstMetadata.CoverMimeType));

        var secondMetadata = AudioMetadataService.Read(second);
        Assert.Equal("Second", secondMetadata.Title);
        Assert.NotNull(secondMetadata.CoverBytes);
        Assert.Equal(cover, secondMetadata.CoverBytes);
    }

    [FfmpegFact]
    public void Conversion_Mp3ToMp4AndBack_PreservesMetadataAndCover()
    {
        string input = Path.Combine(_directory, "input.mp3");
        string mp4 = Path.Combine(_directory, "output.mp4");
        string mp3 = Path.Combine(_directory, "output.mp3");
        FfmpegTestHelper.CreateMp3(input);
        byte[] cover = PngBytes();

        AudioMetadataService.Write(new AudioSaveRequest(
            input, mp4, "Conversion title", "Artist", "Album", "Genre", "Composer",
            4, 1, true, cover, "image/png"));
        var mp4Metadata = AudioMetadataService.Read(mp4);
        Assert.Equal("Conversion title", mp4Metadata.Title);
        Assert.NotNull(mp4Metadata.CoverBytes);

        AudioMetadataService.Write(new AudioSaveRequest(
            mp4, mp3, mp4Metadata.Title, mp4Metadata.Artist, mp4Metadata.Album,
            mp4Metadata.Genre, mp4Metadata.Composer, mp4Metadata.Track,
            mp4Metadata.DiscNumber, false, mp4Metadata.CoverBytes,
            mp4Metadata.CoverMimeType));
        var mp3Metadata = AudioMetadataService.Read(mp3);
        Assert.Equal("Conversion title", mp3Metadata.Title);
        Assert.NotNull(mp3Metadata.CoverBytes);
        Assert.Equal(cover, mp3Metadata.CoverBytes);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }

    private static byte[] PngBytes() => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    private static void WriteWav(string path)
    {
        const int sampleRate = 8000;
        const int sampleCount = 800;
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + sampleCount * 2);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(sampleCount * 2);
        for (int i = 0; i < sampleCount; i++) writer.Write((short)1000);
    }
}
