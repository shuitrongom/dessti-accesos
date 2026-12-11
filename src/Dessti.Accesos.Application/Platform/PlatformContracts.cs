using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Platform;
using Dessti.Accesos.Domain.Tenants;
using FluentValidation;

namespace Dessti.Accesos.Application.Platform;

/// <summary>Datos comerciales de una empresa. El super administrador no ve empleados ni asistencia de las empresas.</summary>
public sealed record TenantRowDto(
    Guid Id,
    string Name,
    string TimeZoneId,
    BillingCycle BillingCycle,
    decimal BillingAmount,
    decimal MonthlyEquivalent,
    DateOnly BillingStartDate,
    DateOnly? NextChargeDate,
    bool IsActive,
    int ActiveEmployees,
    string? AdminEmail,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? SuspendedAtUtc,
    int? EmployeeLimit,
    decimal Balance,
    DateOnly? SubscriptionEndsOn = null,
    SubscriptionState SubscriptionState = SubscriptionState.Unlimited,
    int? SubscriptionDaysLeft = null,
    bool IsGroup = false,
    int Companies = 0,
    int? MaxCompanies = null,
    int BillableCompanies = 0,
    decimal PeriodAmount = 0);

/// <summary>Grupo: cuántas empresas puede dar de alta su administrador (null = sin límite).</summary>
public sealed record SetCompanyLimitCommand(int? MaxCompanies);

public sealed class SetCompanyLimitValidator : AbstractValidator<SetCompanyLimitCommand>
{
    public SetCompanyLimitValidator() => RuleFor(x => x.MaxCompanies).InclusiveBetween(1, Tenant.MaxCompaniesLimit).When(x => x.MaxCompanies is not null);
}

/// <summary>
/// Renovación o ajuste de la suscripción. Con <paramref name="Months"/> se suma ese número de meses (1, 3, 6, 12…) a la
/// vigencia actual; con <paramref name="EndsOn"/> se fija una fecha exacta. Sin ninguno se quita el vencimiento.
/// </summary>
public sealed record SetSubscriptionCommand(int? Months, DateOnly? EndsOn, string? Notes);

public sealed record BillingChangeDto(
    Guid Id,
    BillingCycle? PreviousCycle,
    decimal? PreviousAmount,
    BillingCycle NewCycle,
    decimal NewAmount,
    DateOnly EffectiveFrom,
    string? Reason,
    string? ChangedBy,
    DateTimeOffset ChangedAtUtc);

public sealed record CycleBreakdownDto(BillingCycle Cycle, int Tenants, decimal MonthlyRecurring);

public sealed record UpcomingChargeDto(Guid TenantId, string TenantName, DateOnly Date, decimal Amount, BillingCycle Cycle);

public sealed record SignupMonthDto(string Month, int Count, decimal MonthlyRecurring);

/// <summary>
/// Indicadores de la plataforma. Los ingresos se calculan a partir de los esquemas de cobro vigentes
/// de las empresas activas; la plataforma no registra pagos recibidos.
/// </summary>
public sealed record PlatformOverviewDto(
    int Tenants,
    int ActiveTenants,
    int SuspendedTenants,
    decimal MonthlyRecurringRevenue,
    decimal AnnualRecurringRevenue,
    decimal LifetimeRevenue,
    decimal ExpectedNext30Days,
    int ActiveEmployees,
    string Currency,
    decimal CollectedLast30Days,
    decimal OutstandingBalance,
    int TenantsWithBalance,
    IReadOnlyList<CycleBreakdownDto> ByCycle,
    IReadOnlyList<UpcomingChargeDto> UpcomingCharges,
    IReadOnlyList<SignupMonthDto> SignupsByMonth);

/// <summary>Registros de acceso de un día (UTC) en toda la plataforma.</summary>
public sealed record DailyActivityDto(DateOnly Date, int Events);

/// <summary>
/// Uso de una empresa. Solo conteos y fechas: la plataforma no expone quién registró ni dónde.
/// </summary>
public sealed record TenantActivityDto(
    Guid TenantId,
    string TenantName,
    bool IsActive,
    int ActiveEmployees,
    int UsersWithAccess,
    int ActiveSessions,
    int Events24Hours,
    int Events7Days,
    DateTimeOffset? LastEventUtc,
    DateOnly? LastSealDate);

