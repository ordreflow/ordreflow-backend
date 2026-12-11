using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Interfaces;
using Application.WorkPlanning;
using Domain.Aggregate;
using Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using Persistence;
using WebApiTests.Shared.Factories;
using WebAPI.Contracts.Accounts;

namespace WebApiTests.WebTests.UC15_OrganizeCategoriesAndVisibility;

// UC-15 Organize categories and visibility (FR-19, SEC-02, SEC-08), through the real HTTP pipeline.
public sealed class CategoryOrganizationHttpTests(TestWebAppFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Everyone_can_select_work_in_a_category_visible_to_everyone_but_not_in_a_default_category()
    {
        var admin = await AdminAsync();
        var (a, b) = (await DepartmentAsync(admin), await DepartmentAsync(admin));
        var (_, inA) = await EmployeeAsync(admin, a);
        var (_, inB) = await EmployeeAsync(admin, b);
        var (_, outsider) = await EmployeeAsync(admin);

        var open = await CategoryAsync(admin, a, new CreateCategoryRequest("Open", Visibility: "Everyone"));
        var closed = await CategoryAsync(admin, a, new CreateCategoryRequest("Closed"));
        var openWork = await WorkAsync(admin, open, "Open work");
        var closedWork = await WorkAsync(admin, closed, "Closed work");

        var seenByA = await SelectableAsync(inA);
        Assert.Contains(openWork, seenByA);
        Assert.Contains(closedWork, seenByA);
        var seenByB = await SelectableAsync(inB);
        var seenByOutsider = await SelectableAsync(outsider);
        Assert.Contains(openWork, seenByB);
        Assert.DoesNotContain(closedWork, seenByB);
        Assert.Contains(openWork, seenByOutsider);
        Assert.DoesNotContain(closedWork, seenByOutsider);

        var listed = Assert.Single(await PlannableAsync(admin), item => item.Id == open);
        Assert.Equal("Everyone", listed.Visibility);
        var defaults = Assert.Single(await PlannableAsync(admin), item => item.Id == closed);
        Assert.Equal("SelectedDepartments", defaults.Visibility);
        Assert.Empty(defaults.VisibleDepartmentIds!);
    }

    [Fact]
    public async Task Selected_departments_can_select_the_work_and_other_departments_cannot()
    {
        var admin = await AdminAsync();
        var (a, b, c) = (await DepartmentAsync(admin), await DepartmentAsync(admin), await DepartmentAsync(admin));
        var (_, inA) = await EmployeeAsync(admin, a);
        var (_, inB) = await EmployeeAsync(admin, b);
        var (_, inC) = await EmployeeAsync(admin, c);
        var (_, outsider) = await EmployeeAsync(admin);

        var category = await CategoryAsync(admin, a, new CreateCategoryRequest(
            "Shared", Visibility: "SelectedDepartments", VisibleDepartmentIds: [b]));
        var work = await WorkAsync(admin, category, "Shared work");

        Assert.Contains(work, await SelectableAsync(inA));
        Assert.Contains(work, await SelectableAsync(inB));
        Assert.DoesNotContain(work, await SelectableAsync(inC));
        Assert.DoesNotContain(work, await SelectableAsync(outsider));
        Assert.Equal([b], Assert.Single(await PlannableAsync(admin), item => item.Id == category).VisibleDepartmentIds);
    }

    [Fact]
    public async Task Visibility_does_not_expose_other_employees_time_entries()
    {
        var admin = await AdminAsync();
        var (a, b) = (await DepartmentAsync(admin), await DepartmentAsync(admin));
        var (ownerId, owner) = await EmployeeAsync(admin, a);
        var (_, viewer) = await EmployeeAsync(admin, b);
        var category = await CategoryAsync(admin, a, new CreateCategoryRequest("Open", Visibility: "Everyone"));
        var work = await WorkAsync(admin, category, "Open work");
        var entry = await RegisterTimeAsync(ownerId, work);

        // The viewer may select the work, but the entry registered on it stays private to its owner.
        Assert.Contains(work, await SelectableAsync(viewer));
        var asViewer = await viewer.GetAsync($"/api/time_entries/{entry}");
        Assert.Equal(HttpStatusCode.Forbidden, asViewer.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/time_entries/{entry}")).StatusCode);
    }

    [Fact]
    public async Task A_subcategory_is_only_visible_together_with_its_parent()
    {
        var admin = await AdminAsync();
        var (a, b) = (await DepartmentAsync(admin), await DepartmentAsync(admin));
        var (_, inA) = await EmployeeAsync(admin, a);
        var (_, inB) = await EmployeeAsync(admin, b);
        var (_, outsider) = await EmployeeAsync(admin);

        var narrowParent = await CategoryAsync(admin, a, new CreateCategoryRequest("Narrow"));
        var broadChild = await CategoryAsync(admin, a, new CreateCategoryRequest(
            "Broad child", ParentId: narrowParent, Visibility: "Everyone"));
        var broadChildWork = await WorkAsync(admin, broadChild, "Child work");

        var broadParent = await CategoryAsync(admin, a, new CreateCategoryRequest("Broad", Visibility: "Everyone"));
        var narrowChild = await CategoryAsync(admin, a, new CreateCategoryRequest(
            "Narrow child", ParentId: broadParent, Visibility: "SelectedDepartments", VisibleDepartmentIds: [b]));
        var narrowChildWork = await WorkAsync(admin, narrowChild, "Narrow child work");

        // Everyone on the child does not outgrow a parent that only its own department can see.
        Assert.Contains(broadChildWork, await SelectableAsync(inA));
        Assert.DoesNotContain(broadChildWork, await SelectableAsync(inB));
        Assert.DoesNotContain(broadChildWork, await SelectableAsync(outsider));

        // A child narrower than its parent is as narrow as the child says.
        Assert.Contains(narrowChildWork, await SelectableAsync(inA));
        Assert.Contains(narrowChildWork, await SelectableAsync(inB));
        Assert.DoesNotContain(narrowChildWork, await SelectableAsync(outsider));
    }

    [Fact]
    public async Task Subcategories_are_created_under_a_top_level_category_of_the_same_department()
    {
        var admin = await AdminAsync();
        var (a, b) = (await DepartmentAsync(admin), await DepartmentAsync(admin));
        var parent = await CategoryAsync(admin, a, new CreateCategoryRequest("Customers"));
        var child = await CategoryAsync(admin, a, new CreateCategoryRequest("Installations", ParentId: parent));

        var listed = await PlannableAsync(admin);
        Assert.Null(Assert.Single(listed, item => item.Id == parent).ParentId);
        var listedChild = Assert.Single(listed, item => item.Id == child);
        Assert.Equal((parent, a), (listedChild.ParentId, listedChild.DepartmentId));

        var tooDeep = await admin.PostAsJsonAsync($"/api/departments/{a}/categories", new CreateCategoryRequest("Too deep", ParentId: child));
        Assert.Equal(HttpStatusCode.BadRequest, tooDeep.StatusCode);
        Assert.Equal("SubcategoryDepthExceeded", await ErrorAsync(tooDeep));

        var foreign = await admin.PostAsJsonAsync($"/api/departments/{b}/categories", new CreateCategoryRequest("Foreign", ParentId: parent));
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal("ParentCatagoryNotFound", await ErrorAsync(foreign));
    }

    [Fact]
    public async Task Changing_the_visibility_changes_who_can_select_the_work()
    {
        var admin = await AdminAsync();
        var a = await DepartmentAsync(admin);
        var (_, outsider) = await EmployeeAsync(admin);
        var category = await CategoryAsync(admin, a, new CreateCategoryRequest("Open", Visibility: "Everyone"));
        var work = await WorkAsync(admin, category, "Open work");
        Assert.Contains(work, await SelectableAsync(outsider));

        // Without a visibility the update leaves the visibility alone.
        Assert.Equal(HttpStatusCode.NoContent, (await UpdateAsync(admin, category, new UpdateCategoryRequest("Renamed"))).StatusCode);
        Assert.Contains(work, await SelectableAsync(outsider));
        Assert.Equal("Renamed", Assert.Single(await PlannableAsync(admin), item => item.Id == category).Name);

        Assert.Equal(HttpStatusCode.NoContent,
            (await UpdateAsync(admin, category, new UpdateCategoryRequest("Renamed", Visibility: "SelectedDepartments"))).StatusCode);
        Assert.DoesNotContain(work, await SelectableAsync(outsider));
    }

    [Fact]
    public async Task Selecting_other_departments_is_replaced_as_a_whole()
    {
        var admin = await AdminAsync();
        var (a, b, c) = (await DepartmentAsync(admin), await DepartmentAsync(admin), await DepartmentAsync(admin));
        var (_, inB) = await EmployeeAsync(admin, b);
        var (_, inC) = await EmployeeAsync(admin, c);
        var category = await CategoryAsync(admin, a, new CreateCategoryRequest("Shared", VisibleDepartmentIds: null, Visibility: "SelectedDepartments"));
        var work = await WorkAsync(admin, category, "Shared work");

        await UpdateAsync(admin, category, new UpdateCategoryRequest("Shared", Visibility: "SelectedDepartments", VisibleDepartmentIds: [b, c]));
        Assert.Contains(work, await SelectableAsync(inB));
        Assert.Contains(work, await SelectableAsync(inC));

        await UpdateAsync(admin, category, new UpdateCategoryRequest("Shared", Visibility: "SelectedDepartments", VisibleDepartmentIds: [c]));
        Assert.DoesNotContain(work, await SelectableAsync(inB));
        Assert.Contains(work, await SelectableAsync(inC));
        Assert.Equal([c], Assert.Single(await PlannableAsync(admin), item => item.Id == category).VisibleDepartmentIds);

        // Everyone clears the selection.
        await UpdateAsync(admin, category, new UpdateCategoryRequest("Shared", Visibility: "Everyone"));
        Assert.Empty(Assert.Single(await PlannableAsync(admin), item => item.Id == category).VisibleDepartmentIds!);
    }

    [Fact]
    public async Task Invalid_visibility_input_is_rejected_and_changes_nothing()
    {
        var admin = await AdminAsync();
        var a = await DepartmentAsync(admin);
        var category = await CategoryAsync(admin, a, new CreateCategoryRequest("Customers"));
        var path = $"/api/departments/{a}/categories";

        var unknownName = await admin.PostAsJsonAsync(path, new CreateCategoryRequest("X", Visibility: "Nobody"));
        var numeric = await admin.PostAsJsonAsync(path, new CreateCategoryRequest("X", Visibility: "2"));
        var everyoneWithDepartments = await admin.PostAsJsonAsync(path, new CreateCategoryRequest("X", Visibility: "Everyone", VisibleDepartmentIds: [a]));
        var missingDepartment = await admin.PostAsJsonAsync(path, new CreateCategoryRequest("X", VisibleDepartmentIds: [Guid.NewGuid()]));
        var departmentsWithoutVisibility = await UpdateAsync(admin, category, new UpdateCategoryRequest("Customers", VisibleDepartmentIds: [a]));

        Assert.Equal(("InvalidCatagoryVisibility", HttpStatusCode.BadRequest), (await ErrorAsync(unknownName), unknownName.StatusCode));
        Assert.Equal(("InvalidCatagoryVisibility", HttpStatusCode.BadRequest), (await ErrorAsync(numeric), numeric.StatusCode));
        Assert.Equal(("VisibleDepartmentsNotAllowed", HttpStatusCode.BadRequest),
            (await ErrorAsync(everyoneWithDepartments), everyoneWithDepartments.StatusCode));
        Assert.Equal(("VisibleDepartmentNotFound", HttpStatusCode.NotFound), (await ErrorAsync(missingDepartment), missingDepartment.StatusCode));
        Assert.Equal(("VisibilityRequired", HttpStatusCode.BadRequest),
            (await ErrorAsync(departmentsWithoutVisibility), departmentsWithoutVisibility.StatusCode));
        Assert.Single((await PlannableAsync(admin)).Where(item => item.DepartmentId == a));
    }

    [Fact]
    public async Task A_manager_organizes_categories_only_in_departments_they_manage()
    {
        var admin = await AdminAsync();
        var (a, b) = (await DepartmentAsync(admin), await DepartmentAsync(admin));
        var manager = await ManagerAsync(admin, a);
        var owned = await CategoryAsync(manager, a, new CreateCategoryRequest("Mine", Visibility: "Everyone"));
        var foreign = await CategoryAsync(admin, b, new CreateCategoryRequest("Theirs"));

        var create = await manager.PostAsJsonAsync($"/api/departments/{b}/categories", new CreateCategoryRequest("Sneaky"));
        var visibility = await UpdateAsync(manager, foreign, new UpdateCategoryRequest("Theirs", Visibility: "Everyone"));

        Assert.Equal((HttpStatusCode.Forbidden, "WorkPlanningForbidden"), (create.StatusCode, await ErrorAsync(create)));
        Assert.Equal((HttpStatusCode.Forbidden, "WorkPlanningForbidden"), (visibility.StatusCode, await ErrorAsync(visibility)));
        Assert.Equal("SelectedDepartments", Assert.Single(await PlannableAsync(admin), item => item.Id == foreign).Visibility);
        Assert.Equal("Everyone", Assert.Single(await PlannableAsync(manager), item => item.Id == owned).Visibility);
    }

    [Fact]
    public async Task The_charged_department_changes_with_its_subcategories_until_time_is_registered()
    {
        var admin = await AdminAsync();
        var (a, b) = (await DepartmentAsync(admin), await DepartmentAsync(admin));
        var (employeeId, _) = await EmployeeAsync(admin, a);
        var manager = await ManagerAsync(admin, a, b);
        var parent = await CategoryAsync(manager, a, new CreateCategoryRequest("Customers"));
        var child = await CategoryAsync(manager, a, new CreateCategoryRequest("Installations", ParentId: parent));
        var work = await WorkAsync(manager, child, "Install");

        var moved = await UpdateAsync(manager, parent, new UpdateCategoryRequest("Customers", DepartmentId: b));
        Assert.Equal(HttpStatusCode.NoContent, moved.StatusCode);
        var afterMove = await PlannableAsync(admin);
        Assert.Equal(b, Assert.Single(afterMove, item => item.Id == parent).DepartmentId);
        Assert.Equal(b, Assert.Single(afterMove, item => item.Id == child).DepartmentId);
        Assert.All(afterMove.Where(item => item.Id == parent || item.Id == child), item => Assert.False(item.ChargedDepartmentLocked));
        Assert.Equal([work], Assert.Single(afterMove, item => item.Id == child).WorkItems.Select(item => item.Id));

        // Time registered on the subcategory's work locks the whole tree.
        await RegisterTimeAsync(employeeId, work);
        var back = await UpdateAsync(manager, parent, new UpdateCategoryRequest("Customers", DepartmentId: a));
        Assert.Equal((HttpStatusCode.BadRequest, "ChargedDepartmentLocked"), (back.StatusCode, await ErrorAsync(back)));

        var locked = await PlannableAsync(admin);
        Assert.Equal(b, Assert.Single(locked, item => item.Id == parent).DepartmentId);
        Assert.All(locked.Where(item => item.Id == parent || item.Id == child), item => Assert.True(item.ChargedDepartmentLocked));

        // Other changes to a locked category still work, and naming the current department is not a change.
        var rename = await UpdateAsync(manager, parent, new UpdateCategoryRequest("Renamed", DepartmentId: b));
        Assert.Equal(HttpStatusCode.NoContent, rename.StatusCode);
        Assert.Equal("Renamed", Assert.Single(await PlannableAsync(admin), item => item.Id == parent).Name);
    }

    [Fact]
    public async Task A_subcategory_is_charged_to_the_department_of_its_parent()
    {
        var admin = await AdminAsync();
        var (a, b) = (await DepartmentAsync(admin), await DepartmentAsync(admin));
        var parent = await CategoryAsync(admin, a, new CreateCategoryRequest("Customers"));
        var child = await CategoryAsync(admin, a, new CreateCategoryRequest("Installations", ParentId: parent));

        var response = await UpdateAsync(admin, child, new UpdateCategoryRequest("Installations", DepartmentId: b));

        Assert.Equal((HttpStatusCode.BadRequest, "SubcategoryChargeFixed"), (response.StatusCode, await ErrorAsync(response)));
        Assert.Equal(a, Assert.Single(await PlannableAsync(admin), item => item.Id == child).DepartmentId);
    }

    [Fact]
    public async Task A_manager_needs_to_manage_both_departments_to_change_the_charge()
    {
        var admin = await AdminAsync();
        var (a, b) = (await DepartmentAsync(admin), await DepartmentAsync(admin));
        var manager = await ManagerAsync(admin, a);
        var category = await CategoryAsync(manager, a, new CreateCategoryRequest("Customers"));

        var response = await UpdateAsync(manager, category, new UpdateCategoryRequest("Customers", DepartmentId: b));
        var unknown = await UpdateAsync(admin, category, new UpdateCategoryRequest("Customers", DepartmentId: Guid.NewGuid()));

        Assert.Equal((HttpStatusCode.Forbidden, "WorkPlanningForbidden"), (response.StatusCode, await ErrorAsync(response)));
        Assert.Equal((HttpStatusCode.NotFound, "DepartmentNotFound"), (unknown.StatusCode, await ErrorAsync(unknown)));
        Assert.Equal(a, Assert.Single(await PlannableAsync(admin), item => item.Id == category).DepartmentId);
    }

    [Fact]
    public async Task Reviewers_and_assignees_must_belong_to_the_new_department_and_a_rejected_change_changes_nothing()
    {
        var admin = await AdminAsync();
        var (a, b) = (await DepartmentAsync(admin), await DepartmentAsync(admin));
        var (reviewerId, _) = await EmployeeAsync(admin, a);
        var (assigneeId, _) = await EmployeeAsync(admin, a);
        var withReviewer = await CategoryAsync(admin, a, new CreateCategoryRequest("Reviewed", ReviewerIds: [reviewerId]));
        var withAssignee = await CategoryAsync(admin, a, new CreateCategoryRequest("Assigned"));
        await WorkAsync(admin, withAssignee, "Assigned work", assignee: assigneeId);

        var reviewer = await UpdateAsync(admin, withReviewer, new UpdateCategoryRequest("Moved", DepartmentId: b));
        var assignee = await UpdateAsync(admin, withAssignee, new UpdateCategoryRequest("Moved", DepartmentId: b));

        Assert.Equal((HttpStatusCode.Forbidden, "ReviewerDepartmentForbidden"), (reviewer.StatusCode, await ErrorAsync(reviewer)));
        Assert.Equal((HttpStatusCode.Forbidden, "AssigneeDepartmentForbidden"), (assignee.StatusCode, await ErrorAsync(assignee)));
        var listed = await PlannableAsync(admin);
        Assert.Equal(("Reviewed", a), (Assert.Single(listed, item => item.Id == withReviewer).Name, Assert.Single(listed, item => item.Id == withReviewer).DepartmentId));
        Assert.Equal(("Assigned", a), (Assert.Single(listed, item => item.Id == withAssignee).Name, Assert.Single(listed, item => item.Id == withAssignee).DepartmentId));

        // New reviewers in the same request are checked against the new department.
        var (newReviewerId, _) = await EmployeeAsync(admin, b);
        var replaced = await UpdateAsync(admin, withReviewer, new UpdateCategoryRequest("Moved", ReviewerIds: [newReviewerId], DepartmentId: b));
        Assert.Equal(HttpStatusCode.NoContent, replaced.StatusCode);
        Assert.Equal(b, Assert.Single(await PlannableAsync(admin), item => item.Id == withReviewer).DepartmentId);
    }

    [Fact]
    public async Task Managers_and_administrators_list_every_department_by_name_without_people()
    {
        var admin = await AdminAsync();
        var (a, b) = (await DepartmentAsync(admin), await DepartmentAsync(admin));
        var manager = await ManagerAsync(admin, a);
        var (_, employee) = await EmployeeAsync(admin, b);

        var asManager = await manager.GetAsync("/api/departments/options");
        var asAdmin = await admin.GetAsync("/api/departments/options");
        var asEmployee = await employee.GetAsync("/api/departments/options");

        // The manager belongs to department A only, but can still pick department B as a visible department.
        var seenByManager = await asManager.Content.ReadFromJsonAsync<ItemsResponse<JsonElement>>();
        Assert.Equal(HttpStatusCode.OK, asManager.StatusCode);
        Assert.Contains(seenByManager!.Items, item => item.GetProperty("id").GetGuid() == a);
        Assert.Contains(seenByManager.Items, item => item.GetProperty("id").GetGuid() == b);
        Assert.All(seenByManager.Items, item => Assert.Equal(["id", "name"], item.EnumerateObject().Select(property => property.Name).Order()));
        Assert.Equal(HttpStatusCode.OK, asAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, asEmployee.StatusCode);
    }

    [Fact]
    public async Task Employees_cannot_organize_categories()
    {
        var admin = await AdminAsync();
        var a = await DepartmentAsync(admin);
        var (_, employee) = await EmployeeAsync(admin, a);
        var category = await CategoryAsync(admin, a, new CreateCategoryRequest("Customers"));

        var create = await employee.PostAsJsonAsync($"/api/departments/{a}/categories", new CreateCategoryRequest("Mine", Visibility: "Everyone"));
        var update = await UpdateAsync(employee, category, new UpdateCategoryRequest("Mine", Visibility: "Everyone"));

        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
        Assert.Equal("Customers", Assert.Single(await PlannableAsync(admin), item => item.Id == category).Name);
    }

    private Task<HttpClient> AdminAsync() => LoginAsync(TestWebAppFactory.AdminEmail, TestWebAppFactory.AdminPassword);

    private static string NewEmail() => $"uc15-{Guid.NewGuid():N}@test.local";

    private static async Task<Guid> DepartmentAsync(HttpClient admin)
    {
        var response = await admin.PostAsJsonAsync("/api/departments", new CreateDepartmentRequest("Dept " + Guid.NewGuid().ToString("N")));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    // An active employee, in the department when one is given.
    private async Task<(Guid Id, HttpClient Client)> EmployeeAsync(HttpClient admin, Guid? department = null)
    {
        var email = NewEmail();
        var created = await admin.PostAsJsonAsync("/api/employees", new CreateEmployeeRequest("Employee", email, Password));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
        if (department is not null)
            Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsync($"/api/departments/{department}/employees/{id}", null)).StatusCode);
        return (id, await LoginAsync(email, Password));
    }

    private async Task<HttpClient> ManagerAsync(HttpClient admin, params Guid[] departments)
    {
        var email = NewEmail();
        var created = await admin.PostAsJsonAsync("/api/employees",
            new CreateEmployeeRequest("Morgan Manager", email, Password, null, ["DepartmentManager"]));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
        foreach (var department in departments)
            Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsync($"/api/departments/{department}/managers/{id}", null)).StatusCode);
        return await LoginAsync(email, Password);
    }

    private static async Task<Guid> CategoryAsync(HttpClient client, Guid department, CreateCategoryRequest request)
    {
        var response = await client.PostAsJsonAsync($"/api/departments/{department}/categories", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    private static async Task<Guid> WorkAsync(HttpClient client, Guid category, string name, Guid? assignee = null)
    {
        var request = new CreateWorkItemRequest(name, Assignments: assignee is null
            ? null
            : [new CreateWorkItemAssignmentRequest(assignee.Value, 2m, new DateOnly(2026, 12, 1))]);
        var response = await client.PostAsJsonAsync($"/api/categories/{category}/work-items", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;
    }

    private static Task<HttpResponseMessage> UpdateAsync(HttpClient client, Guid category, UpdateCategoryRequest request) =>
        client.PutAsJsonAsync($"/api/categories/{category}", request);

    private static async Task<IReadOnlyList<Guid>> SelectableAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<ItemsResponse<AccessibleWorkDto>>("/api/work-items"))!.Items.Select(item => item.Id).ToArray();

    private static async Task<IReadOnlyList<PlannableCategoryDto>> PlannableAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<ItemsResponse<PlannableCategoryDto>>("/api/categories/plannable"))!.Items;

    private static async Task<string?> ErrorAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.EnumerateArray().First().GetProperty("code").GetString();
    }

    // Registers time without the time-entry endpoint, which needs a configured registration period.
    private async Task<Guid> RegisterTimeAsync(Guid employee, Guid workItem)
    {
        using var scope = Factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var date = WorkDate.Create(new DateOnly(2026, 11, 14)).Value;
        var entry = TimeEntry.Record(EmployeeId.Create(employee).Value, TaskId.Create(workItem).Value, date,
            Duration.Create(2m).Value, TimeEntryDescription.Create("Work").Value,
            WorkDatePeriod.Create(date, date).Value, DateTime.UtcNow).Value;
        context.TimeEntries.Add(entry);
        await context.SaveChangesAsync();
        return entry.Id.Value;
    }
}
