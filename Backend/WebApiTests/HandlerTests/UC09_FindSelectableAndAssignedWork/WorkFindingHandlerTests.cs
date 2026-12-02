using Application.Accounts;
using Application.Handlers;
using Application.Interfaces;
using Application.Queries;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.HandlerTests.UC09_FindSelectableAndAssignedWork;

// UC-09: ListAccessibleWorkHandler and GetAccessibleWorkHandler
public sealed class WorkFindingHandlerTests
{
    private readonly InMemoryAccounts _accounts = new();
    private readonly StubAccessibleWork _work = new();
    private readonly Domain.Aggregate.Employee _me;

    public WorkFindingHandlerTests() => _me = _accounts.Add(Employee("Me"));

    private static AccessibleWorkDto Item(string name, string category, bool assignedToMe = false) =>
        new(Guid.NewGuid(), name, null, "Task", false, assignedToMe, null, null, Guid.NewGuid(), category, Guid.NewGuid(), "Engineering");

    private ListAccessibleWorkHandler List => new(new AccountAccess(_accounts), _work);
    private GetAccessibleWorkHandler Get => new(new AccountAccess(_accounts), _work);

    [Fact]
    public async Task Assigned_work_comes_first_then_category_and_name()
    {
        _work.Items.AddRange([Item("Zeta", "B"), Item("Alpha", "B"), Item("Mine", "Z", assignedToMe: true), Item("Other", "A")]);

        var result = await List.HandleAsync(new ListAccessibleWorkQuery(_me.Id.Value));

        Assert.Equal(new[] { "Mine", "Other", "Alpha", "Zeta" }, result.Value.Select(item => item.Name));
        Assert.Equal(_me.Id, _work.RequestedBy);
        Assert.False(_work.RequestedAssignedToMe);
    }

    [Fact]
    public async Task Search_narrows_by_work_or_category_name_case_insensitively()
    {
        _work.Items.AddRange([Item("Invoice export", "Billing"), Item("Login page", "Web"), Item("Fix", "INVOICING")]);

        var result = await List.HandleAsync(new ListAccessibleWorkQuery(_me.Id.Value, Search: "  invoic "));

        Assert.Equal(new[] { "Invoice export", "Fix" }, result.Value.Select(item => item.Name));
    }

    [Fact]
    public async Task Assigned_to_me_filter_is_passed_to_the_query()
    {
        await List.HandleAsync(new ListAccessibleWorkQuery(_me.Id.Value, AssignedToMe: true));

        Assert.True(_work.RequestedAssignedToMe);
    }

    [Fact]
    public async Task Search_longer_than_200_characters_is_rejected()
    {
        var result = await List.HandleAsync(new ListAccessibleWorkQuery(_me.Id.Value, Search: new string('x', 201)));

        Assert.Equal("SearchTooLong", Code(result));
        Assert.Null(_work.RequestedBy);
    }

    [Fact]
    public async Task Inactive_employee_cannot_find_work()
    {
        _me.Deactivate();

        Assert.Equal("AccessForbidden", Code(await List.HandleAsync(new ListAccessibleWorkQuery(_me.Id.Value))));
        Assert.Equal("AccessForbidden", Code(await Get.HandleAsync(new GetAccessibleWorkQuery(_me.Id.Value, Guid.NewGuid()))));
    }

    [Fact]
    public async Task One_accessible_work_item_is_returned_and_hidden_work_is_not_found()
    {
        var visible = Item("Visible", "A");
        _work.Items.Add(visible);

        var found = await Get.HandleAsync(new GetAccessibleWorkQuery(_me.Id.Value, visible.Id));
        var hidden = await Get.HandleAsync(new GetAccessibleWorkQuery(_me.Id.Value, Guid.NewGuid()));
        var empty = await Get.HandleAsync(new GetAccessibleWorkQuery(_me.Id.Value, Guid.Empty));

        Assert.Same(visible, found.Value);
        Assert.Equal("WorkItemNotFound", Code(hidden));
        Assert.Equal("TaskIdEmpty", Code(empty));
    }
}
