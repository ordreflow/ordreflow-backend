using Application.Interfaces;
using Domain.Aggregate;
using Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Persistence.Repositories;

public sealed class RegistrationPeriodModeRepository(AppDbContext context)
    : IRegistrationPeriodModeRepository, IRegistrationPeriodWriter
{
    public Task<RegistrationPeriodMode?> GetCurrentAsync(
        CancellationToken cancellationToken = default) =>
        context.RegistrationPeriodModes
            .AsNoTracking()
            .OrderByDescending(mode => mode.CreatedDate)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(RegistrationPeriodMode mode, CancellationToken ct = default) =>
        await context.RegistrationPeriodModes.AddAsync(mode, ct);
}
