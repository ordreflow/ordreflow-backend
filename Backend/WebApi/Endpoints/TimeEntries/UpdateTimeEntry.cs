using Application;
using Application.Commands;
using Microsoft.AspNetCore.Mvc;
using WebAPI.Common;
using WebAPI.Contracts.TimeEntries;
using Microsoft.AspNetCore.Authorization;
using WebAPI.Authentication;

namespace WebAPI.endpoints.TimeEntries;

public sealed class UpdateTimeEntry(ICommandDispatcher dispatcher)
    : EndpointBase
{
    [Authorize(Policy = AuthorizationPolicies.Employee)]
    [HttpPut("time_entries/{id:guid}")]
    public async Task<IResult> HandleAsync(
        [FromRoute] Guid id,
        [FromBody] UpdateTimeEntryRequest request)
    {
        if (!HttpContext.TryGetCurrentUserId(out var employeeId))
            return TypedResults.Unauthorized();

        var result = await dispatcher.DispatchAsync(new UpdateTimeEntryCommand(
            id,
            employeeId,
            request.Date,
            request.Hours,
            request.Comment,
            request.Status));

        return result.IsSuccess
            ? TypedResults.NoContent()
            : result.Errors.ToErrorResult();
    }
}
