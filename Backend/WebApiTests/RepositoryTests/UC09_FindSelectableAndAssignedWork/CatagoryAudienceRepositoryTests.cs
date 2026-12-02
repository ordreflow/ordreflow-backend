using Domain.Aggregate;
using Domain.ValueObjects;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Persistence;
using Persistence.Queries;
using Persistence.Repositories;
using Catagory = Domain.Entities.Catagory;
using CatagoryVisibleDepartment = Domain.Entities.CatagoryVisibleDepartment;
using DepartmentEmployee = Domain.Entities.DepartmentEmployee;

namespace WebApiTests.RepositoryTests.UC09_FindSelectableAndAssignedWork;

// UC-15 (FR-19, SEC-02): the registration check and the work list use the same category audience, so an employee
// can register time on exactly the work they can find.
public sealed class CatagoryAudienceRepositoryTests
{
    [Fact]
    public async Task Registration_check_and_work_list_agree_on_which_categories_an_employee_can_see()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(); // The in-memory database lives as long as the connection is open.
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await context.Database.EnsureCreatedAsync();

        var creator = Employee.Create("Creator", "creator@test.invalid", DateTime.UtcNow).Value;
        var inA = Employee.Create("In A", "a@test.invalid", DateTime.UtcNow).Value;
        var inB = Employee.Create("In B", "b@test.invalid", DateTime.UtcNow).Value;
        var inBoth = Employee.Create("In both", "both@test.invalid", DateTime.UtcNow).Value;
        var outsider = Employee.Create("Outsider", "outsider@test.invalid", DateTime.UtcNow).Value;
        var a = Department.Create(DepartmentName.Create("A").Value).Value;
        var b = Department.Create(DepartmentName.Create("B").Value).Value;

        var own = Add(a, creator, "Own");
        var open = Add(a, creator, "Open", visibility: CatagoryVisibility.Everyone);
        var shared = Add(a, creator, "Shared");
        var narrowParent = Add(a, creator, "Narrow parent");
        var broadChild = Add(a, creator, "Broad child", narrowParent.Id, CatagoryVisibility.Everyone);
        var broadParent = Add(a, creator, "Broad parent", visibility: CatagoryVisibility.Everyone);
        var narrowChild = Add(a, creator, "Narrow child", broadParent.Id);
        var internalOpen = Add(a, creator, "Internal and open", visibility: CatagoryVisibility.Everyone, internalOnly: true);
        var all = new[] { own, open, shared, narrowParent, broadChild, broadParent, narrowChild, internalOpen };
        var tasks = all.ToDictionary(category => category.Id,
            category => a.AddTask(category.Id, TaskName.Create($"Work in {category.Name.Value}").Value, DateTime.UtcNow).Value);

        context.Employees.AddRange(creator, inA, inB, inBoth, outsider);
        context.Departments.AddRange(a, b);
        context.Catagories.AddRange(all);
        context.Tasks.AddRange(tasks.Values);
        context.DepartmentEmployees.AddRange(
            Member(inA, a), Member(inB, b), Member(inBoth, a), Member(inBoth, b));
        context.CatagoryVisibleDepartments.AddRange(
            CatagoryVisibleDepartment.Create(shared.Id, b.Id).Value,
            CatagoryVisibleDepartment.Create(narrowChild.Id, b.Id).Value);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var repository = new TimeRegistrationRepository(context);
        var query = new AccessibleWorkQuery(context);
        var expected = new Dictionary<Employee, Catagory[]>
        {
            // A's own categories, plus everything visible to everyone whose parent chain is visible too.
            [inA] = [own, open, shared, narrowParent, broadChild, broadParent, narrowChild, internalOpen],
            // B sees the shared category, the open ones and the child that is selected for B, but not a child of A's private parent.
            [inB] = [open, shared, broadParent, narrowChild, internalOpen],
            [inBoth] = [own, open, shared, narrowParent, broadChild, broadParent, narrowChild, internalOpen],
            [outsider] = [open, broadParent, internalOpen]
        };

        foreach (var (employee, visible) in expected)
        {
            var workList = (await query.ListAsync(employee.Id, false)).Select(item => item.Id).ToHashSet();
            foreach (var category in all)
            {
                var canSee = visible.Contains(category);
                Assert.Equal(canSee, await repository.IsCatagoryVisibleToAsync(employee.Id, category.Id));
                Assert.Equal(canSee, workList.Contains(tasks[category.Id].Id.Value));
            }
        }
    }

    private static Catagory Add(Department department, Employee creator, string name, CatagoryId? parent = null,
        CatagoryVisibility visibility = CatagoryVisibility.SelectedDepartments, bool internalOnly = false) =>
        department.AddCatagory(creator.Id, CatagoryName.Create(name).Value, internalOnly, DateTime.UtcNow, null, parent, visibility).Value;

    private static DepartmentEmployee Member(Employee employee, Department department) =>
        new() { EmployeeId = employee.Id, DepartmentId = department.Id };
}
