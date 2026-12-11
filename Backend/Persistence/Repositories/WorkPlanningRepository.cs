using Application.Interfaces;
using Domain.Aggregate;
using Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using CatagoryReviewer = Domain.Entities.CatagoryReviewer;
using CatagoryVisibleDepartment = Domain.Entities.CatagoryVisibleDepartment;
using TaskAssignment = Domain.Entities.TaskAssignment;

namespace Persistence.Repositories;

public sealed class WorkPlanningRepository(AppDbContext context) : IWorkPlanningRepository
{
    public Task<Department?> GetDepartmentAsync(DepartmentId id, CancellationToken ct = default) =>
        WithWork(context.Departments).SingleOrDefaultAsync(department => department.Id == id, ct);

    public async Task<Department?> GetDepartmentByCatagoryAsync(CatagoryId id, CancellationToken ct = default)
    {
        var departmentId = await context.Catagories
            .Where(catagory => catagory.Id == id)
            .Select(catagory => catagory.DepartmentId)
            .SingleOrDefaultAsync(ct);

        return departmentId is null ? null : await GetDepartmentAsync(departmentId, ct);
    }

    public async Task<IReadOnlyList<DepartmentId>> GetManagedDepartmentIdsAsync(EmployeeId manager, CancellationToken ct = default) =>
        await context.DepartmentManagers
            .Where(link => link.ManagerId == manager)
            .Select(link => link.DepartmentId)
            .ToListAsync(ct);

    public Task<bool> IsDepartmentMemberAsync(EmployeeId employee, DepartmentId department, CancellationToken ct = default) =>
        context.DepartmentEmployees.AsNoTracking().AnyAsync(
            member => member.EmployeeId == employee && member.DepartmentId == department, ct);

    public async Task<bool> IsDepartmentStaffAsync(EmployeeId employee, DepartmentId department, CancellationToken ct = default) =>
        await IsDepartmentMemberAsync(employee, department, ct) ||
        await context.DepartmentManagers.AsNoTracking().AnyAsync(
            link => link.ManagerId == employee && link.DepartmentId == department, ct);

    public async Task<IReadOnlyList<CatagoryReviewer>> ListReviewersAsync(
        IReadOnlyCollection<CatagoryId> catagories, CancellationToken ct = default) =>
        catagories.Count == 0
            ? []
            : await context.CatagoryReviewers.AsNoTracking()
                .Where(reviewer => catagories.Contains(reviewer.CatagoryId))
                .ToListAsync(ct);

    public async Task ReplaceReviewersAsync(
        CatagoryId catagory, IReadOnlyCollection<CatagoryReviewer> reviewers, CancellationToken ct = default)
    {
        var existing = await context.CatagoryReviewers
            .Where(reviewer => reviewer.CatagoryId == catagory)
            .ToListAsync(ct);
        var wanted = reviewers.Select(reviewer => reviewer.EmployeeId).ToHashSet();

        context.CatagoryReviewers.RemoveRange(existing.Where(reviewer => !wanted.Contains(reviewer.EmployeeId)));
        var kept = existing.Select(reviewer => reviewer.EmployeeId).ToHashSet();
        await context.CatagoryReviewers.AddRangeAsync(reviewers.Where(reviewer => !kept.Contains(reviewer.EmployeeId)), ct);
    }

    public async Task<IReadOnlyList<CatagoryVisibleDepartment>> ListVisibleDepartmentsAsync(
        IReadOnlyCollection<CatagoryId> catagories, CancellationToken ct = default) =>
        catagories.Count == 0
            ? []
            : await context.CatagoryVisibleDepartments.AsNoTracking()
                .Where(link => catagories.Contains(link.CatagoryId))
                .ToListAsync(ct);

    public async Task ReplaceVisibleDepartmentsAsync(
        CatagoryId catagory, IReadOnlyCollection<CatagoryVisibleDepartment> departments, CancellationToken ct = default)
    {
        var existing = await context.CatagoryVisibleDepartments
            .Where(link => link.CatagoryId == catagory)
            .ToListAsync(ct);
        var wanted = departments.Select(link => link.DepartmentId).ToHashSet();

        context.CatagoryVisibleDepartments.RemoveRange(existing.Where(link => !wanted.Contains(link.DepartmentId)));
        var kept = existing.Select(link => link.DepartmentId).ToHashSet();
        await context.CatagoryVisibleDepartments.AddRangeAsync(departments.Where(link => !kept.Contains(link.DepartmentId)), ct);
    }

