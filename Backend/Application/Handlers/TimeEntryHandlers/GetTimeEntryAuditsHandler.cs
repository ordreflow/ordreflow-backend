using Application.Dtos;
using Application.Queries;
using Core.Tools.OperationResult;
using Domain.Interfaces;
using Domain.ValueObjects;

namespace Application.Handlers;

public sealed class GetTimeEntryAuditsHandler(ITimeEntryRepository timeEntryRepository)
    : IQueryHandler<GetTimeEntryAuditsQuery, Result<IReadOnlyList<TimeEntryAuditDto>>>
{
    public async Task<Result<IReadOnlyList<TimeEntryAuditDto>>> HandleAsync(GetTimeEntryAuditsQuery query)
    {
        var actorIdResult = EmployeeId.Create(query.ActorId);
        var entryIdResult = TimeEntryId.Create(query.TimeEntryId);
        if (actorIdResult.IsFailure || entryIdResult.IsFailure)
            return Result<IReadOnlyList<TimeEntryAuditDto>>.Failure(
                (actorIdResult.IsFailure ? actorIdResult.Errors : entryIdResult.Errors).ToArray());

        var entry = await timeEntryRepository.GetWithHistoryAsync(entryIdResult.Value);
        if (entry is null)
            return Result<IReadOnlyList<TimeEntryAuditDto>>.Failure(
                new Error("TimeEntryNotFound", "The time entry was not found."));
        if (entry.EmployeeId != actorIdResult.Value)
            return Result<IReadOnlyList<TimeEntryAuditDto>>.Failure(
                new Error("TimeEntryAccessForbidden", "You are not authorized to view this time entry."));

        IReadOnlyList<TimeEntryAuditDto> audits = entry.Audits
            .OrderBy(audit => audit.AuditTime)
            .ThenBy(audit => audit.Id.Value)
            .Select(audit => new TimeEntryAuditDto(
                audit.Id.Value,
                audit.TimeEntryId.Value,
                audit.ActorId.Value,
                audit.AuditTime,
                audit.Status.ToString(),
                audit.TaskId.Value,
                audit.WorkDate.Value,
                (decimal)audit.Duration.Value,
                audit.Description.Value,
                audit.ClosedBy?.Value))
            .ToArray();

        return Result<IReadOnlyList<TimeEntryAuditDto>>.Success(audits);
    }
}
