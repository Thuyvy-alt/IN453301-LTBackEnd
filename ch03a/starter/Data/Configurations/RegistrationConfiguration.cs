using EduHub.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduHub.Api.Data.Configurations;

public class RegistrationConfiguration : IEntityTypeConfiguration<Registration>
{
    public void Configure(EntityTypeBuilder<Registration> b)
    {
        b.ToTable("registrations", t => t.HasCheckConstraint(
            "ck_registrations_status", "\"Status\" IN ('pending', 'confirmed', 'cancelled')"));
        b.HasKey(r => r.Id);

        // Store the enum as a lowercase string ("pending") so that rows are readable in psql.
        b.Property(r => r.Status)
         .HasMaxLength(20)
         .HasConversion(
             v => v.ToString().ToLowerInvariant(),
             s => Enum.Parse<RegistrationStatus>(s, true));

        b.HasOne(r => r.Course)
         .WithMany(c => c.Registrations)
         .HasForeignKey(r => r.CourseId)
         .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(r => r.Member)
         .WithMany(m => m.Registrations)
         .HasForeignKey(r => r.MemberId)
         .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(r => new { r.CourseId, r.MemberId }).IsUnique();
    }
}
