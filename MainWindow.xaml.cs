using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using KefuTimer.Models;
using KefuTimer.Services;

namespace KefuTimer;

/// <summary>
/// けふタイマーのメインウィンドウを表します。
/// </summary>
public partial class MainWindow : Window
{
    private static readonly TimeSpan UiTickInterval = TimeSpan.FromMilliseconds(100);

    private readonly DispatcherTimer _dispatcherTimer;
    private readonly TimerEngine _timerEngine;
    private readonly AudioService _audioService;

    /// <summary>
    /// <see cref="MainWindow"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    public MainWindow()
    {
        InitializeComponent();

        _timerEngine = new TimerEngine();
        _audioService = new AudioService();
        _audioService.AudioPlaybackFailed += AudioService_AudioPlaybackFailed;

        _dispatcherTimer = new DispatcherTimer
        {
            Interval = UiTickInterval
        };
        _dispatcherTimer.Tick += DispatcherTimer_Tick;

        Closing += MainWindow_Closing;

        LoadAndBindAudioFiles();
        SyncUiState();
    }

    private void LoadAndBindAudioFiles()
    {
        string baseDirectory = AppContext.BaseDirectory;

        // BGMファイル一覧を読み込んでComboBoxにバインド（SelectedIndex設定時にSelectionChangedで自動読み込み）
        string bgmDirectory = Path.Combine(baseDirectory, "Music", "BGM");
        IReadOnlyList<AudioTrack> bgmTracks = AudioService.LoadAudioTracks(bgmDirectory);
        BGMComboBox.ItemsSource = bgmTracks;
        if (bgmTracks.Count > 0)
        {
            BGMComboBox.SelectedIndex = 0;
        }

        // 終了音ファイル一覧を読み込んでComboBoxにバインド
        string chimeDirectory = Path.Combine(baseDirectory, "Music", "CHIME");
        IReadOnlyList<AudioTrack> chimeTracks = AudioService.LoadAudioTracks(chimeDirectory);
        TimeUpComboBox.ItemsSource = chimeTracks;
        if (chimeTracks.Count > 0)
        {
            TimeUpComboBox.SelectedIndex = 0;
        }
    }

