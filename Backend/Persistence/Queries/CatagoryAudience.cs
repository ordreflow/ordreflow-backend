using Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Persistence.Queries;

/// <summary>
/// Which categories an employee may browse and select (FR-19, SEC-02): the ones charged to a department they belong
/// to, the ones visible to a department they belong to, and the ones visible to everyone. A subcategory is only
/// visible together with its parent, so it never reaches more people than the parent does. Visibility does not grant
/// access to anyone's time entries.
/// </summary>
internal static class CatagoryAudience
{
    public static async Task<IReadOnlyList<CatagoryId>> VisibleToAsync(
        AppDbContext context, EmployeeId employee, CancellationToken ct = default)
    {
        var memberOf = context.DepartmentEmployees.AsNoTracking()
            .Where(member => member.EmployeeId == employee)
            .Select(member => member.DepartmentId);
        var visibleTo = context.CatagoryVisibleDepartments.AsNoTracking();

        var inAudience = await context.Catagories.AsNoTracking()
            .Where(catagory => catagory.Visibility == CatagoryVisibility.Everyone
                || memberOf.Contains(catagory.DepartmentId)
                || visibleTo.Any(link => link.CatagoryId == catagory.Id && memberOf.Contains(link.DepartmentId)))
            .Select(catagory => new { catagory.Id, catagory.ParentId })
            .ToListAsync(ct);

        var ids = inAudience.Select(catagory => catagory.Id).ToHashSet();
        return inAudience
            .Where(catagory => catagory.ParentId is null || ids.Contains(catagory.ParentId))
            .Select(catagory => catagory.Id)
            .ToList();
    }
}
