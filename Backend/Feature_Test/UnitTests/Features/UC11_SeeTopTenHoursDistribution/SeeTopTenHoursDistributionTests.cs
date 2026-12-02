using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC11_SeeTopTenHoursDistribution;

// UC-11: See the top-ten hours distribution (#58)
// The ranking itself is a persistence query; the domain decides who may see the report.
public sealed class SeeTopTenHoursDistributionTests
{
    [Theory]
    [InlineData(SystemPermission.DepartmentManager)]
    [InlineData(SystemPermission.Administrator)]
    public void Managers_and_administrators_may_view_the_report(SystemPermission permission)
    {
        Assert.True(NewEmployee(permission).CanViewTimeReports());
    }

    [Theory]
    [InlineData(SystemPermission.Employee)]
    [InlineData(SystemPermission.CatagoryReviewer)]
    [InlineData(SystemPermission.Payroll)]
    public void Other_employees_may_not_view_the_report(SystemPermission permission)
    {
        Assert.False(NewEmployee(permission).CanViewTimeReports());
    }

    [Fact]
    public void Deactivated_manager_loses_access_to_the_report()
    {
        var manager = NewEmployee(SystemPermission.DepartmentManager);

        manager.Deactivate();

        Assert.False(manager.CanViewTimeReports());
    }

    [Fact]
    public void Manager_without_the_base_employee_grant_may_not_view_the_report()
    {
        var manager = NewEmployee(SystemPermission.DepartmentManager);

        manager.RevokePermission(SystemPermission.Employee);

        Assert.False(manager.CanViewTimeReports());
    }
}
