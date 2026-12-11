using Application.Accounts;
using Application.Commands;
using Application.Interfaces;
using Application.Queries;
using Application.RegistrationPeriods;
using Core.Tools.OperationResult;
using Domain.Aggregate;
using Domain.Interfaces;

namespace Application.Handlers;

public sealed class SetRegistrationPeriodHandler(
    AccountAccess access,
    IRegistrationPeriodWriter writer,
    TimeProvider clock,
    TimeZoneInfo companyTimeZone) : ICommandHandler<SetRegistrationPeriodCommand, RegistrationPeriodDto>
{
    public async Task<Result<RegistrationPeriodDto>> HandleAsync(SetRegistrationPeriodCommand command, CancellationToken ct = default)
    {
        var admin = await access.RequireAdministratorAsync(command.ActorId, ct);
        if (admin.IsFailure) return Result<RegistrationPeriodDto>.Failure(admin.Errors.ToArray());

        var interval = RegistrationPeriodNames.FromApi(command.Interval);
        if (interval.IsFailure) return Result<RegistrationPeriodDto>.Failure(interval.Errors.ToArray());

        // The domain checks the cutoff day: required and 1–28 for CustomMonthly, not allowed otherwise.
        var mode = RegistrationPeriodMode.Create(admin.Value.Id, interval.Value, command.CutoffDay);
        if (mode.IsFailure) return Result<RegistrationPeriodDto>.Failure(mode.Errors.ToArray());

        await writer.AddAsync(mode.Value, ct);
        return CompanyCalendar.Describe(mode.Value, CompanyCalendar.Today(clock, companyTimeZone), companyTimeZone);
    }
}

public sealed class GetRegistrationPeriodHandler(
    AccountAccess access,
    IRegistrationPeriodModeRepository periods,
    TimeProvider clock,
    TimeZoneInfo companyTimeZone) : IQueryHandler<GetRegistrationPeriodQuery, Result<RegistrationPeriodDto>>
{
    public async Task<Result<RegistrationPeriodDto>> HandleAsync(GetRegistrationPeriodQuery query)
    {
        var actor = await access.RequireEmployeeAsync(query.ActorId);
        if (actor.IsFailure) return Result<RegistrationPeriodDto>.Failure(actor.Errors.ToArray());

        var mode = await periods.GetCurrentAsync();
        return CompanyCalendar.Describe(mode, CompanyCalendar.Today(clock, companyTimeZone), companyTimeZone);
    }
}
