namespace Application.Commands;

/// <summary>
/// Creates a category charged to the department, or a subcategory when <paramref name="ParentId"/> is given (FR-19).
/// Internal-only categories are visible to their audience only, even for assignees. The visibility is
/// "SelectedDepartments" (the default: the charged department plus <paramref name="VisibleDepartmentIds"/>) or
/// "Everyone". Reviewers must be active members or managers of the department and receive the category reviewer
/// permission.
/// </summary>
public sealed record CreateCategoryCommand(
    Guid ActorId,
    Guid DepartmentId,
    string Name,
    bool InternalOnly,
    string? Description,
    IReadOnlyList<Guid>? ReviewerIds = null,
    Guid? ParentId = null,
    string? Visibility = null,
    IReadOnlyList<Guid>? VisibleDepartmentIds = null);

/// <summary>
/// Creates a project, ticket or task under a category (FR-08). Assignment-only work can only be selected by its
/// assignees; otherwise it is general work within the category's visibility.
/// </summary>
public sealed record CreateWorkItemCommand(
    Guid ActorId,
    Guid CategoryId,
    string Name,
    string? Description,
    string? Kind,
    bool AssignmentOnly,
    IReadOnlyList<WorkItemAssignmentInput>? Assignments = null);

public sealed record WorkItemAssignmentInput(Guid EmployeeId, decimal ExpectedHours, DateOnly ExpectedDeadline);

/// <summary>
/// Changes a category's name and description. A non-null reviewer list replaces the category's reviewers; null
/// leaves them unchanged. A <paramref name="Visibility"/> replaces the visibility together with
/// <paramref name="VisibleDepartmentIds"/>; null leaves both unchanged. A different <paramref name="DepartmentId"/>
/// changes the charged department of a top-level category, but only while no time is registered under it (SEC-08).
/// </summary>
public sealed record UpdateCategoryCommand(
    Guid ActorId,
    Guid CategoryId,
    string Name,
    string? Description,
    IReadOnlyList<Guid>? ReviewerIds = null,
    Guid? DepartmentId = null,
    string? Visibility = null,
    IReadOnlyList<Guid>? VisibleDepartmentIds = null);

/// <summary>
/// Changes a work item and replaces its assignments. Work stays in its category (SEC-08); assignees must belong to
/// the owning department.
/// </summary>
/// <summary>
/// Activates or deactivates a category. A deactivated category and all its work cannot be selected for time
/// registration or receive new work; existing time entries are kept.
/// </summary>
public sealed record SetCategoryActiveCommand(Guid ActorId, Guid CategoryId, bool Active);

/// <summary>Activates or deactivates a work item. Deactivated work cannot be selected for time registration.</summary>
public sealed record SetWorkItemActiveCommand(Guid ActorId, Guid WorkItemId, bool Active);

public sealed record UpdateWorkItemCommand(
    Guid ActorId,
    Guid WorkItemId,
    string Name,
    string? Description,
    string? Kind,
    bool AssignmentOnly,
    IReadOnlyList<WorkItemAssignmentInput>? Assignments);
