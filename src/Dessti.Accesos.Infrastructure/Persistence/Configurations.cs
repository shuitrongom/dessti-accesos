using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Audit;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Platform;
using Dessti.Accesos.Domain.Tenants;
using Dessti.Accesos.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dessti.Accesos.Infrastructure.Persistence;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.ToTable("tenants");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.TimeZoneId).HasMaxLength(64).IsRequired();
        b.Property(x => x.PrimaryColor).HasMaxLength(7).IsRequired();
        b.Property(x => x.AccentColor).HasMaxLength(7).IsRequired();
        b.Property(x => x.LogoUpdatedAtUtc);
        b.Property(x => x.WelcomeEmailText).HasMaxLength(Tenant.MaxEmailTextLength);
        b.Property(x => x.PasswordEmailText).HasMaxLength(Tenant.MaxEmailTextLength);
        b.Property(x => x.AccessSuspendedEmailText).HasMaxLength(Tenant.MaxEmailTextLength);
        b.Property(x => x.BillingCycle).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.BillingAmount).HasPrecision(12, 2);
        b.Property(x => x.SubscriptionEndsOn);
        b.Property(x => x.IsGroup).HasDefaultValue(false);
        b.Property(x => x.MaxCompanies);
        b.Property(x => x.LegalName).HasMaxLength(Tenant.MaxLegalNameLength);
        b.Property(x => x.Rfc).HasMaxLength(13);
        b.HasIndex(x => x.ParentTenantId);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.ParentTenantId).OnDelete(DeleteBehavior.Restrict);
        b.Ignore(x => x.MonthlyEquivalent);
        b.Ignore(x => x.HasLogo);
        b.HasIndex(x => x.IsActive);
    }
}

