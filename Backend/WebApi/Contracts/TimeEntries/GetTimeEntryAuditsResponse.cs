namespace WebAPI.Contracts.TimeEntries;

public sealed record GetTimeEntryAuditsResponse(
    IReadOnlyCollection<TimeEntryAuditResponse> Items);
