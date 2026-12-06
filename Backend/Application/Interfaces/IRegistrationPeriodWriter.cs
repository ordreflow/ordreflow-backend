using Domain.Aggregate;

namespace Application.Interfaces;

/// <summary>Stores a new company registration period. Earlier settings are kept as history (UC-20).</summary>
public interface IRegistrationPeriodWriter
{
    Task AddAsync(RegistrationPeriodMode mode, CancellationToken ct = default);
}
