namespace PropSelect.Application.Common;

/// <summary>The sales teams' own clock. Falls back to UTC on a machine without time zone data.</summary>
public static class CairoTime
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.TryFindSystemTimeZoneById("Africa/Cairo", out var zone) ? zone : TimeZoneInfo.Utc;

    public static DateTime Of(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, Zone);
    public static DateOnly Today(this TimeProvider clock) => DateOnly.FromDateTime(Of(clock.GetUtcNow().UtcDateTime));
}
