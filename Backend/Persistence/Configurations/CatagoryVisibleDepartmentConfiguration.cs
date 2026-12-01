using Domain.Aggregate;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Persistence.Configurations;

public sealed class CatagoryVisibleDepartmentConfiguration : IEntityTypeConfiguration<CatagoryVisibleDepartment>
{
    public void Configure(EntityTypeBuilder<CatagoryVisibleDepartment> entity)
    {
        entity.ToTable("catagory_visible_departments");
        entity.HasKey(x => new { x.CatagoryId, x.DepartmentId });

        entity.Property(x => x.CatagoryId).HasColumnName("catagory_id");
        entity.Property(x => x.DepartmentId).HasColumnName("department_id");

        entity.HasOne<Catagory>().WithMany().HasForeignKey(x => x.CatagoryId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
