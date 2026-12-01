using Application.Accounts;
using Application.Commands;
using Application.Interfaces;
using Application.Queries;
using Application.WorkPlanning;
using Core.Tools.OperationResult;
using Domain.Aggregate;
using Domain.Interfaces;
using Domain.Services;
using Domain.ValueObjects;
using CatagoryReviewer = Domain.Entities.CatagoryReviewer;
using CatagoryVisibleDepartment = Domain.Entities.CatagoryVisibleDepartment;
using TaskAssignment = Domain.Entities.TaskAssignment;
using Catagory = Domain.Entities.Catagory;

namespace Application.Handlers;

public sealed class CreateCategoryHandler(
    AccountAccess access,
    IAccountRepository accounts,
    IWorkPlanningRepository work,
    WorkPlanningDomainService planning,
    TimeProvider clock) : ICommandHandler<CreateCategoryCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(CreateCategoryCommand command, CancellationToken ct = default)
    {
        var actor = await access.RequireEmployeeAsync(command.ActorId, ct);
        if (actor.IsFailure) return Result<Guid>.Failure(WorkPlanningErrors.Forbidden);

        var departmentId = DepartmentId.Create(command.DepartmentId);
        if (departmentId.IsFailure) return Result<Guid>.Failure(departmentId.Errors.ToArray());
        var name = CatagoryName.Create(command.Name);
        if (name.IsFailure) return Result<Guid>.Failure(name.Errors.ToArray());
        var description = WorkPlanningInput.Description(command.Description);
        if (description.IsFailure) return Result<Guid>.Failure(description.Errors.ToArray());

        var department = await work.GetDepartmentAsync(departmentId.Value, ct);
        if (department is null) return Result<Guid>.Failure(WorkPlanningErrors.DepartmentNotFound);

        var managed = await work.GetManagedDepartmentIdsAsync(actor.Value.Id, ct);
        if (planning.CanPlanIn(actor.Value, department, managed).IsFailure)
            return Result<Guid>.Failure(WorkPlanningErrors.Forbidden);

        var reviewers = await CategoryReviewerInput.PrepareAsync(command.ReviewerIds, department, work, accounts, ct);
        if (reviewers.IsFailure) return Result<Guid>.Failure(reviewers.Errors.ToArray());

        var visibility = await CategoryVisibilityInput.PrepareAsync(command.Visibility, command.VisibleDepartmentIds, work, ct);
        if (visibility.IsFailure) return Result<Guid>.Failure(visibility.Errors.ToArray());

        CatagoryId? parentId = null;
        if (command.ParentId is not null)
        {
            var parent = CatagoryId.Create(command.ParentId.Value);
            if (parent.IsFailure) return Result<Guid>.Failure(parent.Errors.ToArray());
            parentId = parent.Value;
        }

        var catagory = planning.CreateCatagory(actor.Value, department, managed, name.Value, command.InternalOnly,
            description.Value, clock.GetUtcNow().UtcDateTime, parentId, visibility.Value.Visibility);
        if (catagory.IsFailure) return Result<Guid>.Failure(catagory.Errors.ToArray());

        var granted = await CategoryReviewerInput.ApplyAsync(catagory.Value.Id, reviewers.Value, work, ct);
        if (granted.IsFailure) return Result<Guid>.Failure(granted.Errors.ToArray());

        await CategoryVisibilityInput.ApplyAsync(catagory.Value.Id, visibility.Value, work, ct);
        return Result<Guid>.Success(catagory.Value.Id.Value);
    }
}

