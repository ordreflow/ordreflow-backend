namespace Domain.ValueObjects;

/// <summary>
/// Who may browse and select a category (FR-19). It never grants access to other employees' time entries (SEC-02).
/// The charged department can always see its own category.
/// </summary>
public enum CatagoryVisibility
{
    SelectedDepartments = 1,
    Everyone = 2
}
