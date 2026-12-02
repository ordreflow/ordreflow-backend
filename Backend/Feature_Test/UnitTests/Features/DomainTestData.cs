using Domain.Aggregate;
using Domain.Entities;
using Domain.ValueObjects;
using WorkTask = Domain.Entities.Task;

namespace Feature_Test.UnitTests.Features;

/// <summary>
/// Shared builders for the use-case domain tests. They only use the public domain API, so every
/// scenario is built the same way the application layer builds it.
/// </summary>
internal static class DomainTestData
{
    // 2026-10-05 is a Monday.
    public static readonly DateOnly Today = new(2026, 10, 5);
    public static readonly DateTime Now = new(2026, 10, 5, 8, 0, 0, DateTimeKind.Utc);

    public static Employee NewEmployee(params SystemPermission[] permissions)
    {
        var employee = Employee.Create("Test Employee", $"e{Guid.NewGuid():N}@example.com", Now).Value;
        foreach (var permission in permissions)
            Assert.True(employee.GrantPermission(permission).IsSuccess);
        return employee;
    }

    public static EmployeeId NewEmployeeId() => EmployeeId.Create(Guid.NewGuid()).Value;
    public static TaskId NewTaskId() => TaskId.Create(Guid.NewGuid()).Value;

    public static Department NewDepartment(string name = "Engineering") =>
        Department.Create(DepartmentName.Create(name).Value).Value;

    public static Catagory AddCategory(Department department, bool internalOnly = false, CatagoryId? parentId = null,
        CatagoryVisibility visibility = CatagoryVisibility.SelectedDepartments, string name = "Customer project") =>
        department.AddCatagory(NewEmployeeId(), CatagoryName.Create(name).Value, internalOnly, Now, null, parentId, visibility).Value;

    public static WorkTask AddTask(Department department, CatagoryId categoryId, bool assignmentOnly = false,
        WorkItemKind kind = WorkItemKind.Task, string name = "Implementation") =>
        department.AddTask(categoryId, TaskName.Create(name).Value, Now, null, kind, assignmentOnly).Value;

    public static WorkDate Date(DateOnly value) => WorkDate.Create(value).Value;
    public static WorkDatePeriod Period(DateOnly from, DateOnly through) => WorkDatePeriod.Create(Date(from), Date(through)).Value;
    public static WorkDatePeriod CurrentWeek => Period(Today, Today.AddDays(6));
    public static Duration Hours(decimal hours) => Duration.Create(hours).Value;
    public static TimeEntryDescription Text(string value = "Work") => TimeEntryDescription.Create(value).Value;

    /// <summary>A newly registered entry. Registration submits directly, so it is ReadyForApproval.</summary>
    public static TimeEntry ReadyEntry(EmployeeId owner, TaskId? taskId = null, DateOnly? workDate = null,
        decimal hours = 7.5m, DateTime? recordedAtUtc = null)
    {
        var date = workDate ?? Today;
        return TimeEntry.Record(owner, taskId ?? NewTaskId(), Date(date), Hours(hours), Text(),
            Period(date, date), recordedAtUtc ?? Now).Value;
    }

    /// <summary>An entry approved by another reviewer one minute after it was registered.</summary>
    public static TimeEntry ApprovedEntry(EmployeeId owner, DateOnly? workDate = null, decimal hours = 7.5m)
    {
        var entry = ReadyEntry(owner, workDate: workDate, hours: hours);
        Assert.True(entry.Approve(NewEmployeeId(), Now.AddMinutes(1), allowSelfReview: false).IsSuccess);
        return entry;
    }

    /// <summary>An entry rejected by another reviewer one minute after it was registered.</summary>
    public static TimeEntry RejectedEntry(EmployeeId owner, string reason = "Wrong task", DateOnly? workDate = null)
    {
        var entry = ReadyEntry(owner, workDate: workDate);
        Assert.True(entry.Reject(NewEmployeeId(), reason, Now.AddMinutes(1), allowSelfReview: false).IsSuccess);
        return entry;
    }

    public static string Code(Core.Tools.OperationResult.Result result) => Assert.Single(result.Errors).Code;
}
