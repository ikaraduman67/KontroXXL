using KontroXXL.Core.Session;

namespace KontroXXL.Core.Tests.Session;

public class PrepareForSleepParserTests
{
    // gdbus monitor'un gercek cikti bicimi (bu makinede olculdu).
    const string Going =
        "/org/freedesktop/login1: org.freedesktop.login1.Manager.PrepareForSleep (true,)";
    const string Woke =
        "/org/freedesktop/login1: org.freedesktop.login1.Manager.PrepareForSleep (false,)";

    [Fact]
    public void Reads_the_going_to_sleep_signal()
        => Assert.Equal(SleepSignal.GoingToSleep, PrepareForSleepParser.Parse(Going));

    [Fact]
    public void Reads_the_wake_up_signal()
        => Assert.Equal(SleepSignal.WokeUp, PrepareForSleepParser.Parse(Woke));

    [Fact]
    public void Ignores_other_login1_signals()
        => Assert.Equal(SleepSignal.None, PrepareForSleepParser.Parse(
            "/org/freedesktop/login1: org.freedesktop.login1.Manager.PrepareForShutdown (true,)"));

    [Fact]
    public void Ignores_the_monitor_banner()
        => Assert.Equal(SleepSignal.None, PrepareForSleepParser.Parse(
            "Monitoring signals from all objects owned by org.freedesktop.login1"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Ignores_empty_input(string? line)
        => Assert.Equal(SleepSignal.None, PrepareForSleepParser.Parse(line));

    /// <summary>
    /// Faz L1'in zayif noktasi: karar SATIRIN TAMAMINA bakiyordu. Gonderen adinda
    /// gecen bir "true" kelimesi "uykuya gidiliyor" sanilirdi.
    /// </summary>
    [Fact]
    public void Only_the_argument_after_the_member_name_decides()
    {
        string line = "/org/freedesktop/login1/session/true: " +
                      "org.freedesktop.login1.Manager.PrepareForSleep (false,)";
        Assert.Equal(SleepSignal.WokeUp, PrepareForSleepParser.Parse(line));
    }

    /// <summary>"true" bir kelimenin PARCASI ise eslesmemeli.</summary>
    [Fact]
    public void Does_not_match_true_inside_a_longer_word()
        => Assert.Equal(SleepSignal.None, PrepareForSleepParser.Parse(
            "org.freedesktop.login1.Manager.PrepareForSleep (construed,)"));

    /// <summary>Belirsiz satir: sessiz kal, tahmin etme.</summary>
    [Fact]
    public void Ambiguous_arguments_are_ignored()
        => Assert.Equal(SleepSignal.None, PrepareForSleepParser.Parse(
            "org.freedesktop.login1.Manager.PrepareForSleep (true, false)"));

    [Fact]
    public void Argument_case_does_not_matter()
        => Assert.Equal(SleepSignal.GoingToSleep, PrepareForSleepParser.Parse(
            "org.freedesktop.login1.Manager.PrepareForSleep (TRUE,)"));
}
