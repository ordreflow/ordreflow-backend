using Application;
using Application.Commands;
using Application.RegistrationPeriods;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebAPI.Authentication;
using WebAPI.Common;
using WebAPI.Contracts.Accounts;

namespace WebAPI.Endpoints.RegistrationPeriod;

/// <summary>Sets the company registration period (UC-20, FR-25). Only administrators may change it.</summary>
public sealed class SetRegistrationPeriod(ICommandDispatcher dispatcher)
    : ApiEndpoint.WithRequest<SetRegistrationPeriodRequest>.AndResponse<IResult>
{
    [Authorize(Policy = AuthorizationPolicies.Employee)]
    [Authorize(Policy = AuthorizationPolicies.Administrator)]
    [HttpPut("registration-period")]
    [ProducesResponseType(typeof(RegistrationPeriodDto), StatusCodes.Status200OK)]
    public override async Task<IResult> HandleAsync([FromBody] SetRegistrationPeriodRequest request)
    {
        if (!HttpContext.TryGetCurrentUserId(out var actor)) return TypedResults.Unauthorized();
        var result = await dispatcher.DispatchAsync<SetRegistrationPeriodCommand, RegistrationPeriodDto>(
            new(actor, request.Interval, request.CutoffDay), HttpContext.RequestAborted);
        return result.IsFailure ? result.Errors.ToErrorResult() : TypedResults.Ok(result.Value);
    }
}