public sealed record PlatformActivityDto(
    int Events24Hours,
    int Events7Days,
    int ActiveSessions,
    int UsersWithAccess,
    IReadOnlyList<DailyActivityDto> Daily,
    IReadOnlyList<TenantActivityDto> Tenants);

/// <summary>Acción del super administrador sobre una empresa (alta, cambio de nombre, cobro, suspensión).</summary>
public sealed record PlatformAuditDto(
    Guid Id,
    Guid TenantId,
    string TenantName,
    string Action,
    string? Details,
    string? Actor,
    string? IpAddress,
    DateTimeOffset OccurredAtUtc);

/// <summary>Estado técnico del servicio y de la base de datos.</summary>
public sealed record SystemHealthDto(
    bool DatabaseOnline,
    double DatabaseLatencyMs,
    string? DatabaseVersion,
    long? DatabaseSizeBytes,
    int AppliedMigrations,
    int PendingMigrations,
    string? LastMigration,
    int TablesWithForcedRls,
    string Version,
    string Runtime,
    string OperatingSystem,
    string Environment,
    int ProcessorCount,
    long WorkingSetBytes,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset ServerTimeUtc,
    string Currency);

/* ───────────── Pagos recibidos y estado de cuenta ───────────── */

public sealed record PaymentDto(
    Guid Id,
    decimal Amount,
    DateOnly PaidOn,
    PaymentMethod Method,
    string? Reference,
    string? Notes,
    string? RecordedBy,
    DateTimeOffset RecordedAtUtc,
    bool IsVoided,
    string? VoidReason,
    DateTimeOffset? VoidedAtUtc);

/// <param name="Units">Grupo: empresas cobradas en ese corte.</param>
public sealed record ExpectedChargeDto(DateOnly Date, decimal Amount, BillingCycle Cycle, int Units = 1, decimal UnitPrice = 0);

/// <param name="Balance">Positivo: lo que la empresa debe. Negativo: saldo a favor.</param>
public sealed record TenantStatementDto(
    Guid TenantId,
    string TenantName,
    decimal Expected,
    decimal Paid,
    decimal Balance,
    DateOnly? NextChargeDate,
    IReadOnlyList<ExpectedChargeDto> Charges,
    IReadOnlyList<PaymentDto> Payments)
{
    /// <summary>Cargos adicionales con concepto (venta, implementación…), incluidos los anulados para el historial.</summary>
    public IReadOnlyList<ExtraChargeDto> ExtraCharges { get; init; } = [];
}

public sealed record ExtraChargeDto(
    Guid Id,
    string Concept,
    decimal Amount,
    DateOnly ChargedOn,
    string? RecordedBy,
    DateTimeOffset RecordedAtUtc,
    bool IsVoided,
    string? VoidReason);

public sealed record RecordChargeCommand(string Concept, decimal Amount, DateOnly ChargedOn);

/* ───────────── Administradores de las empresas (soporte del super administrador) ───────────── */

/// <param name="TenantName">Empresa del administrador (en un grupo puede ser el grupo o una de sus empresas).</param>
public sealed record TenantAdminDto(
    Guid UserId,
    string Email,
    Guid TenantId,
    string TenantName,
    bool IsGroupAdmin,
    bool IsActive,
    bool IsLockedOut,
    DateTimeOffset? LockedUntilUtc,
    int FailedAttempts,
    bool MustChangePassword);

/// <param name="Password">Se muestra una sola vez; el administrador debe cambiarla al entrar.</param>
public sealed record TemporaryPasswordDto(string Email, string Password);

public sealed record RecordPaymentCommand(decimal Amount, DateOnly PaidOn, PaymentMethod Method, string? Reference, string? Notes);

public sealed record VoidPaymentCommand(string Reason);

public sealed record SetPlanCommand(int? EmployeeLimit);

/* ───────────── Anuncios ───────────── */

public sealed record AnnouncementDto(
    Guid Id,
    string Title,
    string Message,
    AnnouncementSeverity Severity,
    Guid? TenantId,
    string? TenantName,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset? EndsAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ArchivedAtUtc,
    bool IsVisible);

