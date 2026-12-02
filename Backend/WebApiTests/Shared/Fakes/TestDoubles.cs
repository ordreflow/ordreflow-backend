using Application.Exports;
using Application.Interfaces;
using Core.Tools.OperationResult;
using Domain.Aggregate;
using Domain.Interfaces;
using Domain.ValueObjects;
using Task = System.Threading.Tasks.Task;

namespace WebApiTests.Shared.Fakes;

/// <summary>A clock that always reports the same instant.</summary>
public sealed class TestClock(DateTimeOffset? now = null) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now ?? new DateTimeOffset(2026, 10, 5, 8, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Records login provisioning instead of touching ASP.NET Identity.</summary>
public sealed class StubProvisioner : IEmployeeAccountProvisioner
{
    public List<(Guid EmployeeId, string Email, string Password)> Created { get; } = new();
    public List<(Guid EmployeeId, string Password)> PasswordsSet { get; } = new();
    public Result NextResult { get; set; } = Result.Success();

    public Task<Result> CreateAsync(Guid employeeId, string email, string password)
    {
        if (NextResult.IsSuccess) Created.Add((employeeId, email, password));
        return Task.FromResult(NextResult);
    }

    public Task<Result> SetPasswordAsync(Guid employeeId, string password)
    {
        if (NextResult.IsSuccess) PasswordsSet.Add((employeeId, password));
        return Task.FromResult(NextResult);
    }
}

/// <summary>Returns prepared accessible work and records how it was asked for.</summary>
public sealed class StubAccessibleWork : IAccessibleWorkQuery
{
    public List<AccessibleWorkDto> Items { get; } = new();
    public EmployeeId? RequestedBy { get; private set; }
    public bool? RequestedAssignedToMe { get; private set; }

    public Task<IReadOnlyList<AccessibleWorkDto>> ListAsync(EmployeeId employee, bool assignedToMeOnly, CancellationToken ct = default)
    {
        RequestedBy = employee;
        RequestedAssignedToMe = assignedToMeOnly;
        return Task.FromResult<IReadOnlyList<AccessibleWorkDto>>(Items.ToArray());
    }

    public Task<AccessibleWorkDto?> GetAsync(EmployeeId employee, TaskId task, CancellationToken ct = default)
    {
        RequestedBy = employee;
        return Task.FromResult(Items.FirstOrDefault(item => item.Id == task.Value));
    }
}

/// <summary>In-memory time entries for read handlers.</summary>
public sealed class InMemoryTimeEntries : ITimeEntryRepository
{
    public List<TimeEntry> Entries { get; } = new();
    public EmployeeId? RequestedEmployee { get; private set; }

    public Task<IReadOnlyList<TimeEntry>> GetByEmployeeIdAsync(EmployeeId employeeId)
    {
        RequestedEmployee = employeeId;
        return Task.FromResult<IReadOnlyList<TimeEntry>>(Entries.Where(entry => entry.EmployeeId == employeeId).ToArray());
    }

    public Task<TimeEntry?> GetAsync(TimeEntryId id) => Task.FromResult(Entries.FirstOrDefault(entry => entry.Id == id));
    public Task<TimeEntry?> GetWithHistoryAsync(TimeEntryId id) => GetAsync(id);
    public Task<TimeEntry?> GetWithReviewsAsync(TimeEntryId id) => GetAsync(id);

    public Task AddAsync(TimeEntry entity)
    {
        Entries.Add(entity);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(TimeEntryId id)
    {
        Entries.RemoveAll(entry => entry.Id == id);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TimeEntry>> GetByManagerIdAsync(Guid managerId) => throw new NotSupportedException();
    public Task<IReadOnlyList<TimeEntry>> GetByDateRangeAsync(DateTime from, DateTime to) => throw new NotSupportedException();
    public Task<bool> ExistsForTaskAsync(TaskId taskId) => Task.FromResult(Entries.Any(entry => entry.CurrentTaskId == taskId));
}

/// <summary>In-memory export storage with a prepared approved selection.</summary>
public sealed class InMemoryExports : IExportRepository
{
    public List<ExportCandidate> Approved { get; } = new();
    public List<Export> Saved { get; } = new();
    public HashSet<EmployeeId> KnownEmployees { get; } = new();
    public List<ExportSummaryDto> Summaries { get; } = new();
    public List<ExportEmployeeDto> EmployeeOptions { get; } = new();
    public (int Page, int PageSize)? ListedPage { get; private set; }
    public (string? Search, int Page, int PageSize)? EmployeeSearch { get; private set; }

    public Task<bool> EmployeeExistsAsync(EmployeeId employee, CancellationToken ct) => Task.FromResult(KnownEmployees.Contains(employee));

    public Task<IReadOnlyList<ExportCandidate>> SelectApprovedAsync(DateOnly from, DateOnly to, EmployeeId? employee, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ExportCandidate>>(Approved.Where(item =>
            item.Entry.CurrentWorkDate!.Value >= from && item.Entry.CurrentWorkDate.Value <= to &&
            (employee is null || item.Entry.EmployeeId == employee)).ToArray());

    public Task<Export?> GetAsync(ExportId id, CancellationToken ct) => Task.FromResult(Saved.FirstOrDefault(batch => batch.Id == id));
    public Task<Export?> GetForClosureAsync(ExportId id, CancellationToken ct) => GetAsync(id, ct);

    public Task<IReadOnlyList<ExportSummaryDto>> ListAsync(int page, int pageSize, CancellationToken ct)
    {
        ListedPage = (page, pageSize);
        return Task.FromResult<IReadOnlyList<ExportSummaryDto>>(Summaries.ToArray());
    }

    public Task<IReadOnlyList<ExportEmployeeDto>> EmployeesAsync(string? search, int page, int pageSize, CancellationToken ct)
    {
        EmployeeSearch = (search, page, pageSize);
        return Task.FromResult<IReadOnlyList<ExportEmployeeDto>>(EmployeeOptions.ToArray());
    }

    public Task AddAsync(Export batch, CancellationToken ct)
    {
        Saved.Add(batch);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TimeEntry>> GetEntriesForClosureAsync(IReadOnlyCollection<TimeEntryId> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TimeEntry>>(Approved.Select(item => item.Entry).Where(entry => ids.Contains(entry.Id)).ToArray());
}

/// <summary>Builders shared by the handler tests.</summary>
public static class TestData
{
    public static readonly DateTime Now = new(2026, 10, 5, 8, 0, 0, DateTimeKind.Utc);

    public static Employee Employee(string name = "Test Employee", params SystemPermission[] permissions)
    {
        var employee = Domain.Aggregate.Employee.Create(name, $"e{Guid.NewGuid():N}@example.com", Now).Value;
        foreach (var permission in permissions)
            Assert.True(employee.GrantPermission(permission).IsSuccess);
        return employee;
    }

    public static Department Department(string name = "Engineering") =>
        Domain.Aggregate.Department.Create(DepartmentName.Create(name).Value).Value;

    public static Domain.Entities.Catagory Category(Department department, string name = "Customer project",
        Domain.Entities.Catagory? parent = null) =>
        department.AddCatagory(EmployeeId.Create(Guid.NewGuid()).Value, CatagoryName.Create(name).Value, false, Now,
            null, parent?.Id).Value;

    public static Domain.Entities.Task WorkItem(Department department, Domain.Entities.Catagory category, string name = "Implementation") =>
        department.AddTask(category.Id, TaskName.Create(name).Value, Now).Value;

    public static string Code(Result result) => Assert.Single(result.Errors).Code;
}
