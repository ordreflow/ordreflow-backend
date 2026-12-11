using Application.Interfaces;
using Domain.Aggregate;
using Domain.Entities;
using Domain.Interfaces;
using Domain.ValueObjects;
using Task = System.Threading.Tasks.Task;

namespace WebApiTests.Shared.Fakes;

/// <summary>
/// In-memory employees, departments and their links. It serves both the account repository and the
/// employee-access repository, so handlers that use either see the same employees.
/// </summary>
public sealed class InMemoryAccounts : IAccountRepository, IEmployeeAccessRepository
{
    public Dictionary<EmployeeId, Employee> Employees { get; } = new();
    public List<Department> Departments { get; } = new();
    public List<DepartmentEmployee> Memberships { get; } = new();
    public List<DepartmentManager> Managements { get; } = new();

    public Employee Add(Employee employee)
    {
        Employees[employee.Id] = employee;
        return employee;
    }

    public Department Add(Department department)
    {
        Departments.Add(department);
        return department;
    }

    public void AddMember(Department department, Employee employee) =>
        Memberships.Add(new DepartmentEmployee { DepartmentId = department.Id, EmployeeId = employee.Id });

    public void AddManager(Department department, Employee employee) =>
        Managements.Add(new DepartmentManager { DepartmentId = department.Id, ManagerId = employee.Id });

    public Task<Employee?> GetEmployeeAsync(EmployeeId id, CancellationToken ct = default) =>
        Task.FromResult(Employees.GetValueOrDefault(id));

    public Task<Employee?> GetWithAccessesAsync(EmployeeId employeeId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Employees.GetValueOrDefault(employeeId));

    public Task<IReadOnlyList<Employee>> ListEmployeesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Employee>>(Employees.Values.ToArray());

    public Task<bool> EmailInUseAsync(EmailAddress email, CancellationToken ct = default) =>
        Task.FromResult(Employees.Values.Any(employee => employee.Email == email));

    public Task AddEmployeeAsync(Employee employee, CancellationToken ct = default)
    {
        Add(employee);
        return Task.CompletedTask;
    }

    public Task<Department?> GetDepartmentAsync(DepartmentId id, CancellationToken ct = default) =>
        Task.FromResult(Departments.FirstOrDefault(department => department.Id == id));

    public Task<IReadOnlyList<Department>> ListDepartmentsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Department>>(Departments.ToArray());

    public Task<bool> DepartmentNameInUseAsync(DepartmentName name, CancellationToken ct = default) =>
        Task.FromResult(Departments.Any(department =>
            string.Equals(department.Name.Value, name.Value, StringComparison.OrdinalIgnoreCase)));

    public Task AddDepartmentAsync(Department department, CancellationToken ct = default)
    {
        Add(department);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DepartmentEmployee>> ListMembershipsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<DepartmentEmployee>>(Memberships.ToArray());

    public Task<IReadOnlyList<DepartmentManager>> ListManagementsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<DepartmentManager>>(Managements.ToArray());

    public Task<DepartmentEmployee?> GetMembershipAsync(DepartmentId department, EmployeeId employee, CancellationToken ct = default) =>
        Task.FromResult(Memberships.FirstOrDefault(link => link.DepartmentId == department && link.EmployeeId == employee));

    public Task<DepartmentManager?> GetManagementAsync(DepartmentId department, EmployeeId manager, CancellationToken ct = default) =>
        Task.FromResult(Managements.FirstOrDefault(link => link.DepartmentId == department && link.ManagerId == manager));

    public Task AddMembershipAsync(DepartmentEmployee membership, CancellationToken ct = default)
    {
        Memberships.Add(membership);
        return Task.CompletedTask;
    }

    public Task AddManagementAsync(DepartmentManager management, CancellationToken ct = default)
    {
        Managements.Add(management);
        return Task.CompletedTask;
    }

    public void RemoveMembership(DepartmentEmployee membership) => Memberships.Remove(membership);

    public void RemoveManagement(DepartmentManager management) => Managements.Remove(management);
}
