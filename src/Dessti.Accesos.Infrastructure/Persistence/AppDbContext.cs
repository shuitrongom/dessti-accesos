using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Audit;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Compliance;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Platform;
using Dessti.Accesos.Domain.Tenants;
using Dessti.Accesos.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Dessti.Accesos.Infrastructure.Persistence;

public sealed class AppDbContext(
    DbContextOptions<AppDbContext> options,
    ICurrentUser? currentUser = null,
    TimeProvider? clock = null,
    IIntegritySigner? signer = null)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IUnitOfWork
{
    public DbSet<Incidence> Incidences => Set<Incidence>();
    public DbSet<ShiftAssignment> ShiftAssignments => Set<ShiftAssignment>();
    public DbSet<ShiftRule> ShiftRules => Set<ShiftRule>();
    public DbSet<Kiosk> Kiosks => Set<Kiosk>();
    public DbSet<IntegritySeal> IntegritySeals => Set<IntegritySeal>();
    public DbSet<ReminderLog> ReminderLogs => Set<ReminderLog>();

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private Guid? _tenantOverride;

    public DbSet<Domain.Hr.EmployeeProfile> EmployeeProfiles => Set<Domain.Hr.EmployeeProfile>();
    public DbSet<Domain.Hr.EmployeeDocument> EmployeeDocuments => Set<Domain.Hr.EmployeeDocument>();
    public DbSet<Domain.Hr.EmployeeMovement> EmployeeMovements => Set<Domain.Hr.EmployeeMovement>();
    public DbSet<Domain.Hr.ChecklistTask> ChecklistTasks => Set<Domain.Hr.ChecklistTask>();
    public DbSet<Domain.Hr.TrainingRecord> TrainingRecords => Set<Domain.Hr.TrainingRecord>();
    public DbSet<Domain.Hr.HrCommunication> HrCommunications => Set<Domain.Hr.HrCommunication>();
    public DbSet<Domain.Hr.CommunicationRead> CommunicationReads => Set<Domain.Hr.CommunicationRead>();
    public DbSet<Domain.Hr.Nom035Survey> Nom035Surveys => Set<Domain.Hr.Nom035Survey>();
    public DbSet<Domain.Hr.IneVerification> IneVerifications => Set<Domain.Hr.IneVerification>();
    public DbSet<Domain.Hr.Nom035Response> Nom035Responses => Set<Domain.Hr.Nom035Response>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantLogo> TenantLogos => Set<TenantLogo>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<EmployeePhoto> EmployeePhotos => Set<EmployeePhoto>();
    public DbSet<Domain.Notifications.PushDevice> PushDevices => Set<Domain.Notifications.PushDevice>();
    public DbSet<FaceEnrollment> FaceEnrollments => Set<FaceEnrollment>();
    public DbSet<AccessSelfie> AccessSelfies => Set<AccessSelfie>();
    public DbSet<WorkSite> WorkSites => Set<WorkSite>();
    public DbSet<AccessEvent> AccessEvents => Set<AccessEvent>();
    public DbSet<EmployeeDevice> EmployeeDevices => Set<EmployeeDevice>();
    public DbSet<AccessAttempt> AccessAttempts => Set<AccessAttempt>();
    public DbSet<AttendancePolicy> Policies => Set<AttendancePolicy>();
    public DbSet<Holiday> Holidays => Set<Holiday>();
    public DbSet<AttendanceDay> AttendanceDays => Set<AttendanceDay>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    /// <summary>Historial de cobro. Solo lo consulta la plataforma; no tiene filtro por empresa.</summary>
    public DbSet<BillingChange> BillingChanges => Set<BillingChange>();

    /// <summary>Pagos recibidos de las empresas. Solo los consulta la plataforma.</summary>
    public DbSet<TenantPayment> TenantPayments => Set<TenantPayment>();

    /// <summary>Cargos adicionales con concepto (venta, implementación…). Solo los consulta la plataforma.</summary>
    public DbSet<TenantCharge> TenantCharges => Set<TenantCharge>();

    /// <summary>Anuncios de Dess-Ti. Las empresas solo los leen filtrados por destinatario y vigencia.</summary>
    public DbSet<Announcement> Announcements => Set<Announcement>();

    /// <summary>Un registro por día enviado del resumen de avisos de la plataforma.</summary>
    public DbSet<Jobs.PlatformDigestLog> PlatformDigests => Set<Jobs.PlatformDigestLog>();

    /// <summary>Empresa activa: sale del usuario autenticado o de un valor explícito (semillas, tareas de sistema).</summary>
    public Guid CurrentTenantId => _tenantOverride ?? currentUser?.TenantId ?? Guid.Empty;

    public void UseTenant(Guid tenantId) => _tenantOverride = tenantId;

    /// <summary>
    /// Permite escribir registros de cualquier empresa en este contexto. Solo lo usa el servicio de plataforma
    /// después de verificar que el usuario es super administrador.
    /// </summary>
    internal async Task AllowCrossTenantWritesAsync(CancellationToken ct)
    {
        _crossTenantWrites = true;
        await EnterPlatformScopeAsync(ct);
    }

    private bool _crossTenantWrites;

    /// <summary>
    /// Verdadero solo para el super administrador y tareas de sistema. La Row-Level Security de PostgreSQL
    /// permite ver todas las empresas únicamente en este caso.
    /// </summary>
    public bool BypassTenantFilter { get; private set; }

    /// <summary>
    /// El super administrador opera sobre todas las empresas durante la petición. Solo debe llamarse
    /// después de verificar el rol (lo hace el servicio de plataforma).
    /// </summary>
    internal Task EnterPlatformScopeAsync(CancellationToken ct)
    {
        BypassTenantFilter = true;
        return SyncSessionAsync(ct);
    }

    /// <summary>
    /// Ejecuta una consulta acotada a una empresa concreta aunque la petición no tenga empresa (login, refresh,
    /// recuperación de contraseña). Mínimo privilegio: no abre las demás empresas. Restaura el estado al terminar.
    /// </summary>
    internal Task<T> WithTenantScopeAsync<T>(Guid tenantId, Func<Task<T>> work, CancellationToken ct) =>
        ScopeAsync(tenantId, BypassTenantFilter, work, ct);

    /// <summary>Ejecuta una consulta de sistema que recorre todas las empresas (cierre automático, semillas).</summary>
    internal Task<T> WithSystemScopeAsync<T>(Func<Task<T>> work, CancellationToken ct) =>
        ScopeAsync(CurrentTenantId, true, work, ct);

    private async Task<T> ScopeAsync<T>(Guid tenantId, bool bypass, Func<Task<T>> work, CancellationToken ct)
    {
        var previousOverride = _tenantOverride;
        var previousBypass = BypassTenantFilter;
        _tenantOverride = tenantId;
        BypassTenantFilter = bypass;
        try
        {
            await SyncSessionAsync(ct);
            return await work();
        }
        finally
        {
            _tenantOverride = previousOverride;
            BypassTenantFilter = previousBypass;
            try
            {
                await SyncSessionAsync(CancellationToken.None);
            }
            catch (System.Data.Common.DbException) when (Database.CurrentTransaction is not null)
            {
                // La transacción quedó abortada por el error original. Al revertirla, PostgreSQL deshace también
                // los set_config hechos dentro de ella, así que la sesión vuelve sola al alcance previo.
                // No se oculta la excepción original.
            }
        }
    }

    /// <summary>
    /// Las variables de sesión se fijan al abrir la conexión. Si ya hay una abierta (por ejemplo dentro de una
    /// transacción), se actualizan en el momento para que la RLS refleje el alcance vigente.
    /// </summary>
    private Task SyncSessionAsync(CancellationToken ct)
    {
        if (!Database.IsRelational())
        {
            return Task.CompletedTask;
        }

        var connection = Database.GetDbConnection();
        return connection.State == System.Data.ConnectionState.Open
            ? TenantSessionInterceptor.ApplyAsync(connection, CurrentTenantId, BypassTenantFilter, ct)
            : Task.CompletedTask;
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Nombres de tablas de Identity consistentes con el resto del esquema (snake_case).
        builder.Entity<AppUser>().ToTable("users");
        builder.Entity<IdentityRole<Guid>>().ToTable("roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");

        // Aislamiento multi-empresa: ninguna consulta puede ver datos de otra empresa.
        builder.Entity<Tenant>().HasQueryFilter(t => t.Id == CurrentTenantId);
        builder.Entity<TenantLogo>().HasQueryFilter(l => l.TenantId == CurrentTenantId);
        builder.Entity<Employee>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<EmployeePhoto>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Domain.Notifications.PushDevice>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<FaceEnrollment>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<AccessSelfie>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<WorkSite>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<AccessEvent>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<EmployeeDevice>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<AccessAttempt>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<AttendancePolicy>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Holiday>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<AttendanceDay>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<AuditEntry>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Incidence>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<ShiftAssignment>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<ShiftRule>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Kiosk>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<IntegritySeal>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<ReminderLog>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Domain.Hr.EmployeeProfile>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Domain.Hr.EmployeeDocument>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Domain.Hr.EmployeeMovement>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Domain.Hr.ChecklistTask>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Domain.Hr.TrainingRecord>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Domain.Hr.HrCommunication>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Domain.Hr.CommunicationRead>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Domain.Hr.Nom035Survey>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Domain.Hr.IneVerification>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Domain.Hr.Nom035Response>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        GuardTenantWrites();
        SignNewAccessEvents();
        AppendAudit();
        return await base.SaveChangesAsync(cancellationToken);
    }

    Task<int> IUnitOfWork.SaveChangesAsync(CancellationToken ct) => SaveChangesAsync(ct);

    /// <summary>Defensa en profundidad: impide guardar datos de una empresa distinta a la activa.</summary>
    private void GuardTenantWrites()
    {
        if (_crossTenantWrites)
        {
            return;
        }

        var tenantId = CurrentTenantId;
        foreach (var entry in ChangeTracker.Entries<TenantEntity>()
                     .Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            if (entry.Entity.TenantId != tenantId)
            {
                throw new InvalidOperationException("Intento de escritura sobre una empresa distinta a la activa.");
            }
        }
    }

    /// <summary>
    /// Firma cada registro nuevo justo antes de guardarlo: punto único, ningún caso de uso puede olvidarlo.
    /// Los registros son inmutables, así que la firma nunca cambia después.
    /// </summary>
    private void SignNewAccessEvents()
    {
        if (signer is null)
        {
            return;
        }

        foreach (var entry in ChangeTracker.Entries<AccessEvent>().Where(e => e.State == EntityState.Added && e.Entity.Signature is null))
        {
            entry.Entity.Sign(signer.Sign(entry.Entity.CanonicalContent()));
        }
    }

    private void AppendAudit()
    {
        var now = _clock.GetUtcNow();
        var audited = ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && e.Entity is Employee or WorkSite or AttendancePolicy or Holiday or Incidence or ShiftAssignment or ShiftRule or Kiosk)
            .ToList();

        foreach (var entry in audited)
        {
            var tenantId = ((TenantEntity)entry.Entity).TenantId;
            var changed = entry.State == EntityState.Modified
                ? string.Join(',', entry.Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name))
                : null;

            AuditEntries.Add(AuditEntry.Create(
                tenantId,
                currentUser?.UserId,
                entry.State.ToString(),
                entry.Entity.GetType().Name,
                ((Entity)entry.Entity).Id.ToString(),
                changed,
                currentUser?.IpAddress,
                now));
        }
    }
}
