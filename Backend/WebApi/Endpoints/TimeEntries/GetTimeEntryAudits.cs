using Application;
using Application.Dtos;
using Application.Queries;
using Core.Tools.OperationResult;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ObjectMapper;
using WebAPI.Authentication;
using WebAPI.Common;
using WebAPI.Contracts.TimeEntries;

namespace WebAPI.endpoints.TimeEntries;

/// <summary>Gets all retained audits for a time entry owned by the authenticated employee, oldest first.</summary>
public sealed class GetTimeEntryAudits(IQueryDispatcher dispatcher, IMapper mapper)
    : ApiEndpoint.WithRequest<Guid>.AndResponse<IResult>
{
    [Authorize(Policy = AuthorizationPolicies.Employee)]
    [HttpGet("time_entries/{id:guid}/audits")]
    [ProducesResponseType(typeof(GetTimeEntryAuditsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(IEnumerable<Error>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public override async Task<IResult> HandleAsync([FromRoute] Guid id)
    {
        if (!HttpContext.TryGetCurrentUserId(out var actorId))
            return TypedResults.Unauthorized();

        var result = await dispatcher.DispatchAsync<GetTimeEntryAuditsQuery, Result<IReadOnlyList<TimeEntryAuditDto>>>(
            new GetTimeEntryAuditsQuery(actorId, id));
        if (result.IsFailure)
            return result.Errors.ToErrorResult();

        return TypedResults.Ok(new GetTimeEntryAuditsResponse(result.Value
            .Select(mapper.Map<TimeEntryAuditResponse>)
            .ToArray()));
    }
}
