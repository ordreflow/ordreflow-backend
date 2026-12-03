namespace WebAPI.Contracts.TimeEntries;

public sealed record TimeEntryAuditResponse(
    Guid Id,
    Guid TimeEntryId,
    Guid ActorId,
    DateTime AuditTime,
    string Status,
    Guid TaskId,
    DateOnly WorkDate,
    decimal Duration,
    string Description,
    Guid? ClosedBy);
