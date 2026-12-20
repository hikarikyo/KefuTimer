using System.IO;
using System.Media;
using System.Windows.Media;
using KefuTimer.Models;

namespace KefuTimer.Services;

/// <summary>
/// BGMおよびタイマー終了音（チャイム）のファイル読み込みと再生制御を行うサービスです。
/// </summary>
public sealed class AudioService : IDisposable
{
    private static readonly string[] SupportedExtensions = [".mp3", ".wav", ".ogg"];

    private readonly MediaPlayer _bgmPlayer;
    private readonly MediaPlayer _chimePlayer;
    private bool _isBgmPlaying;
    private bool _isBgmMuted;
    private bool _hasBgmSource;
    private bool _hasChimeSource;
    private bool _disposed;

    /// <summary>
    /// 音声ファイルの読み込みまたは再生に失敗した際に発生します。
    /// </summary>
    public event EventHandler<string>? AudioPlaybackFailed;

    /// <summary>
    /// <see cref="AudioService"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    public AudioService()
    {
        _bgmPlayer = new MediaPlayer();
        _bgmPlayer.MediaEnded += BgmPlayer_MediaEnded;
        _bgmPlayer.MediaFailed += BgmPlayer_MediaFailed;

        _chimePlayer = new MediaPlayer();
        _chimePlayer.MediaFailed += ChimePlayer_MediaFailed;
    }

    /// <summary>
    /// BGMのミュート状態を取得または設定します。
    /// </summary>
    public bool IsBgmMuted
    {
        get => _isBgmMuted;
        set
        {
            _isBgmMuted = value;
            if (!_disposed)
            {
                _bgmPlayer.IsMuted = value;
            }
        }
    }

    /// <summary>
    /// 指定されたディレクトリから対応形式の音声ファイル一覧を読み込みます。
    /// </summary>
    /// <param name="directoryPath">検索対象のディレクトリパス。</param>
    /// <returns>ファイル名順にソートされた音声トラックの一覧。</returns>
    public static IReadOnlyList<AudioTrack> LoadAudioTracks(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
        {
            return Array.Empty<AudioTrack>();
        }

        try
        {
            return Directory.EnumerateFiles(directoryPath, "*.*", SearchOption.TopDirectoryOnly)
                .Where(IsSupportedAudioFile)
                .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                .Select(path => new AudioTrack(Path.GetFileName(path), path))
                .ToList();
        }
        catch (IOException)
        {
            return Array.Empty<AudioTrack>();
        }
        catch (UnauthorizedAccessException)
        {
            return Array.Empty<AudioTrack>();
        }
    }

    /// <summary>
    /// BGMトラックを選択します。
    /// </summary>
    /// <param name="track">選択するBGMトラック。</param>
    /// <param name="playImmediately">選択後に即座に再生を開始する場合は <c>true</c>。</param>
    public void SelectBgm(AudioTrack? track, bool playImmediately)
    {
        if (_disposed)
        {
            return;
        }

        if (track is null || !File.Exists(track.FilePath))
        {
            _hasBgmSource = false;
            _isBgmPlaying = false;
            _bgmPlayer.Stop();
            return;
        }

        _bgmPlayer.Open(new Uri(track.FilePath, UriKind.Absolute));
        _bgmPlayer.IsMuted = _isBgmMuted;
        _hasBgmSource = true;

        if (playImmediately)
        {
            _isBgmPlaying = true;
            _bgmPlayer.Play();
        }
        else
        {
            _isBgmPlaying = false;
        }
    }

    /// <summary>
    /// 終了音（チャイム）トラックを選択します。
    /// </summary>
    /// <param name="track">選択する終了音トラック。</param>
    public void SelectChime(AudioTrack? track)
    {
        if (_disposed)
        {
            return;
        }

        if (track is null || !File.Exists(track.FilePath))
        {
            _hasChimeSource = false;
            _chimePlayer.Stop();
            return;
        }

        _chimePlayer.Open(new Uri(track.FilePath, UriKind.Absolute));
        _hasChimeSource = true;
    }

    /// <summary>
    /// BGMの再生を開始または再開します。
    /// </summary>
    public void PlayBgm()
    {
        if (_disposed || !_hasBgmSource)
        {
            return;
        }

        _isBgmPlaying = true;
        _bgmPlayer.IsMuted = _isBgmMuted;
        _bgmPlayer.Play();
    }

    /// <summary>
    /// BGMを一時停止します。
    /// </summary>
    public void PauseBgm()
    {
        if (_disposed)
        {
            return;
        }

        _isBgmPlaying = false;
        if (_hasBgmSource)
        {
            _bgmPlayer.Pause();
        }
    }

    /// <summary>
    /// BGMを停止し、再生位置を先頭に戻します。
    /// </summary>
    public void StopBgm()
    {
        if (_disposed)
        {
            return;
        }

        _isBgmPlaying = false;
        if (_hasBgmSource)
        {
            _bgmPlayer.Stop();
        }
    }

    /// <summary>
    /// タイマー終了音を再生します。音声ファイルが未設定の場合はシステム音を鳴らします。
    /// </summary>
    public void PlayTimeUpSound()
    {
        if (_disposed)
        {
            return;
        }

        if (_hasChimeSource && _chimePlayer.Source is not null)
        {
            _chimePlayer.Stop();
            _chimePlayer.Position = TimeSpan.Zero;
            _chimePlayer.Play();
        }
        else
        {
            SystemSounds.Exclamation.Play();
        }
    }

    /// <summary>
    /// 使用しているメディアプレイヤーのリソースを解放します。
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _isBgmPlaying = false;

        _bgmPlayer.MediaEnded -= BgmPlayer_MediaEnded;
        _bgmPlayer.MediaFailed -= BgmPlayer_MediaFailed;
        _chimePlayer.MediaFailed -= ChimePlayer_MediaFailed;

        _bgmPlayer.Stop();
        _bgmPlayer.Close();
        _chimePlayer.Stop();
        _chimePlayer.Close();
    }

    private static bool IsSupportedAudioFile(string filePath)
    {
        string extension = Path.GetExtension(filePath);
        return SupportedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    private void BgmPlayer_MediaEnded(object? sender, EventArgs e)
    {
        if (_disposed || !_isBgmPlaying || !_hasBgmSource)
        {
            return;
        }

        _bgmPlayer.Position = TimeSpan.Zero;
        _bgmPlayer.Play();
    }

    private void BgmPlayer_MediaFailed(object? sender, ExceptionEventArgs e)
    {
        _isBgmPlaying = false;
        string reason = e.ErrorException?.Message ?? "不明なエラーが発生しました。";
        AudioPlaybackFailed?.Invoke(this, $"BGMの再生に失敗しました: {reason}");
    }

    private void ChimePlayer_MediaFailed(object? sender, ExceptionEventArgs e)
    {
        _hasChimeSource = false;
        string reason = e.ErrorException?.Message ?? "不明なエラーが発生しました。";
        AudioPlaybackFailed?.Invoke(this, $"終了音の再生に失敗しました: {reason}");
    }
}
