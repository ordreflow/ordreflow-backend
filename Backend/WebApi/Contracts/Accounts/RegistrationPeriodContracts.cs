namespace WebAPI.Contracts.Accounts;

/// <summary>Interval is Daily, Weekly, Monthly or CustomMonthly; CutoffDay (1–28) is only for CustomMonthly.</summary>
public sealed record SetRegistrationPeriodRequest(string Interval, int? CutoffDay = null);
