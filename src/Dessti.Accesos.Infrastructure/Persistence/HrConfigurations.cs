using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Hr;
using Dessti.Accesos.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dessti.Accesos.Infrastructure.Persistence;

internal sealed class EmployeeProfileConfiguration : IEntityTypeConfiguration<EmployeeProfile>
{
    public void Configure(EntityTypeBuilder<EmployeeProfile> b)
    {
        b.ToTable("employee_profiles");
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.EmployeeId).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Curp });
        b.Property(x => x.Curp).HasMaxLength(18);
        b.Property(x => x.Rfc).HasMaxLength(13);
        b.Property(x => x.Nss).HasMaxLength(11);
        b.Property(x => x.Gender).HasMaxLength(30);
        b.Property(x => x.MaritalStatus).HasMaxLength(30);
        b.Property(x => x.Phone).HasMaxLength(30);
        b.Property(x => x.PersonalEmail).HasMaxLength(200);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.BloodType).HasMaxLength(5);
        b.Property(x => x.EmergencyName).HasMaxLength(150);
        b.Property(x => x.EmergencyPhone).HasMaxLength(30);
        b.Property(x => x.EmergencyRelation).HasMaxLength(50);
        b.Property(x => x.Contract).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithOne().HasForeignKey<EmployeeProfile>(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class EmployeeDocumentConfiguration : IEntityTypeConfiguration<EmployeeDocument>
{
    public void Configure(EntityTypeBuilder<EmployeeDocument> b)
    {
        b.ToTable("employee_documents", t => t.HasCheckConstraint("ck_employee_documents_size", $"octet_length(content) <= {EmployeeDocument.MaxBytes}"));
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.TenantId, x.EmployeeId });
        b.HasIndex(x => new { x.TenantId, x.ExpiresOn });
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.FileName).HasMaxLength(150).IsRequired();
        b.Property(x => x.ContentType).HasMaxLength(50).IsRequired();
        b.Property(x => x.Content).IsRequired();
        b.Property(x => x.Notes).HasMaxLength(300);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class EmployeeMovementConfiguration : IEntityTypeConfiguration<EmployeeMovement>
{
    public void Configure(EntityTypeBuilder<EmployeeMovement> b)
    {
        b.ToTable("employee_movements");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.EffectiveOn });
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Reason).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.FromValue).HasMaxLength(150);
        b.Property(x => x.ToValue).HasMaxLength(150);
        b.Property(x => x.Comment).HasMaxLength(500);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ChecklistTaskConfiguration : IEntityTypeConfiguration<ChecklistTask>
{
    public void Configure(EntityTypeBuilder<ChecklistTask> b)
    {
        b.ToTable("checklist_tasks");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.Kind });
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Title).HasMaxLength(150).IsRequired();
        b.Ignore(x => x.IsDone);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class TrainingRecordConfiguration : IEntityTypeConfiguration<TrainingRecord>
{
    public void Configure(EntityTypeBuilder<TrainingRecord> b)
    {
        b.ToTable("training_records");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.TenantId, x.EmployeeId });
        b.Property(x => x.Course).HasMaxLength(200).IsRequired();
        b.Property(x => x.Provider).HasMaxLength(150);
        b.Property(x => x.Area).HasMaxLength(100);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class HrCommunicationConfiguration : IEntityTypeConfiguration<HrCommunication>
{
    public void Configure(EntityTypeBuilder<HrCommunication> b)
    {
        b.ToTable("hr_communications");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.TenantId, x.PublishedAtUtc });
        b.Property(x => x.Title).HasMaxLength(150).IsRequired();
        b.Property(x => x.Body).HasMaxLength(5000).IsRequired();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class Nom035SurveyConfiguration : IEntityTypeConfiguration<Nom035Survey>
{
    public void Configure(EntityTypeBuilder<Nom035Survey> b)
    {
        b.ToTable("nom035_surveys");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.TenantId, x.CreatedAtUtc });
        b.Property(x => x.Guide).HasConversion<string>().HasMaxLength(5);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Title).HasMaxLength(150).IsRequired();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class Nom035ResponseConfiguration : IEntityTypeConfiguration<Nom035Response>
{
    public void Configure(EntityTypeBuilder<Nom035Response> b)
    {
        b.ToTable("nom035_responses");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.SurveyId, x.EmployeeId }).IsUnique();
        b.Property(x => x.Answers).HasMaxLength(80).IsRequired();
        b.Property(x => x.FinalLevel).HasConversion<string>().HasMaxLength(10);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Nom035Survey>().WithMany().HasForeignKey(x => x.SurveyId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class IneVerificationConfiguration : IEntityTypeConfiguration<IneVerification>
{
    public void Configure(EntityTypeBuilder<IneVerification> b)
    {
        b.ToTable("ine_verifications");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.CapturedAtUtc });
        b.HasIndex(x => new { x.TenantId, x.Curp });
        b.HasIndex(x => new { x.TenantId, x.ElectorKey });
        b.Property(x => x.FullName).HasMaxLength(150);
        b.Property(x => x.Curp).HasMaxLength(18);
        b.Property(x => x.ElectorKey).HasMaxLength(18);
        b.Property(x => x.Cic).HasMaxLength(13);
        b.Property(x => x.CitizenId).HasMaxLength(13);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(15);
        b.Property(x => x.ChecksJson).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.Source).HasMaxLength(10);
        b.Property(x => x.ReviewNote).HasMaxLength(300);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CommunicationReadConfiguration : IEntityTypeConfiguration<CommunicationRead>
{
    public void Configure(EntityTypeBuilder<CommunicationRead> b)
    {
        b.ToTable("communication_reads");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.CommunicationId, x.EmployeeId }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<HrCommunication>().WithMany().HasForeignKey(x => x.CommunicationId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}
