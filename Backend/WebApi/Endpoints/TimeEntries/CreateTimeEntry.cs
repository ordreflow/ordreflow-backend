using Application;
using Application.Commands;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using WebAPI.Common;
using WebAPI.Contracts.TimeEntries;
using Microsoft.AspNetCore.Authorization;
using WebAPI.Authentication;

namespace WebAPI.endpoints.TimeEntries;

public sealed class CreateTimeEntry(ICommandDispatcher dispatcher)
    : ApiEndpoint.WithRequest<CreateTimeEntryRequest>.AndResponse<IResult>
{
    [Authorize(Policy = AuthorizationPolicies.Employee)]
    [HttpPost("time_entries")]
    public override async Task<IResult> HandleAsync(CreateTimeEntryRequest request)
    {
        if (!HttpContext.TryGetCurrentUserId(out var employeeId))
            return TypedResults.Unauthorized();

        var result = await dispatcher.DispatchAsync(new CreateTimeEntryCommand(
            employeeId,
            request.TaskId,
            request.Date,
            request.Hours,
            request.Comment,
            request.Status));

        return result.IsSuccess
            ? TypedResults.NoContent()
            : result.Errors.ToErrorResult();
    }
}
