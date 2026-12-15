namespace Corefinity.Domain.Tests;

internal static class TestClock
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    public static DateTimeOffset At(int minutes) => T0.AddMinutes(minutes);
}
