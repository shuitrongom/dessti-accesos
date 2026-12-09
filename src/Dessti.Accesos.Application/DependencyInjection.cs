using Dessti.Accesos.Application.Access;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Application.Reporting;
using Dessti.Accesos.Application.Sites;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Dessti.Accesos.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<RegisterAccessValidator>(includeInternalTypes: true);

        services.AddScoped<AttendanceService>();
        services.AddScoped<RegisterAccessHandler>();
        services.AddScoped<TodayAccessHandler>();
        services.AddScoped<AccessHistoryHandler>();
        services.AddScoped<AttendanceClosingService>();
        services.AddScoped<CreateEmployeeHandler>();
        services.AddScoped<EmployeeAdminHandlers>();
        services.AddScoped<ListEmployeesHandler>();
        services.AddScoped<TeamScope>();
        services.AddScoped<EmployeePhotoHandlers>();
        services.AddScoped<FaceHandlers>();
        services.AddScoped<SelfieRetentionService>();
        services.AddScoped<Notifications.PushDeviceHandlers>();
        services.AddScoped<EmployeeAccessHandlers>();
        services.AddScoped<WorkModalityHandlers>();
        services.AddScoped<DeviceHandlers>();
        services.AddScoped<ImportAccessesHandler>();
        services.AddScoped<AttendanceAnalyticsHandler>();
        services.AddScoped<PolicyHandlers>();
        services.AddScoped<HolidayHandlers>();
        services.AddScoped<WorkSiteHandlers>();
        services.AddScoped<AttendanceReportHandler>();
        services.AddScoped<ImportEmployeesHandler>();
        services.AddScoped<Account.PasswordResetService>();
        services.AddScoped<Branding.BrandingHandlers>();
        services.AddScoped<ScheduleResolver>();
        services.AddScoped<ShiftHandlers>();
        services.AddScoped<KioskHandlers>();
        services.AddScoped<Incidences.IncidenceHandlers>();
        services.AddScoped<TeamOverviewHandler>();
        services.AddScoped<Compliance.ComplianceHandler>();
        services.AddScoped<Compliance.IntegrityService>();
        services.AddScoped<Compliance.ComplianceExports>();
        services.AddScoped<Notifications.ReminderService>();
        services.AddScoped<Audit.AuditHandlers>();

        return services;
    }
}
