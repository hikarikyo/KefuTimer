using KefuTimer.Services;

namespace KefuTimer.Tests;

/// <summary>
/// <see cref="TimerEngine"/> の単体テストを提供します。
/// </summary>
public sealed class TimerEngineTests
{
    /// <summary>
    /// テスト用に時刻を任意に進められる <see cref="TimeProvider"/> 実装です。
    /// </summary>
    private sealed class FakeTimeProvider : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan delta)
        {
            _ticks += delta.Ticks;
        }
    }

    [Fact]
    public void Countdown_ReachesZero_TriggersTimeUpImmediatelyWithoutOneSecondDelay()
    {
        var clock = new FakeTimeProvider();
        var engine = new TimerEngine(clock, TimeSpan.FromSeconds(3));

        Assert.True(engine.Start());
        Assert.Equal("00:03", engine.FormatDisplayTime());

        clock.Advance(TimeSpan.FromSeconds(1));
        TimerTickResult r1 = engine.Tick(isOvertimeEnabled: false);
        Assert.False(r1.TimeUpTriggered);
        Assert.Equal("00:02", engine.FormatDisplayTime());

        clock.Advance(TimeSpan.FromSeconds(1.9));
        TimerTickResult r2 = engine.Tick(isOvertimeEnabled: false);
        Assert.False(r2.TimeUpTriggered);
        Assert.Equal("00:01", engine.FormatDisplayTime());

        // ちょうど3.0秒経過した瞬間に終了音＆停止になること
        clock.Advance(TimeSpan.FromSeconds(0.1));
        TimerTickResult r3 = engine.Tick(isOvertimeEnabled: false);
        Assert.True(r3.TimeUpTriggered);
        Assert.False(r3.EnteredOvertime);
        Assert.True(r3.Completed);
        Assert.Equal(TimerStatus.Stopped, engine.Status);
        Assert.Equal("00:00", engine.FormatDisplayTime());
        Assert.Equal(0.0, engine.ProgressValue);
    }

    [Fact]
    public void OvertimeMode_TransitionsImmediatelyAndStopsAtMaxOvertime()
    {
        var clock = new FakeTimeProvider();
        var engine = new TimerEngine(clock, TimeSpan.FromSeconds(2));

        Assert.True(engine.Start());

        // ちょうど2.0秒で時刻超過モードへ移行すること
        clock.Advance(TimeSpan.FromSeconds(2));
        TimerTickResult transition = engine.Tick(isOvertimeEnabled: true);
        Assert.True(transition.TimeUpTriggered);
        Assert.True(transition.EnteredOvertime);
        Assert.False(transition.Completed);
        Assert.Equal(TimerStatus.OvertimeRunning, engine.Status);
        Assert.Equal("+00:00", engine.FormatDisplayTime());
        Assert.Equal(1.0, engine.ProgressValue);

        // 1秒超過
        clock.Advance(TimeSpan.FromSeconds(1));
        engine.Tick(isOvertimeEnabled: true);
        Assert.Equal("+00:01", engine.FormatDisplayTime());

        // 60分超過しても 00:00 に折り返されず +60:00 と表示されること
        clock.Advance(TimeSpan.FromMinutes(59) + TimeSpan.FromSeconds(59));
        engine.Tick(isOvertimeEnabled: true);
        Assert.Equal("+60:00", engine.FormatDisplayTime());

        // 最大99分59秒で自動停止すること
        clock.Advance(TimeSpan.FromMinutes(39) + TimeSpan.FromSeconds(59));
        TimerTickResult limitResult = engine.Tick(isOvertimeEnabled: true);
        Assert.False(limitResult.TimeUpTriggered);
        Assert.True(limitResult.Completed);
        Assert.Equal(TimerStatus.Stopped, engine.Status);
        Assert.Equal("+99:59", engine.FormatDisplayTime());
    }

    [Theory]
    [InlineData(60, 0, "60:00")]
    [InlineData(75, 30, "75:30")]
    [InlineData(99, 59, "99:59")]
    public void FormatDisplayTime_OverSixtyMinutes_DisplaysTotalMinutesCorrectly(int minutes, int seconds, string expected)
    {
        var engine = new TimerEngine(new FakeTimeProvider(), new TimeSpan(0, minutes, seconds));
        Assert.Equal(expected, engine.FormatDisplayTime());
    }

    [Fact]
    public void PauseAndResume_DoesNotCountElapsedTimeWhilePaused()
    {
        var clock = new FakeTimeProvider();
        var engine = new TimerEngine(clock, TimeSpan.FromSeconds(10));

        engine.Start();
        clock.Advance(TimeSpan.FromSeconds(4));
        engine.Pause(isOvertimeEnabled: false);

        Assert.Equal(TimerStatus.Paused, engine.Status);
        Assert.Equal("00:06", engine.FormatDisplayTime());

        // 一時停止中に時間が経過しても残り時間は減らない
        clock.Advance(TimeSpan.FromSeconds(30));
        engine.Tick(isOvertimeEnabled: false);
        Assert.Equal("00:06", engine.FormatDisplayTime());

        // 再開後に残り6秒が正確に計測される
        Assert.True(engine.Start());
        Assert.Equal(TimerStatus.Running, engine.Status);
        clock.Advance(TimeSpan.FromSeconds(6));
        TimerTickResult completed = engine.Tick(isOvertimeEnabled: false);
        Assert.True(completed.TimeUpTriggered);
        Assert.True(completed.Completed);
        Assert.Equal("00:00", engine.FormatDisplayTime());
    }

    [Fact]
    public void Start_AfterCompletion_ResetsToInitialTimeAutomatically()
    {
        var clock = new FakeTimeProvider();
        var engine = new TimerEngine(clock, TimeSpan.FromSeconds(5));

        engine.Start();
        clock.Advance(TimeSpan.FromSeconds(5));
        engine.Tick(isOvertimeEnabled: false);
        Assert.Equal(TimerStatus.Stopped, engine.Status);
        Assert.Equal("00:00", engine.FormatDisplayTime());

        // 完了後に再度開始すると初期時間5秒から再計測される
        Assert.True(engine.Start());
        Assert.Equal(TimerStatus.Running, engine.Status);
        Assert.Equal("00:05", engine.FormatDisplayTime());
    }

    [Fact]
    public void Start_WhenInitialTimeIsZero_ReturnsFalse()
    {
        var engine = new TimerEngine(new FakeTimeProvider(), TimeSpan.Zero);

        Assert.False(engine.Start());
        Assert.Equal(TimerStatus.Stopped, engine.Status);
    }

    [Fact]
    public void SetInitialTime_WhileRunning_ThrowsInvalidOperationException()
    {
        var engine = new TimerEngine(new FakeTimeProvider(), TimeSpan.FromMinutes(1));
        engine.Start();

        Assert.Throws<InvalidOperationException>(() => engine.SetInitialTime(TimeSpan.FromMinutes(3)));
    }

    [Theory]
    [InlineData(0, 0, -1, 0, 0)]
    [InlineData(1, 0, -1, 0, 59)]
    [InlineData(0, 59, 1, 1, 0)]
    [InlineData(99, 59, 1, 99, 59)]
    [InlineData(5, 30, -1, 5, 29)]
    public void AdjustSeconds_HandlesBorrowCarryAndBounds(
        int currentMinutes,
        int currentSeconds,
        int delta,
        int expectedMinutes,
        int expectedSeconds)
    {
        (int minutes, int seconds) = TimerEngine.AdjustSeconds(currentMinutes, currentSeconds, delta);
        Assert.Equal(expectedMinutes, minutes);
        Assert.Equal(expectedSeconds, seconds);
    }

    [Theory]
    [InlineData(0, -1, 0)]
    [InlineData(99, 1, 99)]
    [InlineData(5, 1, 6)]
    public void AdjustMinutes_ClampsWithinValidRange(int currentMinutes, int delta, int expected)
    {
        Assert.Equal(expected, TimerEngine.AdjustMinutes(currentMinutes, delta));
    }

    [Theory]
    [InlineData("05", "30", true, 5, 30)]
    [InlineData("99", "59", true, 99, 59)]
    [InlineData("00", "00", true, 0, 0)]
    [InlineData("100", "00", false, 0, 0)]
    [InlineData("-1", "00", false, 0, 0)]
    [InlineData("05", "60", false, 0, 0)]
    [InlineData("abc", "00", false, 0, 0)]
    [InlineData("", "", false, 0, 0)]
    public void TryParseDuration_ValidatesInputsProperly(
        string minutesText,
        string secondsText,
        bool expectedSuccess,
        int expectedMinutes,
        int expectedSeconds)
    {
        bool actual = TimerEngine.TryParseDuration(minutesText, secondsText, out TimeSpan duration, out string errorMessage);

        Assert.Equal(expectedSuccess, actual);
        if (expectedSuccess)
        {
            Assert.Equal(new TimeSpan(0, expectedMinutes, expectedSeconds), duration);
            Assert.Equal(string.Empty, errorMessage);
        }
        else
        {
            Assert.NotEmpty(errorMessage);
        }
    }
}
