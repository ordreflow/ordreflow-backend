using Domain.Aggregate;
using Domain.ValueObjects;
using Catagory = Domain.Entities.Catagory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Persistence.Configurations;

public sealed class CatagoryConfiguration : IEntityTypeConfiguration<Catagory>
{
    public void Configure(EntityTypeBuilder<Catagory> entity)
    {
        entity.ToTable("catagories");
        entity.HasKey(x => x.Id);

        entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
        entity.Property(x => x.DepartmentId).HasColumnName("department_id").IsRequired();
        entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        entity.Property(x => x.Description).HasColumnName("description");
        entity.Property(x => x.Status).HasColumnName("status").HasConversion<string>().IsRequired();
        entity.Property(x => x.InternalOnly).HasColumnName("internal_only");
        entity.Property(x => x.ParentId).HasColumnName("parent_id");
        entity.Property(x => x.Visibility).HasColumnName("visibility").HasConversion<string>()
            .HasMaxLength(32).HasDefaultValue(CatagoryVisibility.SelectedDepartments).HasSentinel((CatagoryVisibility)0)
            .IsRequired();
        entity.Property(x => x.CreatedAt).HasColumnName("created_at")
            .HasColumnType("timestamp with time zone").IsRequired();
        entity.Property(x => x.ClosedAt).HasColumnName("closed_at")
            .HasColumnType("timestamp with time zone");

        entity.HasOne<Employee>().WithMany().HasForeignKey(x => x.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Catagory>().WithMany().HasForeignKey(x => x.ParentId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasMany(x => x.Tasks)
            .WithOne()
            .HasForeignKey(x => x.CatagoryId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.Navigation(x => x.Tasks)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
