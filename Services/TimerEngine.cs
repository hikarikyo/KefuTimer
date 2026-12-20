namespace KefuTimer.Services;

/// <summary>
/// タイマーの現在の動作状態を表します。
/// </summary>
public enum TimerStatus
{
    /// <summary>停止中（初期状態または計測完了後）。</summary>
    Stopped,

    /// <summary>通常のカウントダウンを実行中。</summary>
    Running,

    /// <summary>通常のカウントダウンを一時停止中。</summary>
    Paused,

    /// <summary>時刻超過モードでカウントアップを実行中。</summary>
    OvertimeRunning,

    /// <summary>時刻超過モードでカウントアップを一時停止中。</summary>
    OvertimePaused
}

/// <summary>
/// <see cref="TimerEngine.Tick(bool)"/> の処理結果を表します。
/// </summary>
/// <param name="TimeUpTriggered">このTickで残り時間が0に到達し、終了音を鳴らすべきかどうか。</param>
/// <param name="EnteredOvertime">このTickで時刻超過モードへ移行したかどうか。</param>
/// <param name="Completed">このTickでタイマーが自動停止（通常完了または超過上限到達）したかどうか。</param>
public readonly record struct TimerTickResult(
    bool TimeUpTriggered,
    bool EnteredOvertime,
    bool Completed);

/// <summary>
/// タイマーの計測・状態遷移・時間フォーマット・入力検証を担当するビジネスロジッククラスです。
/// </summary>
public sealed class TimerEngine
{
    /// <summary>既定の初期設定時間（5分）。</summary>
    public static readonly TimeSpan DefaultInitialTime = TimeSpan.FromMinutes(5);

    /// <summary>設定可能な最大分数（99分）。</summary>
    public const int MaxInputMinutes = 99;

    /// <summary>設定可能な最大秒数（59秒）。</summary>
    public const int MaxInputSeconds = 59;

    /// <summary>時刻超過モードで計測可能な最大時間（99分59秒）。</summary>
    public static readonly TimeSpan MaxOvertime = new(0, 99, 59);

    private readonly TimeProvider _timeProvider;
    private long _lastTimestamp;
    private TimeSpan _remainingPrecise;
    private TimeSpan _overtimePrecise;

    /// <summary>
    /// <see cref="TimerEngine"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="timeProvider">経過時間計測に使用する <see cref="TimeProvider"/>。省略時はシステム標準を使用します。</param>
    /// <param name="initialTime">初期設定時間。省略時は5分を使用します。</param>
    public TimerEngine(TimeProvider? timeProvider = null, TimeSpan? initialTime = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        InitialTime = initialTime ?? DefaultInitialTime;
        _remainingPrecise = InitialTime;
        _overtimePrecise = TimeSpan.Zero;
        Status = TimerStatus.Stopped;
    }

    /// <summary>設定されている初期時間を取得します。</summary>
    public TimeSpan InitialTime { get; private set; }

    /// <summary>現在の残り時間（精密値）を取得します。</summary>
    public TimeSpan RemainingTime => _remainingPrecise;

    /// <summary>時刻超過モードでの経過時間（精密値）を取得します。</summary>
    public TimeSpan OvertimeElapsed => _overtimePrecise;

    /// <summary>タイマーの現在の動作状態を取得します。</summary>
    public TimerStatus Status { get; private set; }

    /// <summary>タイマーが動作中（通常カウントダウンまたは超過カウントアップ中）かどうかを取得します。</summary>
    public bool IsRunning => Status is TimerStatus.Running or TimerStatus.OvertimeRunning;

    /// <summary>現在時刻超過状態（動作中または一時停止中）かどうかを取得します。</summary>
    public bool IsOvertime => Status is TimerStatus.OvertimeRunning or TimerStatus.OvertimePaused;

    /// <summary>タスクバー表示用の進捗率（0.0〜1.0）を取得します。</summary>
    public double ProgressValue
    {
        get
        {
            if (IsOvertime)
            {
                return 1.0;
            }

            if (Status == TimerStatus.Stopped || InitialTime <= TimeSpan.Zero)
            {
                return 0.0;
            }

            return Math.Clamp(_remainingPrecise.TotalSeconds / InitialTime.TotalSeconds, 0.0, 1.0);
        }
    }

