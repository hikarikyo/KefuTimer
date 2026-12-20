using System.IO;
using KefuTimer.Models;
using KefuTimer.Services;

namespace KefuTimer.Tests;

/// <summary>
/// <see cref="AudioService"/> のファイル読み込み機能の単体テストを提供します。
/// </summary>
public sealed class AudioServiceTests : IDisposable
{
    private readonly string _tempDirectory;

    public AudioServiceTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"KefuTimerTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
    }

    [Fact]
    public void LoadAudioTracks_FiltersSupportedExtensionsAndSortsByFileName()
    {
        File.WriteAllText(Path.Combine(_tempDirectory, "b_track.MP3"), string.Empty);
        File.WriteAllText(Path.Combine(_tempDirectory, "a_track.wav"), string.Empty);
        File.WriteAllText(Path.Combine(_tempDirectory, "c_track.ogg"), string.Empty);
        File.WriteAllText(Path.Combine(_tempDirectory, "ignore.txt"), string.Empty);

        IReadOnlyList<AudioTrack> tracks = AudioService.LoadAudioTracks(_tempDirectory);

        Assert.Equal(3, tracks.Count);
        Assert.Equal("a_track.wav", tracks[0].DisplayName);
        Assert.Equal("b_track.MP3", tracks[1].DisplayName);
        Assert.Equal("c_track.ogg", tracks[2].DisplayName);
    }

    [Fact]
    public void LoadAudioTracks_WhenDirectoryDoesNotExist_ReturnsEmptyList()
    {
        string missingPath = Path.Combine(_tempDirectory, "non_existent");

        IReadOnlyList<AudioTrack> tracks = AudioService.LoadAudioTracks(missingPath);

        Assert.Empty(tracks);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
