namespace WebAPI.Contracts.Accounts;

/// <summary>
/// ParentId makes the category a subcategory of a top-level category in the same department, so it is charged to the
/// same department. Visibility is "SelectedDepartments" (the default) or "Everyone"; VisibleDepartmentIds lists the
/// departments, besides the charged one, that can see the category.
/// </summary>
public sealed record CreateCategoryRequest(
    string Name,
    bool InternalOnly = false,
    string? Description = null,
    IReadOnlyList<Guid>? ReviewerIds = null,
    Guid? ParentId = null,
    string? Visibility = null,
    IReadOnlyList<Guid>? VisibleDepartmentIds = null);

/// <summary>Kind is "Project", "Ticket" or "Task" (default). Assignment-only work is selectable by assignees only.</summary>
public sealed record CreateWorkItemRequest(
    string Name,
    string? Description = null,
    string? Kind = null,
    bool AssignmentOnly = false,
    IReadOnlyList<CreateWorkItemAssignmentRequest>? Assignments = null);

public sealed record CreateWorkItemAssignmentRequest(Guid EmployeeId, decimal ExpectedHours, DateOnly ExpectedDeadline);

/// <summary>
/// A non-null reviewer list replaces the category's reviewers. Visibility and VisibleDepartmentIds are applied together,
/// and both are left unchanged when Visibility is null. A different DepartmentId changes the charged department of a
/// top-level category (its subcategories follow), but only while no time is registered under it.
/// </summary>
public sealed record UpdateCategoryRequest(
    string Name,
    string? Description = null,
    IReadOnlyList<Guid>? ReviewerIds = null,
    Guid? DepartmentId = null,
    string? Visibility = null,
    IReadOnlyList<Guid>? VisibleDepartmentIds = null);

/// <summary>Replaces the work item's details and its assignments.</summary>
public sealed record UpdateWorkItemRequest(
    string Name,
    string? Description = null,
    string? Kind = null,
    bool AssignmentOnly = false,
    IReadOnlyList<CreateWorkItemAssignmentRequest>? Assignments = null);
