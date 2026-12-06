using Application;
using Application.Queries;
using Application.RegistrationPeriods;
using Core.Tools.OperationResult;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebAPI.Authentication;
using WebAPI.Common;

namespace WebAPI.Endpoints.RegistrationPeriod;

/// <summary>The company registration period and the work dates open today (UC-20). Every employee may read it.</summary>
public sealed class GetRegistrationPeriod(IQueryDispatcher dispatcher)
    : ApiEndpoint.WithoutRequest.AndResponse<IResult>
{
    [Authorize(Policy = AuthorizationPolicies.Employee)]
    [HttpGet("registration-period")]
    [ProducesResponseType(typeof(RegistrationPeriodDto), StatusCodes.Status200OK)]
    public override async Task<IResult> HandleAsync()
    {
        if (!HttpContext.TryGetCurrentUserId(out var actor)) return TypedResults.Unauthorized();
        var result = await dispatcher.DispatchAsync<GetRegistrationPeriodQuery, Result<RegistrationPeriodDto>>(new(actor));
        return result.IsFailure ? result.Errors.ToErrorResult() : TypedResults.Ok(result.Value);
    }
}