public sealed class CreateWorkItemHandler(
    AccountAccess access,
    IWorkPlanningRepository work,
    IEmployeeAccessRepository employees,
    WorkPlanningDomainService planning,
    TimeProvider clock) : ICommandHandler<CreateWorkItemCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(CreateWorkItemCommand command, CancellationToken ct = default)
    {
        var actor = await access.RequireEmployeeAsync(command.ActorId, ct);
        if (actor.IsFailure) return Result<Guid>.Failure(WorkPlanningErrors.Forbidden);

        var catagoryId = CatagoryId.Create(command.CategoryId);
        if (catagoryId.IsFailure) return Result<Guid>.Failure(catagoryId.Errors.ToArray());
        var name = TaskName.Create(command.Name);
        if (name.IsFailure) return Result<Guid>.Failure(name.Errors.ToArray());
        var description = WorkPlanningInput.Description(command.Description);
        if (description.IsFailure) return Result<Guid>.Failure(description.Errors.ToArray());
        var kind = WorkPlanningInput.Kind(command.Kind);
        if (kind.IsFailure) return Result<Guid>.Failure(kind.Errors.ToArray());

        var department = await work.GetDepartmentByCatagoryAsync(catagoryId.Value, ct);
        if (department is null) return Result<Guid>.Failure(WorkPlanningErrors.CategoryNotFound);

        var managed = await work.GetManagedDepartmentIdsAsync(actor.Value.Id, ct);
        var planningAccess = planning.CanPlanIn(actor.Value, department, managed);
        if (planningAccess.IsFailure)
            return Result<Guid>.Failure(WorkPlanningErrors.Forbidden);

        var prepared = await WorkAssignmentInput.PrepareAsync(command.Assignments, department, work, employees, ct);
        if (prepared.IsFailure) return Result<Guid>.Failure(prepared.Errors.ToArray());

        var task = planning.CreateWork(actor.Value, department, managed, catagoryId.Value, name.Value,
            description.Value, kind.Value, command.AssignmentOnly, clock.GetUtcNow().UtcDateTime);

        if (task.IsFailure) return Result<Guid>.Failure(task.Errors.ToArray());

        var taskAssignments = WorkAssignmentInput.ToAssignments(task.Value.Id, prepared.Value);
        if (taskAssignments.Count > 0)
            await work.AddAssignmentsAsync(taskAssignments, ct);

        return Result<Guid>.Success(task.Value.Id.Value);
    }
}

