namespace Application.Dtos;

public sealed record TimeEntryAuditDto(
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
