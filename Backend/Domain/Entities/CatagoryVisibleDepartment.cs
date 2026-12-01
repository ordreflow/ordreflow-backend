using Core.Tools.OperationResult;
using Domain.ValueObjects;

namespace Domain.Entities;

/// <summary>A department, besides the charged one, whose members can see a category with selected-department visibility.</summary>
public sealed class CatagoryVisibleDepartment
{
    public CatagoryId CatagoryId { get; set; } = null!;
    public DepartmentId DepartmentId { get; set; } = null!;

    public static Result<CatagoryVisibleDepartment> Create(CatagoryId catagoryId, DepartmentId departmentId) =>
        catagoryId is null || departmentId is null
            ? Result<CatagoryVisibleDepartment>.Failure(new Error("VisibleDepartmentRequired", "A category and a department are required."))
            : Result<CatagoryVisibleDepartment>.Success(new CatagoryVisibleDepartment { CatagoryId = catagoryId, DepartmentId = departmentId });
}