public sealed class UpdateCategoryHandler(
    AccountAccess access,
    IAccountRepository accounts,
    IWorkPlanningRepository work,
    WorkPlanningDomainService planning) : ICommandHandler<UpdateCategoryCommand, bool>
{
    public async Task<Result<bool>> HandleAsync(UpdateCategoryCommand command, CancellationToken ct = default)
    {
        var actor = await access.RequireEmployeeAsync(command.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Failure(WorkPlanningErrors.Forbidden);

        var catagoryId = CatagoryId.Create(command.CategoryId);
        if (catagoryId.IsFailure) return Result<bool>.Failure(catagoryId.Errors.ToArray());
        var name = CatagoryName.Create(command.Name);
        if (name.IsFailure) return Result<bool>.Failure(name.Errors.ToArray());
        var description = WorkPlanningInput.Description(command.Description);
        if (description.IsFailure) return Result<bool>.Failure(description.Errors.ToArray());

        var department = await work.GetDepartmentByCatagoryAsync(catagoryId.Value, ct);
        if (department is null) return Result<bool>.Failure(WorkPlanningErrors.CategoryNotFound);

        var managed = await work.GetManagedDepartmentIdsAsync(actor.Value.Id, ct);
        if (planning.CanPlanIn(actor.Value, department, managed).IsFailure)
            return Result<bool>.Failure(WorkPlanningErrors.Forbidden);

        if (command.Visibility is null && command.VisibleDepartmentIds is not null)
            return Result<bool>.Failure(new Error("VisibilityRequired", "A visibility is required together with the visible departments."));
        CategoryVisibilityInput.Prepared? visibility = null;
        if (command.Visibility is not null)
        {
            var prepared = await CategoryVisibilityInput.PrepareAsync(command.Visibility, command.VisibleDepartmentIds, work, ct);
            if (prepared.IsFailure) return Result<bool>.Failure(prepared.Errors.ToArray());
            visibility = prepared.Value;
        }

        // The charged department is only looked up when it changes. Reviewers are checked against the department
        // the category ends up in.
        Department? target = null;
        if (command.DepartmentId is not null && command.DepartmentId != department.Id.Value)
        {
            var targetId = DepartmentId.Create(command.DepartmentId.Value);
            if (targetId.IsFailure) return Result<bool>.Failure(targetId.Errors.ToArray());
            target = await work.GetDepartmentAsync(targetId.Value, ct);
            if (target is null) return Result<bool>.Failure(WorkPlanningErrors.DepartmentNotFound);
        }

        IReadOnlyList<Domain.Aggregate.Employee>? reviewers = null;
        if (command.ReviewerIds is not null)
        {
            var prepared = await CategoryReviewerInput.PrepareAsync(command.ReviewerIds, target ?? department, work, accounts, ct);
            if (prepared.IsFailure) return Result<bool>.Failure(prepared.Errors.ToArray());
            reviewers = prepared.Value;
        }

        var updated = planning.UpdateCatagory(actor.Value, department, managed, catagoryId.Value, name.Value, description.Value);
        if (updated.IsFailure) return Result<bool>.Failure(updated.Errors.ToArray());

        if (target is not null)
        {
            var moved = await ChangeChargedDepartmentAsync(actor.Value, department, target, managed, catagoryId.Value,
                keepsReviewers: reviewers is null, ct);
            if (moved.IsFailure) return Result<bool>.Failure(moved.Errors.ToArray());
        }

        if (visibility is not null)
        {
            var changed = planning.UpdateCatagoryVisibility(actor.Value, target ?? department, managed, catagoryId.Value,
                visibility.Visibility);
            if (changed.IsFailure) return Result<bool>.Failure(changed.Errors.ToArray());
            await CategoryVisibilityInput.ApplyAsync(catagoryId.Value, visibility, work, ct);
        }

        if (reviewers is not null)
        {
            var granted = await CategoryReviewerInput.ApplyAsync(catagoryId.Value, reviewers, work, ct);
            if (granted.IsFailure) return Result<bool>.Failure(granted.Errors.ToArray());
        }

        return Result<bool>.Success(true);
    }

    // Reviewers and assignees must belong to the new department, since the category and its work move with it.
    private async Task<Result> ChangeChargedDepartmentAsync(Employee actor, Department source, Department target,
        IReadOnlyCollection<DepartmentId> managed, CatagoryId catagoryId, bool keepsReviewers, CancellationToken ct)
    {
        var tree = source.Catagories
            .Where(item => item.Id == catagoryId || item.ParentId == catagoryId)
            .ToArray();
        var treeIds = tree.Select(item => item.Id).ToArray();

        var timeIsRegistered = await work.HasTimeRegisteredAsync(treeIds, ct);
        var allowed = planning.CanChangeChargedDepartment(actor, source, target, managed, timeIsRegistered);
        if (allowed.IsFailure) return allowed;

        if (keepsReviewers)
        {
            foreach (var reviewer in await work.ListReviewersAsync(treeIds, ct))
                if (!await work.IsDepartmentStaffAsync(reviewer.EmployeeId, target.Id, ct))
                    return Result.Failure(new Error("ReviewerDepartmentForbidden",
                        "Reviewers must belong to the category's department."));
        }

        var taskIds = tree.SelectMany(item => item.Tasks).Select(task => task.Id).ToArray();
        foreach (var assignment in await work.ListAssignmentsAsync(taskIds, ct))
            if (!await work.IsDepartmentMemberAsync(assignment.AssignedTo, target.Id, ct))
                return Result.Failure(new Error("AssigneeDepartmentForbidden",
                    "Employees can only be assigned work in their department."));

        // Everything was checked before the move, so a rejected change leaves the category where it was.
        return planning.ChangeChargedDepartment(actor, source, target, managed, catagoryId, timeIsRegistered);
    }
}

public sealed class UpdateWorkItemHandler(
    AccountAccess access,
    IWorkPlanningRepository work,
    IEmployeeAccessRepository employees,
    WorkPlanningDomainService planning) : ICommandHandler<UpdateWorkItemCommand, bool>
{
    public async Task<Result<bool>> HandleAsync(UpdateWorkItemCommand command, CancellationToken ct = default)
    {
        var actor = await access.RequireEmployeeAsync(command.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Failure(WorkPlanningErrors.Forbidden);

        var taskId = TaskId.Create(command.WorkItemId);
        if (taskId.IsFailure) return Result<bool>.Failure(taskId.Errors.ToArray());
        var name = TaskName.Create(command.Name);
        if (name.IsFailure) return Result<bool>.Failure(name.Errors.ToArray());
        var description = WorkPlanningInput.Description(command.Description);
        if (description.IsFailure) return Result<bool>.Failure(description.Errors.ToArray());
        var kind = WorkPlanningInput.Kind(command.Kind);
        if (kind.IsFailure) return Result<bool>.Failure(kind.Errors.ToArray());

        var department = await work.GetDepartmentByTaskAsync(taskId.Value, ct);
        if (department is null) return Result<bool>.Failure(WorkPlanningErrors.WorkItemNotFound);

        var managed = await work.GetManagedDepartmentIdsAsync(actor.Value.Id, ct);
        if (planning.CanPlanIn(actor.Value, department, managed).IsFailure)
            return Result<bool>.Failure(WorkPlanningErrors.Forbidden);

        var prepared = await WorkAssignmentInput.PrepareAsync(command.Assignments, department, work, employees, ct);
        if (prepared.IsFailure) return Result<bool>.Failure(prepared.Errors.ToArray());

        var updated = planning.UpdateWork(actor.Value, department, managed, taskId.Value, name.Value,
            description.Value, kind.Value, command.AssignmentOnly);
        if (updated.IsFailure) return Result<bool>.Failure(updated.Errors.ToArray());

        await work.ReplaceAssignmentsAsync(taskId.Value, WorkAssignmentInput.ToAssignments(taskId.Value, prepared.Value), ct);
        return Result<bool>.Success(true);
    }
}

public sealed class SetCategoryActiveHandler(
    AccountAccess access,
    IWorkPlanningRepository work,
    WorkPlanningDomainService planning,
    TimeProvider clock) : ICommandHandler<SetCategoryActiveCommand, bool>
{
    public async Task<Result<bool>> HandleAsync(SetCategoryActiveCommand command, CancellationToken ct = default)
    {
        var actor = await access.RequireEmployeeAsync(command.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Failure(WorkPlanningErrors.Forbidden);

        var catagoryId = CatagoryId.Create(command.CategoryId);
        if (catagoryId.IsFailure) return Result<bool>.Failure(catagoryId.Errors.ToArray());

        var department = await work.GetDepartmentByCatagoryAsync(catagoryId.Value, ct);
        if (department is null) return Result<bool>.Failure(WorkPlanningErrors.CategoryNotFound);

        var managed = await work.GetManagedDepartmentIdsAsync(actor.Value.Id, ct);
        if (planning.CanPlanIn(actor.Value, department, managed).IsFailure)
            return Result<bool>.Failure(WorkPlanningErrors.Forbidden);

        var changed = planning.SetCatagoryActive(actor.Value, department, managed, catagoryId.Value, command.Active,
            clock.GetUtcNow().UtcDateTime);
        return changed.IsFailure ? Result<bool>.Failure(changed.Errors.ToArray()) : Result<bool>.Success(true);
    }
}

public sealed class SetWorkItemActiveHandler(
    AccountAccess access,
    IWorkPlanningRepository work,
    WorkPlanningDomainService planning,
    TimeProvider clock) : ICommandHandler<SetWorkItemActiveCommand, bool>
{
    public async Task<Result<bool>> HandleAsync(SetWorkItemActiveCommand command, CancellationToken ct = default)
    {
        var actor = await access.RequireEmployeeAsync(command.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Failure(WorkPlanningErrors.Forbidden);

        var taskId = TaskId.Create(command.WorkItemId);
        if (taskId.IsFailure) return Result<bool>.Failure(taskId.Errors.ToArray());

        var department = await work.GetDepartmentByTaskAsync(taskId.Value, ct);
        if (department is null) return Result<bool>.Failure(WorkPlanningErrors.WorkItemNotFound);

        var managed = await work.GetManagedDepartmentIdsAsync(actor.Value.Id, ct);
        if (planning.CanPlanIn(actor.Value, department, managed).IsFailure)
            return Result<bool>.Failure(WorkPlanningErrors.Forbidden);

        var changed = planning.SetWorkActive(actor.Value, department, managed, taskId.Value, command.Active,
            clock.GetUtcNow().UtcDateTime);
        return changed.IsFailure ? Result<bool>.Failure(changed.Errors.ToArray()) : Result<bool>.Success(true);
    }
}

internal static class CategoryReviewerInput
{
    /// <summary>Loads the reviewers (tracked): active employees, each once, members or managers of the department.</summary>
    public static async Task<Result<IReadOnlyList<Employee>>> PrepareAsync(
        IReadOnlyList<Guid>? reviewerIds, Department department,
        IWorkPlanningRepository work, IAccountRepository accounts, CancellationToken ct)
    {
        var reviewers = new List<Employee>();
        foreach (var id in (reviewerIds ?? []).Distinct())
        {
            var employeeId = EmployeeId.Create(id);
            if (employeeId.IsFailure) return Fail(employeeId.Errors.ToArray());
            var employee = await accounts.GetEmployeeAsync(employeeId.Value, ct);
            if (employee is null || !employee.HasPermission(SystemPermission.Employee))
                return Fail(new Error("ReviewerUnavailable", "A reviewer must be an active employee."));
            if (!await work.IsDepartmentStaffAsync(employee.Id, department.Id, ct))
                return Fail(new Error("ReviewerDepartmentForbidden", "Reviewers must belong to the category's department."));
            reviewers.Add(employee);
        }

        return Result<IReadOnlyList<Employee>>.Success(reviewers);
    }

    /// <summary>Makes the employees the category's reviewers and grants them the category reviewer permission.</summary>
    public static async Task<Result> ApplyAsync(
        CatagoryId catagoryId, IReadOnlyList<Employee> reviewers, IWorkPlanningRepository work, CancellationToken ct)
    {
        var links = new List<CatagoryReviewer>(reviewers.Count);
        foreach (var reviewer in reviewers)
        {
            var granted = reviewer.GrantPermission(SystemPermission.CatagoryReviewer);
            if (granted.IsFailure) return granted;
            var link = CatagoryReviewer.Create(reviewer.Id, catagoryId);
            if (link.IsFailure) return Result.Failure(link.Errors.ToArray());
            links.Add(link.Value);
        }

        await work.ReplaceReviewersAsync(catagoryId, links, ct);
        return Result.Success();
    }

    private static Result<IReadOnlyList<Employee>> Fail(params Error[] errors) =>
        Result<IReadOnlyList<Employee>>.Failure(errors);
}

internal static class CategoryVisibilityInput
{
    public sealed record Prepared(CatagoryVisibility Visibility, IReadOnlyList<DepartmentId> Departments);

    /// <summary>
    /// A missing visibility means selected departments. Everyone takes no departments; selected departments must
    /// exist and are counted once. The charged department always sees its own category and needs no entry.
    /// </summary>
    public static async Task<Result<Prepared>> PrepareAsync(
        string? visibility, IReadOnlyList<Guid>? departmentIds, IWorkPlanningRepository work, CancellationToken ct)
    {
        var parsed = visibility is null
            ? Result<CatagoryVisibility>.Success(CatagoryVisibility.SelectedDepartments)
            : WorkPlanningInput.Visibility(visibility);
        if (parsed.IsFailure) return Result<Prepared>.Failure(parsed.Errors.ToArray());

        var ids = new List<DepartmentId>();
        foreach (var id in (departmentIds ?? []).Distinct())
        {
            var departmentId = DepartmentId.Create(id);
            if (departmentId.IsFailure) return Result<Prepared>.Failure(departmentId.Errors.ToArray());
            ids.Add(departmentId.Value);
        }

        if (parsed.Value == CatagoryVisibility.Everyone && ids.Count > 0)
            return Result<Prepared>.Failure(new Error("VisibleDepartmentsNotAllowed",
                "Departments cannot be selected when the category is visible to everyone."));

        if (ids.Count > 0 && (await work.ListExistingDepartmentsAsync(ids, ct)).Count != ids.Count)
            return Result<Prepared>.Failure(new Error("VisibleDepartmentNotFound", "A selected department could not be found."));

        return Result<Prepared>.Success(new Prepared(parsed.Value, ids));
    }

    public static Task ApplyAsync(CatagoryId catagoryId, Prepared prepared, IWorkPlanningRepository work, CancellationToken ct) =>
        work.ReplaceVisibleDepartmentsAsync(
            catagoryId,
            prepared.Departments.Select(department => CatagoryVisibleDepartment.Create(catagoryId, department).Value).ToArray(),
            ct);
}

internal static class WorkAssignmentInput
{
    public sealed record Prepared(EmployeeId EmployeeId, PlannedDuration Duration, TargetCompletionDate Deadline);

    /// <summary>Validates assignees: active employees, each once, all members of the owning department.</summary>
    public static async Task<Result<IReadOnlyList<Prepared>>> PrepareAsync(
        IReadOnlyList<WorkItemAssignmentInput>? assignments, Department department,
        IWorkPlanningRepository work, IEmployeeAccessRepository employees, CancellationToken ct)
    {
        var seen = new HashSet<Guid>();
        var prepared = new List<Prepared>();
        foreach (var assignment in assignments ?? [])
        {
            if (assignment.EmployeeId == Guid.Empty)
                return Fail(new Error("AssigneeRequired", "An employee is required for each assignment."));
            if (!seen.Add(assignment.EmployeeId))
                return Fail(new Error("DuplicateAssignee", "An employee can only be assigned once to a work item."));

            var employeeId = EmployeeId.Create(assignment.EmployeeId).Value;
            var assignee = await employees.GetWithAccessesAsync(employeeId, ct);
            if (assignee is null || !assignee.HasPermission(SystemPermission.Employee))
                return Fail(new Error("AssigneeUnavailable", "The assignee must be an active employee."));
            if (!await work.IsDepartmentMemberAsync(employeeId, department.Id, ct))
                return Fail(new Error("AssigneeDepartmentForbidden", "Employees can only be assigned work in their department."));

            var duration = PlannedDuration.Create(assignment.ExpectedHours);
            if (duration.IsFailure) return Fail(duration.Errors.ToArray());
            var deadline = TargetCompletionDate.Create(assignment.ExpectedDeadline);
            if (deadline.IsFailure) return Fail(deadline.Errors.ToArray());

            prepared.Add(new Prepared(employeeId, duration.Value, deadline.Value));
        }

        return Result<IReadOnlyList<Prepared>>.Success(prepared);
    }

    public static IReadOnlyList<TaskAssignment> ToAssignments(TaskId taskId, IReadOnlyList<Prepared> prepared) =>
        prepared
            .Select(item => TaskAssignment.Create(taskId, item.EmployeeId, item.Duration, item.Deadline).Value)
            .ToArray();

    private static Result<IReadOnlyList<Prepared>> Fail(params Error[] errors) =>
        Result<IReadOnlyList<Prepared>>.Failure(errors);
}

public sealed class ListPlannableCategoriesHandler(AccountAccess access, IWorkPlanningRepository work)
    : IQueryHandler<ListPlannableCategoriesQuery, Result<IReadOnlyList<PlannableCategoryDto>>>
{
    public async Task<Result<IReadOnlyList<PlannableCategoryDto>>> HandleAsync(ListPlannableCategoriesQuery query)
    {
        var actor = await access.RequireEmployeeAsync(query.ActorId);
        if (actor.IsFailure) return Result<IReadOnlyList<PlannableCategoryDto>>.Failure(WorkPlanningErrors.Forbidden);
        var me = actor.Value;

        IReadOnlyList<Department> departments;
        if (me.HasPermission(SystemPermission.Administrator))
            departments = await work.ListDepartmentsWithWorkAsync(null);
        else if (DepartmentStaffingDomainService.HasManagerAccess(me))
            departments = await work.ListDepartmentsWithWorkAsync(await work.GetManagedDepartmentIdsAsync(me.Id));
        else
            return Result<IReadOnlyList<PlannableCategoryDto>>.Failure(WorkPlanningErrors.Forbidden);

        var taskIds = departments
            .SelectMany(department => department.Catagories)
            .SelectMany(catagory => catagory.Tasks)
            .Select(task => task.Id)
            .ToArray();
        var assignments = (await work.ListAssignmentsAsync(taskIds)).ToLookup(assignment => assignment.TaskId);
        var catagoryIds = departments.SelectMany(department => department.Catagories).Select(catagory => catagory.Id).ToArray();
        var reviewers = (await work.ListReviewersAsync(catagoryIds))
            .ToLookup(reviewer => reviewer.CatagoryId, reviewer => reviewer.EmployeeId);
        var visibleDepartments = (await work.ListVisibleDepartmentsAsync(catagoryIds))
            .ToLookup(link => link.CatagoryId, link => link.DepartmentId);

        // The charged department is locked once time is registered under a category or one of its subcategories.
        // A subcategory follows its parent, so it is locked together with the parent.
        var withTime = await work.ListCatagoriesWithTimeAsync(catagoryIds);
        bool IsLocked(Catagory catagory, IEnumerable<Catagory> siblings)
        {
            var rootId = catagory.ParentId ?? catagory.Id;
            return siblings.Any(item => (item.Id == rootId || item.ParentId == rootId) && withTime.Contains(item.Id));
        }

        return Result<IReadOnlyList<PlannableCategoryDto>>.Success(departments
            .SelectMany(department => department.Catagories.Select(catagory =>
                WorkPlanningProjection.Category(department, catagory, assignments, reviewers, visibleDepartments,
                    IsLocked(catagory, department.Catagories))))
            .OrderBy(category => category.DepartmentName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(category => category.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray());
    }
}

internal static class WorkPlanningErrors
{
    public static readonly Error Forbidden = new("WorkPlanningForbidden",
        "Only a manager of the owning department or an administrator can plan work here.");
    public static readonly Error DepartmentNotFound = new("DepartmentNotFound", "The department could not be found.");
    public static readonly Error CategoryNotFound = new("CategoryNotFound", "The category could not be found.");
    public static readonly Error WorkItemNotFound = new("WorkItemNotFound", "The work item could not be found.");
}
