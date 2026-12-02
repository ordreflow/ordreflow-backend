using Application.Interfaces;
using Domain.Aggregate;
using Domain.Entities;
using Domain.ValueObjects;
using Task = System.Threading.Tasks.Task;

namespace WebApiTests.Shared.Fakes;

/// <summary>In-memory departments with their work, staff links, reviewers, visibility and assignments.</summary>
public sealed class InMemoryWorkPlanning : IWorkPlanningRepository
{
    public List<Department> Departments { get; } = new();
    public Dictionary<EmployeeId, List<DepartmentId>> Managed { get; } = new();
    public HashSet<(EmployeeId, DepartmentId)> Members { get; } = new();
    public List<CatagoryReviewer> Reviewers { get; } = new();
    public List<CatagoryVisibleDepartment> VisibleDepartments { get; } = new();
    public List<TaskAssignment> Assignments { get; } = new();
    public HashSet<CatagoryId> CategoriesWithTime { get; } = new();

    public Department Add(Department department)
    {
        Departments.Add(department);
        return department;
    }

    public void AddManager(Department department, Employee manager)
    {
        if (!Managed.TryGetValue(manager.Id, out var ids)) Managed[manager.Id] = ids = new List<DepartmentId>();
        ids.Add(department.Id);
    }

    public void AddMember(Department department, Employee employee) => Members.Add((employee.Id, department.Id));

    public Task<Department?> GetDepartmentAsync(DepartmentId id, CancellationToken ct = default) =>
        Task.FromResult(Departments.FirstOrDefault(department => department.Id == id));

    public Task<Department?> GetDepartmentByCatagoryAsync(CatagoryId id, CancellationToken ct = default) =>
        Task.FromResult(Departments.FirstOrDefault(department => department.Catagories.Any(catagory => catagory.Id == id)));

    public Task<Department?> GetDepartmentByTaskAsync(TaskId id, CancellationToken ct = default) =>
        Task.FromResult(Departments.FirstOrDefault(department => department.FindCatagoryForTask(id) is not null));

    public Task<IReadOnlyList<DepartmentId>> GetManagedDepartmentIdsAsync(EmployeeId manager, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<DepartmentId>>(Managed.GetValueOrDefault(manager)?.ToArray() ?? []);

    public Task<bool> IsDepartmentMemberAsync(EmployeeId employee, DepartmentId department, CancellationToken ct = default) =>
        Task.FromResult(Members.Contains((employee, department)));

    public Task<bool> IsDepartmentStaffAsync(EmployeeId employee, DepartmentId department, CancellationToken ct = default) =>
        Task.FromResult(Members.Contains((employee, department)) ||
                        (Managed.GetValueOrDefault(employee)?.Contains(department) ?? false));

    public Task<IReadOnlyList<CatagoryReviewer>> ListReviewersAsync(IReadOnlyCollection<CatagoryId> catagories, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<CatagoryReviewer>>(Reviewers.Where(link => catagories.Contains(link.CatagoryId)).ToArray());

    public Task ReplaceReviewersAsync(CatagoryId catagory, IReadOnlyCollection<CatagoryReviewer> reviewers, CancellationToken ct = default)
    {
        Reviewers.RemoveAll(link => link.CatagoryId == catagory);
        Reviewers.AddRange(reviewers);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<CatagoryVisibleDepartment>> ListVisibleDepartmentsAsync(
        IReadOnlyCollection<CatagoryId> catagories, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<CatagoryVisibleDepartment>>(
            VisibleDepartments.Where(link => catagories.Contains(link.CatagoryId)).ToArray());

    public Task ReplaceVisibleDepartmentsAsync(
        CatagoryId catagory, IReadOnlyCollection<CatagoryVisibleDepartment> departments, CancellationToken ct = default)
    {
        VisibleDepartments.RemoveAll(link => link.CatagoryId == catagory);
        VisibleDepartments.AddRange(departments);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DepartmentId>> ListExistingDepartmentsAsync(
        IReadOnlyCollection<DepartmentId> departments, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<DepartmentId>>(
            departments.Where(id => Departments.Any(department => department.Id == id)).ToArray());

    public Task<bool> HasTimeRegisteredAsync(IReadOnlyCollection<CatagoryId> catagories, CancellationToken ct = default) =>
        Task.FromResult(catagories.Any(CategoriesWithTime.Contains));

    public Task<IReadOnlySet<CatagoryId>> ListCatagoriesWithTimeAsync(
        IReadOnlyCollection<CatagoryId> catagories, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<CatagoryId>>(catagories.Where(CategoriesWithTime.Contains).ToHashSet());

    public Task AddAssignmentsAsync(IReadOnlyCollection<TaskAssignment> assignments, CancellationToken ct = default)
    {
        Assignments.AddRange(assignments);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TaskAssignment>> ListAssignmentsAsync(IReadOnlyCollection<TaskId> tasks, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<TaskAssignment>>(Assignments.Where(item => tasks.Contains(item.TaskId)).ToArray());

    public Task ReplaceAssignmentsAsync(TaskId task, IReadOnlyCollection<TaskAssignment> assignments, CancellationToken ct = default)
    {
        Assignments.RemoveAll(item => item.TaskId == task);
        Assignments.AddRange(assignments);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Department>> ListDepartmentsWithWorkAsync(
        IReadOnlyCollection<DepartmentId>? only, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Department>>(
            Departments.Where(department => only is null || only.Contains(department.Id)).ToArray());
}
