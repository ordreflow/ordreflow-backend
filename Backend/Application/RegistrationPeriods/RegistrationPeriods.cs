using Core.Tools.OperationResult;
using Domain.Aggregate;
using Domain.ValueObjects;

namespace Application.RegistrationPeriods;

/// <summary>
/// The company registration period and the work dates that are open right now (UC-20, FR-25).
/// <see cref="Today"/> and the open dates are in the company time zone (OTH-01); a period locks right after its
/// last day there. When nothing is configured, <see cref="Configured"/> is false and no work date is open.
/// </summary>
public sealed record RegistrationPeriodDto(
    bool Configured,
    string? Interval,
    int? CutoffDay,
    DateOnly Today,
    DateOnly? OpenFrom,
    DateOnly? OpenThrough,
    string TimeZone,
    DateTime? ConfiguredAt);

internal static class RegistrationPeriodNames
{
    // API names. The domain keeps its own enum names (including the existing "Monthy" spelling).
    public const string Daily = "Daily";
    public const string Weekly = "Weekly";
    public const string Monthly = "Monthly";
    public const string CustomMonthly = "CustomMonthly";

    public static string ToApi(RegistrationInterval interval) => interval switch
    {
        RegistrationInterval.Daily => Daily,
        RegistrationInterval.Weekly => Weekly,
        RegistrationInterval.Monthy => Monthly,
        RegistrationInterval.DayInMonth => CustomMonthly,
        _ => interval.ToString()
    };

    public static Result<RegistrationInterval> FromApi(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "daily" => Result<RegistrationInterval>.Success(RegistrationInterval.Daily),
        "weekly" => Result<RegistrationInterval>.Success(RegistrationInterval.Weekly),
        "monthly" => Result<RegistrationInterval>.Success(RegistrationInterval.Monthy),
        "custommonthly" => Result<RegistrationInterval>.Success(RegistrationInterval.DayInMonth),
        _ => Result<RegistrationInterval>.Failure(new Error("InvalidInterval",
            "The interval must be Daily, Weekly, Monthly or CustomMonthly."))
    };
}

internal static class CompanyCalendar
{
    /// <summary>The current date in the company time zone, the same way time registration determines it.</summary>
    public static DateOnly Today(TimeProvider clock, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);

    public static Result<RegistrationPeriodDto> Describe(RegistrationPeriodMode? mode, DateOnly today, TimeZoneInfo zone)
    {
        if (mode is null)
            return Result<RegistrationPeriodDto>.Success(
                new RegistrationPeriodDto(false, null, null, today, null, null, zone.Id, null));

        var open = mode.GetPermittedWorkDates(today);
        if (open.IsFailure) return Result<RegistrationPeriodDto>.Failure(open.Errors.ToArray());

        return Result<RegistrationPeriodDto>.Success(new RegistrationPeriodDto(
            true,
            RegistrationPeriodNames.ToApi(mode.Interval),
            mode.DayInMonth?.Value,
            today,
            open.Value.From.Value,
            open.Value.Through.Value,
            zone.Id,
            DateTime.SpecifyKind(mode.CreatedDate, DateTimeKind.Utc)));
    }
}