    private void BGMComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (BGMComboBox.SelectedItem is AudioTrack selectedTrack)
        {
            bool shouldPlayImmediately = _timerEngine.Status == TimerStatus.Running;
            _audioService.SelectBgm(selectedTrack, shouldPlayImmediately);
        }
    }

    private void TimeUpComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TimeUpComboBox.SelectedItem is AudioTrack selectedTrack)
        {
            _audioService.SelectChime(selectedTrack);
        }
    }

    private void AudioService_AudioPlaybackFailed(object? sender, string message)
    {
        Dispatcher.BeginInvoke(() =>
        {
            MessageBox.Show(this, message, "けふタイマー", MessageBoxButton.OK, MessageBoxImage.Warning);
        });
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        _dispatcherTimer.Stop();
        _dispatcherTimer.Tick -= DispatcherTimer_Tick;
        _audioService.AudioPlaybackFailed -= AudioService_AudioPlaybackFailed;
        _audioService.Dispose();
    }

    private void DispatcherTimer_Tick(object? sender, EventArgs e)
    {
        bool isOvertimeEnabled = OvertimeModeCheckBox.IsChecked == true;
        TimerTickResult result = _timerEngine.Tick(isOvertimeEnabled);
        HandleTickResult(result);
        SyncUiState();
    }

    private void HandleTickResult(TimerTickResult result)
    {
        if (result.TimeUpTriggered)
        {
            _audioService.PlayTimeUpSound();
        }

        if (result.EnteredOvertime)
        {
            // 時刻超過モードへ移行したタイミングでBGMを停止する
            _audioService.StopBgm();
        }

        if (result.Completed)
        {
            _dispatcherTimer.Stop();
            _audioService.StopBgm();
        }
    }

    private void StartPauseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_timerEngine.IsRunning)
        {
            bool isOvertimeEnabled = OvertimeModeCheckBox.IsChecked == true;
            TimerTickResult result = _timerEngine.Pause(isOvertimeEnabled);
            _dispatcherTimer.Stop();
            _audioService.PauseBgm();
            HandleTickResult(result);
        }
        else
        {
            if (!_timerEngine.Start())
            {
                return;
            }

            _dispatcherTimer.Start();
            if (_timerEngine.Status == TimerStatus.Running)
            {
                _audioService.PlayBgm();
            }
        }

        SyncUiState();
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        ResetTimer();
    }

    private void SetTimeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_timerEngine.IsRunning)
        {
            MessageBox.Show(this, "タイマー実行中は時間を変更できません。", "けふタイマー", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (TimerEngine.TryParseDuration(MinutesInput.Text, SecondsInput.Text, out TimeSpan duration, out string errorMessage))
        {
            ApplyNewInitialTime(duration);
        }
        else
        {
            MessageBox.Show(this, errorMessage, "けふタイマー", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void PresetButton_Click(object sender, RoutedEventArgs e)
    {
        if (_timerEngine.IsRunning)
        {
            MessageBox.Show(this, "タイマー実行中は時間を変更できません。", "けふタイマー", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (sender is Button { Tag: not null } button &&
            int.TryParse(button.Tag.ToString(), out int minutes))
        {
            TimeSpan duration = TimeSpan.FromMinutes(minutes);
            MinutesInput.Text = minutes.ToString("D2");
            SecondsInput.Text = "00";
            ApplyNewInitialTime(duration);
        }
    }

    private void ApplyNewInitialTime(TimeSpan duration)
    {
        _dispatcherTimer.Stop();
        _audioService.StopBgm();
        _timerEngine.SetInitialTime(duration);
        SyncUiState();
    }

    private void ResetTimer()
    {
        _dispatcherTimer.Stop();
        _audioService.StopBgm();
        _timerEngine.Reset();
        SyncUiState();
    }

    private void SyncUiState()
    {
        TimerDisplay.Text = _timerEngine.FormatDisplayTime();

        bool isOvertimeDisplay = _timerEngine.IsOvertime ||
            (_timerEngine.Status == TimerStatus.Stopped && _timerEngine.OvertimeElapsed > TimeSpan.Zero);
        TimerDisplay.Foreground = isOvertimeDisplay ? Brushes.Red : SystemColors.ControlTextBrush;

        StartPauseButton.Content = _timerEngine.IsRunning ? "一時停止" : "開始";
        TimeSettingsPanel.IsEnabled = !_timerEngine.IsRunning;

        taskbarItemInfo.ProgressState = _timerEngine.Status switch
        {
            TimerStatus.Running => TaskbarItemProgressState.Normal,
            TimerStatus.Paused => TaskbarItemProgressState.Paused,
            TimerStatus.OvertimeRunning => TaskbarItemProgressState.Error,
            TimerStatus.OvertimePaused => TaskbarItemProgressState.Paused,
            _ => TaskbarItemProgressState.None
        };
        taskbarItemInfo.ProgressValue = _timerEngine.ProgressValue;
    }

    private void UpdateMinutes(int delta)
    {
        int currentMinutes = int.TryParse(MinutesInput.Text, out int parsed) ? parsed : 0;
        int updatedMinutes = TimerEngine.AdjustMinutes(currentMinutes, delta);
        MinutesInput.Text = updatedMinutes.ToString("D2");
    }

    private void UpdateSeconds(int delta)
    {
        int currentMinutes = int.TryParse(MinutesInput.Text, out int parsedMinutes) ? parsedMinutes : 0;
        int currentSeconds = int.TryParse(SecondsInput.Text, out int parsedSeconds) ? parsedSeconds : 0;
        (int updatedMinutes, int updatedSeconds) = TimerEngine.AdjustSeconds(currentMinutes, currentSeconds, delta);
        MinutesInput.Text = updatedMinutes.ToString("D2");
        SecondsInput.Text = updatedSeconds.ToString("D2");
    }

    private void MinutesIncrement_Click(object sender, RoutedEventArgs e) => UpdateMinutes(1);
    private void MinutesDecrement_Click(object sender, RoutedEventArgs e) => UpdateMinutes(-1);
    private void SecondsIncrement_Click(object sender, RoutedEventArgs e) => UpdateSeconds(1);
    private void SecondsDecrement_Click(object sender, RoutedEventArgs e) => UpdateSeconds(-1);

    private void AlwaysOnTopCheckBox_Checked(object sender, RoutedEventArgs e)
    {
        Topmost = true;
    }

    private void AlwaysOnTopCheckBox_Unchecked(object sender, RoutedEventArgs e)
    {
        Topmost = false;
    }

    private void MuteBGMCheckBox_Checked(object sender, RoutedEventArgs e)
    {
        _audioService.IsBgmMuted = true;
    }

    private void MuteBGMCheckBox_Unchecked(object sender, RoutedEventArgs e)
    {
        _audioService.IsBgmMuted = false;
    }
}
