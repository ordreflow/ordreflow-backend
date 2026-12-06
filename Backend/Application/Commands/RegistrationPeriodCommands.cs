namespace Application.Commands;

/// <summary>
/// Sets the company registration period (FR-25): Daily, Weekly (Monday–Sunday), Monthly (calendar month) or
/// CustomMonthly with a cutoff day from 1 to 28. Only an administrator may change it; earlier settings are kept.
/// </summary>
public sealed record SetRegistrationPeriodCommand(Guid ActorId, string Interval, int? CutoffDay);
