namespace Domain.ValueObjects;

// Backend-resolved cross-aggregate facts for one employee and one work item.
// IsInAudience: the employee belongs to the category's charged department or to a department it is visible to,
// or the category is visible to everyone (FR-19). A subcategory is never visible to more people than its parent.
public sealed record TimeRegistrationAccess(bool IsInAudience, bool HasAssignments, bool IsAssigned);
