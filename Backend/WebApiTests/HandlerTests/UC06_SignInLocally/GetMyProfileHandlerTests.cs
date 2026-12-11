using Application.Accounts;
using Application.Handlers;
using Application.Queries;
using Domain.ValueObjects;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.HandlerTests.UC06_SignInLocally;

// UC-06: GetMyProfileHandler — the signed-in employee reads their own profile.
public sealed class GetMyProfileHandlerTests
{
    private readonly InMemoryAccounts _accounts = new();

    [Fact]
    public async Task Signed_in_employee_reads_their_own_profile_and_permissions()
    {
        var me = _accounts.Add(Employee("Casey", SystemPermission.CatagoryReviewer));

        var result = await new GetMyProfileHandler(new AccountAccess(_accounts)).HandleAsync(new GetMyProfileQuery(me.Id.Value));

        Assert.True(result.IsSuccess);
        Assert.Equal(me.Id.Value, result.Value.Id);
        Assert.Equal("Casey", result.Value.Name);
        Assert.Equal(new[] { "CatagoryReviewer", "Employee" }, result.Value.Permissions);
    }

    [Fact]
    public async Task Deactivated_or_unknown_employee_has_no_profile()
    {
        var inactive = _accounts.Add(Employee());
        inactive.Deactivate();
        var handler = new GetMyProfileHandler(new AccountAccess(_accounts));

        Assert.Equal("AccessForbidden", Code(await handler.HandleAsync(new GetMyProfileQuery(inactive.Id.Value))));
        Assert.Equal("AccessForbidden", Code(await handler.HandleAsync(new GetMyProfileQuery(Guid.NewGuid()))));
        Assert.Equal("AccessForbidden", Code(await handler.HandleAsync(new GetMyProfileQuery(Guid.Empty))));
    }
}
