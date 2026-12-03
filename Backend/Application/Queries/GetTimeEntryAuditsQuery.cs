namespace Application.Queries;

public sealed record GetTimeEntryAuditsQuery(Guid ActorId, Guid TimeEntryId);