    /// <summary>
    /// タイマーを開始または再開します。
    /// </summary>
    /// <returns>開始または再開に成功した場合は <c>true</c>、設定時間が0のため開始できなかった場合は <c>false</c>。</returns>
    public bool Start()
    {
        if (IsRunning)
        {
            return true;
        }

        if (Status == TimerStatus.OvertimePaused)
        {
            if (_overtimePrecise >= MaxOvertime)
            {
                return false;
            }

            _lastTimestamp = _timeProvider.GetTimestamp();
            Status = TimerStatus.OvertimeRunning;
            return true;
        }

        if (Status == TimerStatus.Stopped)
        {
            if (InitialTime <= TimeSpan.Zero)
            {
                return false;
            }

            // 完了後の再スタート時は初期時間に自動で戻してから開始する
            if (_remainingPrecise <= TimeSpan.Zero || _overtimePrecise > TimeSpan.Zero)
            {
                _remainingPrecise = InitialTime;
                _overtimePrecise = TimeSpan.Zero;
            }
        }
        else if (Status == TimerStatus.Paused && _remainingPrecise <= TimeSpan.Zero)
        {
            return false;
        }

        _lastTimestamp = _timeProvider.GetTimestamp();
        Status = TimerStatus.Running;
        return true;
    }

    /// <summary>
    /// 実行中のタイマーを一時停止します。
    /// </summary>
    /// <param name="isOvertimeEnabled">現在時刻超過モードが有効かどうか。</param>
    /// <returns>一時停止直前の経過時間反映結果。</returns>
    public TimerTickResult Pause(bool isOvertimeEnabled)
    {
        if (!IsRunning)
        {
            return default;
        }

        // 一時停止する瞬間の経過時間を正確に反映する
        TimerTickResult tickResult = Tick(isOvertimeEnabled);
        if (!IsRunning)
        {
            return tickResult;
        }

        Status = Status == TimerStatus.OvertimeRunning
            ? TimerStatus.OvertimePaused
            : TimerStatus.Paused;

        return tickResult;
    }

    /// <summary>
    /// タイマーを停止し、残り時間を初期設定時間にリセットします。
    /// </summary>
    public void Reset()
    {
        Status = TimerStatus.Stopped;
        _remainingPrecise = InitialTime;
        _overtimePrecise = TimeSpan.Zero;
    }