internal sealed class TenantLogoConfiguration : IEntityTypeConfiguration<TenantLogo>
{
    public void Configure(EntityTypeBuilder<TenantLogo> b)
    {
        b.ToTable("tenant_logos", t => t.HasCheckConstraint("ck_tenant_logos_size", $"octet_length(content) <= {TenantLogo.MaxBytes}"));
        b.HasKey(x => x.TenantId);
        b.Property(x => x.ContentType).HasMaxLength(30).IsRequired();
        b.Property(x => x.Content).IsRequired();
        b.HasOne<Tenant>().WithOne().HasForeignKey<TenantLogo>(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class BillingChangeConfiguration : IEntityTypeConfiguration<BillingChange>
{
    public void Configure(EntityTypeBuilder<BillingChange> b)
    {
        b.ToTable("billing_changes");
        b.HasKey(x => x.Id);
        b.Property(x => x.PreviousCycle).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.NewCycle).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.PreviousAmount).HasPrecision(12, 2);
        b.Property(x => x.NewAmount).HasPrecision(12, 2);
        b.Property(x => x.Reason).HasMaxLength(Tenant.MaxReasonLength);
        b.HasIndex(x => new { x.TenantId, x.ChangedAtUtc });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TenantPaymentConfiguration : IEntityTypeConfiguration<TenantPayment>
{
    public void Configure(EntityTypeBuilder<TenantPayment> b)
    {
        b.ToTable("tenant_payments", t => t.HasCheckConstraint("ck_tenant_payments_amount", "amount > 0"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Amount).HasPrecision(12, 2);
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Reference).HasMaxLength(TenantPayment.MaxReferenceLength);
        b.Property(x => x.Notes).HasMaxLength(TenantPayment.MaxNotesLength);
        b.Property(x => x.VoidReason).HasMaxLength(TenantPayment.MaxNotesLength);
        b.Ignore(x => x.IsVoided);
        b.HasIndex(x => new { x.TenantId, x.PaidOn });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TenantChargeConfiguration : IEntityTypeConfiguration<TenantCharge>
{
    public void Configure(EntityTypeBuilder<TenantCharge> b)
    {
        b.ToTable("tenant_charges", t => t.HasCheckConstraint("ck_tenant_charges_amount", "amount > 0"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Amount).HasPrecision(12, 2);
        b.Property(x => x.Concept).HasMaxLength(TenantCharge.MaxConceptLength).IsRequired();
        b.Property(x => x.VoidReason).HasMaxLength(TenantPayment.MaxNotesLength);
        b.Ignore(x => x.IsVoided);
        b.HasIndex(x => new { x.TenantId, x.ChargedOn });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PlatformDigestLogConfiguration : IEntityTypeConfiguration<Jobs.PlatformDigestLog>
{
    public void Configure(EntityTypeBuilder<Jobs.PlatformDigestLog> b)
    {
        b.ToTable("platform_digests");
        b.HasKey(x => x.Date);
    }
}

internal sealed class AnnouncementConfiguration : IEntityTypeConfiguration<Announcement>
{
    public void Configure(EntityTypeBuilder<Announcement> b)
    {
        b.ToTable("announcements");
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).HasMaxLength(Announcement.MaxTitleLength).IsRequired();
        b.Property(x => x.Message).HasMaxLength(Announcement.MaxMessageLength).IsRequired();
        b.Property(x => x.Severity).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.HasIndex(x => new { x.ArchivedAtUtc, x.StartsAtUtc });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> b)
    {
        b.ToTable("employees");
        b.HasKey(x => x.Id);
        b.Property(x => x.EmployeeNumber).HasMaxLength(30).IsRequired();
        b.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        b.Property(x => x.Email).HasMaxLength(200).IsRequired();
        b.Property(x => x.Department).HasMaxLength(100);
        b.Property(x => x.JobTitle).HasMaxLength(100);
        b.HasIndex(x => new { x.TenantId, x.EmployeeNumber }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Email }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.IsActive });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.ManagerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AttendancePolicy>().WithMany().HasForeignKey(x => x.PolicyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<WorkSite>().WithMany().HasForeignKey(x => x.WorkSiteId).OnDelete(DeleteBehavior.Restrict);

        // Modalidad de trabajo: 7 letras (domingo a sábado) y domicilio para home office.
        b.Property(x => x.WorkWeekCode).HasMaxLength(7).IsFixedLength().HasDefaultValue("OOOOOOO").IsRequired();
        b.Property(x => x.HomeAddress).HasMaxLength(HomeLocation.MaxAddressLength);
        b.Ignore(x => x.WorkWeek);
        b.Ignore(x => x.Home);
        b.ToTable(t => t.HasCheckConstraint("ck_employees_work_week", "work_week_code ~ '^[OHA]{7}$'"));
    }
}

internal sealed class EmployeePhotoConfiguration : IEntityTypeConfiguration<EmployeePhoto>
{
    public void Configure(EntityTypeBuilder<EmployeePhoto> b)
    {
        b.ToTable("employee_photos", t => t.HasCheckConstraint("ck_employee_photos_size", $"octet_length(content) <= {EmployeePhoto.MaxBytes}"));
        b.HasKey(x => x.Id);
        b.Property(x => x.ContentType).HasMaxLength(30).IsRequired();
        b.Property(x => x.Content).IsRequired();
        b.HasIndex(x => x.EmployeeId).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithOne().HasForeignKey<EmployeePhoto>(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class FaceEnrollmentConfiguration : IEntityTypeConfiguration<FaceEnrollment>
{
    public void Configure(EntityTypeBuilder<FaceEnrollment> b)
    {
        b.ToTable("face_enrollments", t => t.HasCheckConstraint("ck_face_enrollments_size", $"octet_length(content) <= {FaceEnrollment.MaxBytes}"));
        b.HasKey(x => x.Id);
        b.Property(x => x.ContentType).HasMaxLength(30).IsRequired();
        b.Property(x => x.Content).IsRequired();
        b.Property(x => x.ConsentVersion).HasMaxLength(20).IsRequired();
        b.HasIndex(x => x.EmployeeId).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithOne().HasForeignKey<FaceEnrollment>(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AccessSelfieConfiguration : IEntityTypeConfiguration<AccessSelfie>
{
    public void Configure(EntityTypeBuilder<AccessSelfie> b)
    {
        b.ToTable("access_selfies", t => t.HasCheckConstraint("ck_access_selfies_size", $"octet_length(content) <= {AccessSelfie.MaxBytes}"));
        b.HasKey(x => x.Id);
        b.Property(x => x.ContentType).HasMaxLength(30).IsRequired();
        b.Property(x => x.Content).IsRequired();
        b.Property(x => x.Review).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.HasIndex(x => new { x.EmployeeId, x.TakenAtUtc });
        b.HasIndex(x => x.AccessEventId);
        b.HasIndex(x => x.AccessAttemptId);
        b.HasIndex(x => x.TakenAtUtc);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PushDeviceConfiguration : IEntityTypeConfiguration<Domain.Notifications.PushDevice>
{
    public void Configure(EntityTypeBuilder<Domain.Notifications.PushDevice> b)
    {
        b.ToTable("push_devices");
        b.HasKey(x => x.Id);
        b.Property(x => x.Platform).HasConversion<string>().HasMaxLength(10).IsRequired();
        b.Property(x => x.Token).HasMaxLength(Domain.Notifications.PushDevice.MaxTokenLength).IsRequired();
        b.Property(x => x.DeviceName).HasMaxLength(100);
        b.Property(x => x.AppVersion).HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.Token }).IsUnique();
        b.HasIndex(x => x.EmployeeId);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class EmployeeDeviceConfiguration : IEntityTypeConfiguration<EmployeeDevice>
{
    public void Configure(EntityTypeBuilder<EmployeeDevice> b)
    {
        b.ToTable("employee_devices");
        b.HasKey(x => x.Id);
        b.Property(x => x.Fingerprint).HasMaxLength(64).IsRequired();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Platform).HasMaxLength(40).IsRequired();
        b.Property(x => x.Browser).HasMaxLength(40).IsRequired();
        b.Property(x => x.Model).HasMaxLength(80);
        b.Property(x => x.UserAgent).HasMaxLength(EmployeeDevice.MaxUserAgentLength).IsRequired();
        b.Property(x => x.LastIpAddress).HasMaxLength(64);
        b.Property(x => x.Approval).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Ignore(x => x.IsApproved);
        b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.Fingerprint }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AccessAttemptConfiguration : IEntityTypeConfiguration<AccessAttempt>
{
    public void Configure(EntityTypeBuilder<AccessAttempt> b)
    {
        b.ToTable("access_attempts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Reason).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.Property(x => x.IpAddress).HasMaxLength(64);
        b.Property(x => x.ZoneKind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.ZoneName).HasMaxLength(ZoneSnapshot.MaxNameLength);
        b.HasIndex(x => new { x.TenantId, x.AttemptedAtUtc });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class WorkSiteConfiguration : IEntityTypeConfiguration<WorkSite>
{
    public void Configure(EntityTypeBuilder<WorkSite> b)
    {
        b.ToTable("work_sites");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Address).HasMaxLength(WorkSite.MaxAddressLength);
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AccessEventConfiguration : IEntityTypeConfiguration<AccessEvent>
{
    public void Configure(EntityTypeBuilder<AccessEvent> b)
    {
        b.ToTable("access_events");
        b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.IpAddress).HasMaxLength(AccessEvent.MaxIpLength);
        b.Property(x => x.Signature).HasMaxLength(64).IsFixedLength();
        b.Property(x => x.ZoneKind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.ZoneName).HasMaxLength(ZoneSnapshot.MaxNameLength);
        b.HasIndex(x => x.IncidenceId);
        b.HasIndex(x => new { x.KioskId, x.OccurredAtUtc });
        b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.OccurredAtUtc });
        // Bitácora de toda la empresa ordenada por fecha.
        b.HasIndex(x => new { x.TenantId, x.OccurredAtUtc });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AttendancePolicyConfiguration : IEntityTypeConfiguration<AttendancePolicy>
{
    public void Configure(EntityTypeBuilder<AttendancePolicy> b)
    {
        b.ToTable("attendance_policies");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.RequireOvertimeAuthorization).HasDefaultValue(false);
        b.Property(x => x.OvertimeThresholdMinutes).HasDefaultValue(0);
        b.Property(x => x.OvertimeRoundingMinutes).HasDefaultValue(0);
        b.Ignore(x => x.Overtime);
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);

        b.OwnsMany(x => x.Days, d =>
        {
            d.ToTable("attendance_policy_days");
            d.WithOwner().HasForeignKey("PolicyId");
            d.HasKey("PolicyId", nameof(PolicyDay.Day));
            d.Property(x => x.Day).HasConversion<string>().HasMaxLength(12);
        });
        b.Navigation(x => x.Days).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class HolidayConfiguration : IEntityTypeConfiguration<Holiday>
{
    public void Configure(EntityTypeBuilder<Holiday> b)
    {
        b.ToTable("holidays");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Date }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AttendanceDayConfiguration : IEntityTypeConfiguration<AttendanceDay>
{
    public void Configure(EntityTypeBuilder<AttendanceDay> b)
    {
        b.ToTable("attendance_days");
        b.HasKey(x => x.Id);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Justification).HasConversion<string>().HasMaxLength(30);
        b.HasIndex(x => new { x.EmployeeId, x.Date }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Date });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> b)
    {
        b.ToTable("audit_entries");
        b.HasKey(x => x.Id);
        b.Property(x => x.Action).HasMaxLength(20).IsRequired();
        b.Property(x => x.EntityName).HasMaxLength(60).IsRequired();
        b.Property(x => x.EntityId).HasMaxLength(60);
        b.Property(x => x.Details).HasMaxLength(2000);
        b.Property(x => x.IpAddress).HasMaxLength(45);
        b.HasIndex(x => new { x.TenantId, x.OccurredAtUtc });
    }
}

internal sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> b)
    {
        b.HasIndex(x => x.TenantId);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("refresh_tokens");
        b.HasKey(x => x.Id);
        b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.ReplacedByHash).HasMaxLength(64);
        b.Property(x => x.CreatedByIp).HasMaxLength(45);
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.UserId);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PasswordResetTokenConfiguration : IEntityTypeConfiguration<PasswordResetToken>
{
    public void Configure(EntityTypeBuilder<PasswordResetToken> b)
    {
        b.ToTable("password_reset_tokens");
        b.HasKey(x => x.Id);
        b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.UserId);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class IncidenceConfiguration : IEntityTypeConfiguration<Incidence>
{
    public void Configure(EntityTypeBuilder<Incidence> b)
    {
        b.ToTable("incidences", t => t.HasCheckConstraint("ck_incidences_range", "to_date >= from_date"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.PunchKind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Reason).HasMaxLength(Incidence.MaxReasonLength).IsRequired();
        b.Property(x => x.ReviewComment).HasMaxLength(Incidence.MaxReasonLength);
        b.Property(x => x.ReviewedByName).HasMaxLength(150);
        b.HasIndex(x => new { x.TenantId, x.Status, x.RequestedAtUtc });
        b.HasIndex(x => new { x.EmployeeId, x.FromDate, x.ToDate });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ShiftAssignmentConfiguration : IEntityTypeConfiguration<ShiftAssignment>
{
    public void Configure(EntityTypeBuilder<ShiftAssignment> b)
    {
        b.ToTable("shift_assignments");
        b.HasKey(x => x.Id);
        b.Property(x => x.Note).HasMaxLength(ShiftAssignment.MaxNoteLength);
        b.Ignore(x => x.IsRestDay);
        b.HasIndex(x => new { x.EmployeeId, x.Date }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Date });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<AttendancePolicy>().WithMany().HasForeignKey(x => x.PolicyId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ShiftRuleConfiguration : IEntityTypeConfiguration<ShiftRule>
{
    public void Configure(EntityTypeBuilder<ShiftRule> b)
    {
        b.ToTable("shift_rules", t => t.HasCheckConstraint("ck_shift_rules_weekdays", "weekdays_code IS NULL OR weekdays_code ~ '^[01]{7}$'"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Note).HasMaxLength(ShiftAssignment.MaxNoteLength);
        b.Property(x => x.WeekdaysCode).HasMaxLength(7).IsFixedLength();
        b.Ignore(x => x.IsRestDay);
        b.HasIndex(x => new { x.EmployeeId, x.StartDate });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<AttendancePolicy>().WithMany().HasForeignKey(x => x.PolicyId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class KioskConfiguration : IEntityTypeConfiguration<Kiosk>
{
    public void Configure(EntityTypeBuilder<Kiosk> b)
    {
        b.ToTable("kiosks");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(Kiosk.MaxNameLength).IsRequired();
        b.Property(x => x.CodeSecret).HasMaxLength(64).IsRequired();
        b.Property(x => x.DeviceTokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<WorkSite>().WithMany().HasForeignKey(x => x.WorkSiteId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class IntegritySealConfiguration : IEntityTypeConfiguration<Domain.Compliance.IntegritySeal>
{
    public void Configure(EntityTypeBuilder<Domain.Compliance.IntegritySeal> b)
    {
        b.ToTable("integrity_seals");
        b.HasKey(x => x.Id);
        b.Property(x => x.Digest).HasMaxLength(64).IsFixedLength().IsRequired();
        b.Property(x => x.PreviousDigest).HasMaxLength(64).IsFixedLength().IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Date }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ReminderLogConfiguration : IEntityTypeConfiguration<Domain.Compliance.ReminderLog>
{
    public void Configure(EntityTypeBuilder<Domain.Compliance.ReminderLog> b)
    {
        b.ToTable("reminder_logs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.Date, x.Kind }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
    }
}
