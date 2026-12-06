namespace Application.Queries;

/// <summary>The current registration period and the work dates open today in the company time zone.</summary>
public sealed record GetRegistrationPeriodQuery(Guid ActorId);