    /// <summary>
    /// 初期設定時間を変更し、タイマーをリセットします。
    /// </summary>
    /// <param name="duration">新しい設定時間。</param>
    /// <exception cref="InvalidOperationException">タイマー実行中に呼び出された場合。</exception>
    /// <exception cref="ArgumentOutOfRangeException">設定時間が0未満の場合。</exception>
    public void SetInitialTime(TimeSpan duration)
    {
        if (IsRunning)
        {
            throw new InvalidOperationException("タイマー実行中は時間を変更できません。");
        }

        if (duration < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration), "設定時間は0以上である必要があります。");
        }

        InitialTime = duration;
        Reset();
    }

    /// <summary>
    /// 経過時間をタイマー状態へ反映します。
    /// </summary>
    /// <param name="isOvertimeEnabled">時刻超過モードが有効かどうか。</param>
    /// <returns>この更新で発生したイベント情報。</returns>
    public TimerTickResult Tick(bool isOvertimeEnabled)
    {
        if (!IsRunning)
        {
            return default;
        }

        long now = _timeProvider.GetTimestamp();
        TimeSpan elapsed = _timeProvider.GetElapsedTime(_lastTimestamp, now);
        _lastTimestamp = now;

        if (elapsed <= TimeSpan.Zero)
        {
            return default;
        }

        if (Status == TimerStatus.Running)
        {
            _remainingPrecise -= elapsed;
            if (_remainingPrecise > TimeSpan.Zero)
            {
                return default;
            }

            TimeSpan overflow = -_remainingPrecise;
            _remainingPrecise = TimeSpan.Zero;

            if (isOvertimeEnabled)
            {
                _overtimePrecise = overflow >= MaxOvertime ? MaxOvertime : overflow;
                if (_overtimePrecise >= MaxOvertime)
                {
                    Status = TimerStatus.Stopped;
                    return new TimerTickResult(TimeUpTriggered: true, EnteredOvertime: true, Completed: true);
                }

                Status = TimerStatus.OvertimeRunning;
                return new TimerTickResult(TimeUpTriggered: true, EnteredOvertime: true, Completed: false);
            }

            Status = TimerStatus.Stopped;
            return new TimerTickResult(TimeUpTriggered: true, EnteredOvertime: false, Completed: true);
        }

        if (Status == TimerStatus.OvertimeRunning)
        {
            _overtimePrecise += elapsed;
            if (_overtimePrecise >= MaxOvertime)
            {
                _overtimePrecise = MaxOvertime;
                Status = TimerStatus.Stopped;
                return new TimerTickResult(TimeUpTriggered: false, EnteredOvertime: false, Completed: true);
            }
        }

        return default;
    }

    /// <summary>
    /// 画面表示用の時間文字列（例: <c>05:00</c>、<c>60:00</c>、<c>+01:23</c>）を生成します。
    /// 60分以上の時間でも正しく分単位で表示します。
    /// </summary>
    /// <returns>フォーマットされた時間文字列。</returns>
    public string FormatDisplayTime()
    {
        if (IsOvertime || (Status == TimerStatus.Stopped && _overtimePrecise > TimeSpan.Zero))
        {
            int totalOvertimeSeconds = (int)Math.Floor(_overtimePrecise.TotalSeconds);
            return "+" + FormatMinutesAndSeconds(totalOvertimeSeconds);
        }

        int totalRemainingSeconds = _remainingPrecise <= TimeSpan.Zero
            ? 0
            : (int)Math.Ceiling(_remainingPrecise.TotalSeconds);
        return FormatMinutesAndSeconds(totalRemainingSeconds);
    }

    /// <summary>
    /// ユーザー入力の分・秒を検証し、有効な <see cref="TimeSpan"/> を生成します。
    /// </summary>
    /// <param name="minutesText">分の入力文字列。</param>
    /// <param name="secondsText">秒の入力文字列。</param>
    /// <param name="duration">検証に成功した場合の設定時間。</param>
    /// <param name="errorMessage">検証に失敗した場合のエラーメッセージ。</param>
    /// <returns>有効な時間の場合は <c>true</c>、それ以外は <c>false</c>。</returns>
    public static bool TryParseDuration(
        string? minutesText,
        string? secondsText,
        out TimeSpan duration,
        out string errorMessage)
    {
        duration = TimeSpan.Zero;
        errorMessage = string.Empty;

        if (!int.TryParse(minutesText?.Trim(), out int minutes) ||
            !int.TryParse(secondsText?.Trim(), out int seconds))
        {
            errorMessage = "無効な入力です。分と秒には数値を入力してください。";
            return false;
        }

        if (minutes < 0 || minutes > MaxInputMinutes || seconds < 0 || seconds > MaxInputSeconds)
        {
            errorMessage = $"無効な時間です。分は0から{MaxInputMinutes}、秒は0から{MaxInputSeconds}の範囲で入力してください。";
            return false;
        }

        duration = new TimeSpan(0, minutes, seconds);
        return true;
    }

    /// <summary>
    /// 分の値を増減し、有効範囲（0〜<see cref="MaxInputMinutes"/>）に収めます。
    /// </summary>
    /// <param name="currentMinutes">現在の分数。</param>
    /// <param name="delta">増減量。</param>
    /// <returns>調整後の分数。</returns>
    public static int AdjustMinutes(int currentMinutes, int delta)
    {
        return Math.Clamp(currentMinutes + delta, 0, MaxInputMinutes);
    }

    /// <summary>
    /// 秒の値を増減し、繰り上がり・繰り下がりおよび上限・下限（00:00〜99:59）を正しく処理します。
    /// </summary>
    /// <param name="currentMinutes">現在の分数。</param>
    /// <param name="currentSeconds">現在の秒数。</param>
    /// <param name="delta">秒の増減量。</param>
    /// <returns>調整後の（分, 秒）のタプル。</returns>
    public static (int Minutes, int Seconds) AdjustSeconds(int currentMinutes, int currentSeconds, int delta)
    {
        int clampedMinutes = Math.Clamp(currentMinutes, 0, MaxInputMinutes);
        int clampedSeconds = Math.Clamp(currentSeconds, 0, MaxInputSeconds);

        int totalSeconds = (clampedMinutes * 60) + clampedSeconds + delta;
        int maxTotalSeconds = (MaxInputMinutes * 60) + MaxInputSeconds;
        totalSeconds = Math.Clamp(totalSeconds, 0, maxTotalSeconds);

        return (totalSeconds / 60, totalSeconds % 60);
    }

    private static string FormatMinutesAndSeconds(int totalSeconds)
    {
        int clamped = Math.Max(0, totalSeconds);
        int minutes = clamped / 60;
        int seconds = clamped % 60;
        return $"{minutes:D2}:{seconds:D2}";
    }
}
