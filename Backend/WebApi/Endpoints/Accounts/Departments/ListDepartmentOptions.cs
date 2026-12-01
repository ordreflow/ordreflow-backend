using Application;
using Application.Accounts;
using Application.Queries;
using Core.Tools.OperationResult;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebAPI.Authentication;
using WebAPI.Common;
using WebAPI.Contracts.Accounts;

namespace WebAPI.Endpoints.Accounts.Departments;

/// <summary>
/// Lists every department by name, so a category can be made visible to departments the caller does not belong to
/// (UC-15: FR-19). Only department managers and administrators may ask, and no people are included (SEC-02).
/// </summary>
public sealed class ListDepartmentOptions(IQueryDispatcher dispatcher)
    : ApiEndpoint.WithoutRequest.AndResponse<IResult>
{
    [Authorize(Policy = AuthorizationPolicies.WorkPlanning)]
    [HttpGet("departments/options")]
    [ProducesResponseType(typeof(ItemsResponse<DepartmentOptionDto>), StatusCodes.Status200OK)]
    public override async Task<IResult> HandleAsync()
    {
        if (!HttpContext.TryGetCurrentUserId(out var actor)) return TypedResults.Unauthorized();
        var result = await dispatcher.DispatchAsync<ListDepartmentOptionsQuery, Result<IReadOnlyList<DepartmentOptionDto>>>(new(actor));
        return result.IsFailure ? result.Errors.ToErrorResult() : TypedResults.Ok(new ItemsResponse<DepartmentOptionDto>(result.Value));
    }
}