public sealed record CreateAnnouncementCommand(
    string Title,
    string Message,
    AnnouncementSeverity Severity,
    Guid? TenantId,
    DateTimeOffset? StartsAtUtc,
    DateTimeOffset? EndsAtUtc);

/// <summary>Anuncio tal como lo ve un usuario de empresa (sin datos internos de la plataforma).</summary>
public sealed record ActiveAnnouncementDto(Guid Id, string Title, string Message, AnnouncementSeverity Severity, DateTimeOffset StartsAtUtc, DateTimeOffset? EndsAtUtc);

/// <summary>Anuncios vigentes para la empresa del usuario actual.</summary>
public interface IAnnouncementFeed
{
    Task<IReadOnlyList<ActiveAnnouncementDto>> ListActiveAsync(CancellationToken ct);
}

/* ───────────── Avisos automáticos ───────────── */

public enum AlertSeverity
{
    Info = 1,
    Warning = 2,
    Critical = 3,
}

/// <param name="Kind">balance_due, charge_soon, plan_full, plan_near, idle, no_activity, seal_late, migrations_pending.</param>
public sealed record PlatformAlertDto(string Kind, AlertSeverity Severity, Guid? TenantId, string? TenantName, string Title, string Detail);

public sealed record CreateTenantCommand(
    string Name,
    string TimeZoneId,
    BillingCycle BillingCycle,
    decimal BillingAmount,
    DateOnly? BillingStartDate,
    string AdminEmail,
    string AdminPassword,
    bool IsGroup = false,
    int? MaxCompanies = null);

public sealed record UpdateTenantCommand(string Name);

public sealed record ChangeBillingCommand(BillingCycle BillingCycle, decimal BillingAmount, DateOnly EffectiveFrom, string? Reason);

public interface IPlatformService
{
    Task<Result<PlatformOverviewDto>> OverviewAsync(CancellationToken ct);
    Task<Result<IReadOnlyList<TenantRowDto>>> ListTenantsAsync(CancellationToken ct);
    Task<Result<TenantRowDto>> CreateTenantAsync(CreateTenantCommand command, CancellationToken ct);
    Task<Result<TenantRowDto>> UpdateTenantAsync(Guid tenantId, UpdateTenantCommand command, CancellationToken ct);
    Task<Result<TenantRowDto>> ChangeBillingAsync(Guid tenantId, ChangeBillingCommand command, CancellationToken ct);
    Task<Result<IReadOnlyList<BillingChangeDto>>> BillingHistoryAsync(Guid tenantId, CancellationToken ct);
    Task<Result<TenantRowDto>> SetActiveAsync(Guid tenantId, bool active, CancellationToken ct);
    Task<Result<PlatformActivityDto>> ActivityAsync(CancellationToken ct);
    Task<Result<IReadOnlyList<PlatformAuditDto>>> AuditAsync(int take, CancellationToken ct);
    Task<Result<SystemHealthDto>> HealthAsync(CancellationToken ct);

    Task<Result<TenantStatementDto>> StatementAsync(Guid tenantId, CancellationToken ct);
    Task<Result<TenantStatementDto>> RecordPaymentAsync(Guid tenantId, RecordPaymentCommand command, CancellationToken ct);
    Task<Result<TenantStatementDto>> VoidPaymentAsync(Guid paymentId, VoidPaymentCommand command, CancellationToken ct);
    Task<Result<TenantStatementDto>> RecordChargeAsync(Guid tenantId, RecordChargeCommand command, CancellationToken ct);
    Task<Result<TenantStatementDto>> VoidChargeAsync(Guid chargeId, VoidPaymentCommand command, CancellationToken ct);

    Task<Result<IReadOnlyList<TenantAdminDto>>> ListAdminsAsync(Guid tenantId, CancellationToken ct);
    Task<Result<IReadOnlyList<TenantAdminDto>>> UnlockAdminAsync(Guid tenantId, Guid userId, CancellationToken ct);
    Task<Result<TemporaryPasswordDto>> ResetAdminPasswordAsync(Guid tenantId, Guid userId, CancellationToken ct);
    Task<Result<TenantRowDto>> SetPlanAsync(Guid tenantId, SetPlanCommand command, CancellationToken ct);
    Task<Result<TenantRowDto>> SetSubscriptionAsync(Guid tenantId, SetSubscriptionCommand command, CancellationToken ct);
    Task<Result<TenantRowDto>> SetCompanyLimitAsync(Guid tenantId, SetCompanyLimitCommand command, CancellationToken ct);

