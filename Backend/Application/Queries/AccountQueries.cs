namespace Application.Queries;

public sealed record GetMyProfileQuery(Guid ActorId);

public sealed record ListEmployeesQuery(Guid ActorId);

public sealed record GetEmployeeQuery(Guid ActorId, Guid EmployeeId);

/// <summary>Administrators see every department; others see the departments they belong to or manage.</summary>
public sealed record ListDepartmentsQuery(Guid ActorId);

/// <summary>The active employees in the departments the actor manages: who the actor may plan work for (FR-14).</summary>
public sealed record ListManagedEmployeesQuery(Guid ActorId);

/// <summary>
/// The name of every department, for choosing which departments can see a category (FR-19). Only department managers
/// and administrators may ask, and no people are included (SEC-02).
/// </summary>
public sealed record ListDepartmentOptionsQuery(Guid ActorId);
