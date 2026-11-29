using SecureLab.Api.Defense;
using Xunit.Abstractions;

namespace SecureLab.Api.Tests;

// Завдання на захист: перевірка перетворень OccurredAtUtc (фіксований now, годинник API не змінюється,
// нові POST не потрібні).
public sealed class OccurredAtDefenseTests(ITestOutputHelper output)
{
    // Завдання на захист: now із умови.
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-09-02T12:00:00Z");

    private const string A = "2026-09-01T01:30:00+14:00";
    private const string B = "2026-08-31T20:45:00-09:30";
    private const string C = "2026-09-02T14:00:00+03:00";

    // Завдання на захист: власний запис того самого моменту, що й A.
    private const string AEquivalent = "2026-08-31T07:30:00-04:00";

    // Завдання на захист: пара по різні боки межі now + 5 хв = 12:05:00Z.
    private const string JustInside = "2026-09-02T17:04:59+05:00";   // 12:04:59Z
    private const string JustOutside = "2026-09-02T08:05:01-04:00";  // 12:05:01Z

    [Theory]
    [InlineData(A, "2026-08-31T11:30:00Z", true)]
    [InlineData(B, "2026-09-01T06:15:00Z", true)]
    [InlineData(C, "2026-09-02T11:00:00Z", true)]
    public void Moments_A_B_C_are_normalized_to_expected_utc(string raw, string expectedUtc, bool accepted)
    {
        var step = OccurredAtDefense.Run(raw, Now);
        output.WriteLine(OccurredAtDefense.Describe(step));

        Assert.Equal(DateTimeOffset.Parse(expectedUtc), step.Normalized);
        Assert.Equal(TimeSpan.Zero, step.Normalized.Offset);          // offset нульовий для Npgsql
        Assert.Equal(step.Normalized, step.Entity.OccurredAtUtc);      // присвоєно entity без змін
        Assert.Equal(accepted, step.Accepted);
    }

    [Fact]
    public void C_passes_upper_bound_by_instant_not_by_clock_digits()
    {
        var step = OccurredAtDefense.Run(C, Now);

        // 14:00 за цифрами більше за 12:05, але момент 11:00Z раніше за межу 12:05Z.
        Assert.Equal(DateTimeOffset.Parse("2026-09-02T12:05:00Z"), step.Boundary);
        Assert.True(step.Accepted);
        Assert.False(step.LocalDigitsWouldAccept);
    }

    [Fact]
    public void Own_equivalent_record_is_the_same_instant_as_A()
    {
        var a = OccurredAtDefense.Run(A, Now);
        var own = OccurredAtDefense.Run(AEquivalent, Now);
        output.WriteLine(OccurredAtDefense.Describe(own));

        Assert.NotEqual(a.Parsed.Offset, own.Parsed.Offset);  // різні записи
        Assert.Equal(a.Normalized, own.Normalized);           // один момент
    }

    [Fact]
    public void Boundary_is_checked_on_both_sides_by_instant()
    {
        var inside = OccurredAtDefense.Run(JustInside, Now);
        var outside = OccurredAtDefense.Run(JustOutside, Now);
        var exactly = OccurredAtDefense.Run("2026-09-02T12:05:00Z", Now);
        output.WriteLine(OccurredAtDefense.Describe(inside));
        output.WriteLine(OccurredAtDefense.Describe(outside));
        output.WriteLine(OccurredAtDefense.Describe(exactly));

        Assert.Equal(DateTimeOffset.Parse("2026-09-02T12:04:59Z"), inside.Normalized);
        Assert.Equal(DateTimeOffset.Parse("2026-09-02T12:05:01Z"), outside.Normalized);
        Assert.True(inside.Accepted);
        Assert.False(outside.Accepted);
        Assert.True(exactly.Accepted);                  // межа включна: перевірка ">", а не ">="

        // Цифри годинника дають протилежну відповідь: саме тому вони не є критерієм.
        Assert.False(inside.LocalDigitsWouldAccept);    // 17:04 > 12:05
        Assert.True(outside.LocalDigitsWouldAccept);    // 08:05 < 12:05
    }

    [Fact]
    public void Non_zero_offset_alone_is_not_a_reason_to_reject()
    {
        Assert.NotEqual(TimeSpan.Zero, OccurredAtDefense.Run(A, Now).Parsed.Offset);
        Assert.True(OccurredAtDefense.Run(A, Now).Accepted);
        Assert.True(OccurredAtDefense.Run(B, Now).Accepted);
    }

    [Theory]
    [InlineData(A)]
    [InlineData(B)]
    [InlineData(C)]
    [InlineData(AEquivalent)]
    public void Reverse_recalculation_returns_original_local_time(string raw)
    {
        // Зворотний ручний перерахунок: UTC + offset вихідного рядка = вихідний локальний час.
        var step = OccurredAtDefense.Run(raw, Now);
        var back = step.Normalized.ToOffset(step.Parsed.Offset);

        Assert.Equal(step.Parsed.DateTime, back.DateTime);
        Assert.Equal(step.Parsed.Offset, back.Offset);
    }

    [Theory]
    [InlineData("2026-09-01T01:30:00")]       // без offset
    [InlineData("не дата")]
    public void String_without_offset_or_garbage_is_not_parsed(string raw)
    {
        Assert.False(OccurredAtDefense.TryParse(raw, out _));
    }
}