    Task<Result<IReadOnlyList<AnnouncementDto>>> ListAnnouncementsAsync(CancellationToken ct);
    Task<Result<AnnouncementDto>> CreateAnnouncementAsync(CreateAnnouncementCommand command, CancellationToken ct);
    Task<Result<AnnouncementDto>> ArchiveAnnouncementAsync(Guid announcementId, CancellationToken ct);

    Task<Result<IReadOnlyList<PlatformAlertDto>>> AlertsAsync(CancellationToken ct);
}

public sealed class RecordPaymentValidator : AbstractValidator<RecordPaymentCommand>
{
    public RecordPaymentValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0).LessThanOrEqualTo(Tenant.MaxBillingAmount).PrecisionScale(12, 2, true);
        RuleFor(x => x.Method).IsInEnum();
        RuleFor(x => x.Reference).MaximumLength(TenantPayment.MaxReferenceLength);
        RuleFor(x => x.Notes).MaximumLength(TenantPayment.MaxNotesLength);
    }
}

public sealed class RecordChargeValidator : AbstractValidator<RecordChargeCommand>
{
    public RecordChargeValidator()
    {
        RuleFor(x => x.Concept).NotEmpty().MaximumLength(TenantCharge.MaxConceptLength);
        RuleFor(x => x.Amount).GreaterThan(0).LessThanOrEqualTo(Tenant.MaxBillingAmount).PrecisionScale(12, 2, true);
    }
}

public sealed class VoidPaymentValidator : AbstractValidator<VoidPaymentCommand>
{
    public VoidPaymentValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(TenantPayment.MaxNotesLength);
}

public sealed class SetSubscriptionValidator : AbstractValidator<SetSubscriptionCommand>
{
    public SetSubscriptionValidator()
    {
        RuleFor(x => x.Months).InclusiveBetween(1, 60).When(x => x.Months is not null);
        RuleFor(x => x).Must(x => x.Months is null || x.EndsOn is null).WithMessage("Indica los meses o la fecha, no ambos.");
        RuleFor(x => x.Notes).MaximumLength(300);
    }
}

public sealed class SetPlanValidator : AbstractValidator<SetPlanCommand>
{
    public SetPlanValidator() => RuleFor(x => x.EmployeeLimit).InclusiveBetween(1, Tenant.MaxEmployeeLimit).When(x => x.EmployeeLimit is not null);
}

public sealed class CreateAnnouncementValidator : AbstractValidator<CreateAnnouncementCommand>
{
    public CreateAnnouncementValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(Announcement.MaxTitleLength);
        RuleFor(x => x.Message).NotEmpty().MaximumLength(Announcement.MaxMessageLength);
        RuleFor(x => x.Severity).IsInEnum();
    }
}

public sealed class CreateTenantValidator : AbstractValidator<CreateTenantCommand>
{
    public CreateTenantValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.TimeZoneId).NotEmpty().MaximumLength(64);
        RuleFor(x => x.BillingCycle).IsInEnum();
        RuleFor(x => x.BillingAmount).InclusiveBetween(0, Tenant.MaxBillingAmount).PrecisionScale(12, 2, true);
        RuleFor(x => x.AdminEmail).NotEmpty().EmailAddress().MaximumLength(200);
        RuleFor(x => x.AdminPassword).NotEmpty().MinimumLength(12).MaximumLength(200);
    }
}

public sealed class UpdateTenantValidator : AbstractValidator<UpdateTenantCommand>
{
    public UpdateTenantValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
}

public sealed class ChangeBillingValidator : AbstractValidator<ChangeBillingCommand>
{
    public ChangeBillingValidator()
    {
        RuleFor(x => x.BillingCycle).IsInEnum();
        RuleFor(x => x.BillingAmount).InclusiveBetween(0, Tenant.MaxBillingAmount).PrecisionScale(12, 2, true);
        RuleFor(x => x.Reason).MaximumLength(Tenant.MaxReasonLength);
    }
}
