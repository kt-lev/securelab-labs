using System.Globalization;
using SecureLab.Api.Data.Entities;

namespace SecureLab.Api.Defense;

// Завдання на захист: OccurredAtUtc – розбір, перевірка, нормалізація, присвоєння entity.

public static class OccurredAtDefense
{
    // Завдання на захист: допуск у майбутнє такий самий, як у handler POST (now + 5 хв).
    public static readonly TimeSpan FutureTolerance = TimeSpan.FromMinutes(5);

    // Лише рядки з явним offset або Z; рядок без offset не вгадується як локальний час.
    private static readonly string[] Formats =
    [
        "yyyy-MM-dd'T'HH:mm:sszzz",
        "yyyy-MM-dd'T'HH:mm:ss'Z'"
    ];

    public sealed record Step(
        string Raw,
        DateTimeOffset Parsed,
        DateTimeOffset Boundary,
        bool Accepted,
        DateTimeOffset Normalized,
        Incident Entity,
        bool LocalDigitsWouldAccept);

    public static bool TryParse(string raw, out DateTimeOffset parsed) =>
        DateTimeOffset.TryParseExact(raw, Formats, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out parsed);

    // Завдання на захист: трасування чотирьох кроків handler POST /api/incidents
    public static Step Run(string raw, DateTimeOffset now)
    {

        if (!TryParse(raw, out var parsed))
            throw new FormatException($"Очікується ISO 8601 з offset або Z: {raw}");

        var boundary = now + FutureTolerance;
        var accepted = parsed <= boundary;

        var localDigitsWouldAccept = parsed.DateTime <= boundary.DateTime;

        var normalized = parsed.ToUniversalTime();

        var entity = new Incident
        {
            Title = "Завдання на захист",
            Description = "Перевірка нормалізації OccurredAtUtc",
            OccurredAtUtc = normalized
        };

        return new Step(raw, parsed, boundary, accepted, normalized, entity, localDigitsWouldAccept);
    }

    public static string Describe(Step s)
    {
        var sign = s.Parsed.Offset < TimeSpan.Zero ? "-" : "+";
        var shift = (s.Normalized.UtcDateTime.Date - s.Parsed.DateTime.Date).Days;
        return $"{s.Raw,-27} offset {sign}{s.Parsed.Offset.Duration():hh\\:mm}  " +
               $"UTC {s.Normalized:yyyy-MM-dd'T'HH:mm:ss'Z'}  зсув дати {shift:+0;-0;0}  " +
               $"межа {s.Boundary:HH:mm:ss'Z'}  " +
               $"{(s.Accepted ? "приймається" : "відхиляється")}  " +
               $"(за цифрами годинника було б: {(s.LocalDigitsWouldAccept ? "приймається" : "відхиляється")})";
    }
}