    public async Task<IReadOnlyList<DepartmentId>> ListExistingDepartmentsAsync(
        IReadOnlyCollection<DepartmentId> departments, CancellationToken ct = default) =>
        departments.Count == 0
            ? []
            : await context.Departments.AsNoTracking()
                .Where(department => departments.Contains(department.Id))
                .Select(department => department.Id)
                .ToListAsync(ct);

    public async Task<bool> HasTimeRegisteredAsync(IReadOnlyCollection<CatagoryId> catagories, CancellationToken ct = default) =>
        catagories.Count > 0 && await (
            from audit in context.TimeEntryAudits.AsNoTracking()
            join task in context.Tasks.AsNoTracking() on audit.TaskId equals task.Id
            where catagories.Contains(task.CatagoryId)
            select audit.Id).AnyAsync(ct);

    public async Task<IReadOnlySet<CatagoryId>> ListCatagoriesWithTimeAsync(
        IReadOnlyCollection<CatagoryId> catagories, CancellationToken ct = default) =>
        catagories.Count == 0
            ? new HashSet<CatagoryId>()
            : (await (
                from audit in context.TimeEntryAudits.AsNoTracking()
                join task in context.Tasks.AsNoTracking() on audit.TaskId equals task.Id
                where catagories.Contains(task.CatagoryId)
                select task.CatagoryId).Distinct().ToListAsync(ct)).ToHashSet();

    public Task AddAssignmentsAsync(IReadOnlyCollection<TaskAssignment> assignments, CancellationToken ct = default) =>
        context.TaskAssinments.AddRangeAsync(assignments, ct);

    public async Task<Department?> GetDepartmentByTaskAsync(TaskId id, CancellationToken ct = default)
    {
        var departmentId = await (
                from task in context.Tasks
                join catagory in context.Catagories on task.CatagoryId equals catagory.Id
                where task.Id == id
                select catagory.DepartmentId)
            .SingleOrDefaultAsync(ct);

        return departmentId is null ? null : await GetDepartmentAsync(departmentId, ct);
    }

    public async Task<IReadOnlyList<TaskAssignment>> ListAssignmentsAsync(
        IReadOnlyCollection<TaskId> tasks, CancellationToken ct = default) =>
        tasks.Count == 0
            ? []
            : await context.TaskAssinments.AsNoTracking()
                .Where(assignment => tasks.Contains(assignment.TaskId))
                .ToListAsync(ct);

    public async Task ReplaceAssignmentsAsync(
        TaskId task, IReadOnlyCollection<TaskAssignment> assignments, CancellationToken ct = default)
    {
        var existing = await context.TaskAssinments
            .Where(assignment => assignment.TaskId == task)
            .ToListAsync(ct);
        var wanted = assignments.ToDictionary(assignment => assignment.AssignedTo);

        foreach (var current in existing)
        {
            if (wanted.Remove(current.AssignedTo, out var update))
            {
                current.ExpectedDuration = update.ExpectedDuration;
                current.ExpectedDeadline = update.ExpectedDeadline;
            }
            else
            {
                context.TaskAssinments.Remove(current);
            }
        }

        await context.TaskAssinments.AddRangeAsync(wanted.Values, ct);
    }

    public async Task<IReadOnlyList<Department>> ListDepartmentsWithWorkAsync(
        IReadOnlyCollection<DepartmentId>? only, CancellationToken ct = default)
    {
        var departments = await WithWork(context.Departments.AsNoTracking()).ToListAsync(ct);
        return only is null ? departments : departments.Where(department => only.Contains(department.Id)).ToList();
    }

    private static IQueryable<Department> WithWork(IQueryable<Department> departments) =>
        departments
            .Include(department => department.Catagories)
            .ThenInclude(catagory => catagory.Tasks);
}
