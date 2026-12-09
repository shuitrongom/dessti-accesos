using Dessti.Accesos.Application.Attendance;

namespace Dessti.Accesos.Application.Reporting;

public sealed record ReportFile(byte[] Content, string ContentType, string FileName);

/// <summary>Identidad visual de la empresa que se aplica a los documentos generados.</summary>
public sealed record ReportBranding(string CompanyName, string PrimaryColor, string AccentColor, ReportLogo? Logo = null);

/// <summary>Datos ya resueltos para el reporte de asistencia: filas con datos del empleado, totales y contexto.</summary>
public sealed record AttendanceReportData(
    ReportBranding Branding,
    TimeZoneInfo TimeZone,
    DateOnly From,
    DateOnly To,
    DateTimeOffset GeneratedAtUtc,
    string GeneratedBy,
    string? EmployeeScope,
    IReadOnlyList<AttendanceReportRow> Rows,
    AttendanceSummaryDto Summary);

public sealed record AttendanceReportRow(
    string EmployeeNumber,
    string EmployeeName,
    string? Department,
    AttendanceDayDto Day);

/// <summary>Datos resueltos para exportar el historial de accesos (bitácora de movimientos aceptados y rechazados).</summary>
public sealed record AccessHistoryReportData(
    ReportBranding Branding,
    TimeZoneInfo TimeZone,
    DateOnly From,
    DateOnly To,
    DateTimeOffset GeneratedAtUtc,
    string GeneratedBy,
    string? EmployeeScope,
    IReadOnlyList<Access.AccessMovementDto> Items,
    Access.AccessHistorySummaryDto Summary);

/// <summary>Logo de la empresa para incrustar en los documentos.</summary>
public sealed record ReportLogo(byte[] Content, string ContentType);

public interface IReportGenerator
{
    /// <summary>Reporte de asistencia en PDF nativo (vectorial, fuentes incrustadas, paginado).</summary>
    ReportFile AttendancePdf(AttendanceReportData data);

    /// <summary>Reporte de asistencia en Excel, con hoja de detalle y hoja de resumen.</summary>
    ReportFile AttendanceExcel(AttendanceReportData data);

    /// <summary>Historial de accesos en Excel: cada movimiento con origen, equipo, ubicación y motivo de rechazo.</summary>
    ReportFile AccessHistoryExcel(AccessHistoryReportData data);

    /// <summary>Prenómina del periodo por empleado: asistencia, incidencias y horas extra dobles / triples.</summary>
    ReportFile PayrollExcel(Compliance.PayrollReportData data);

    /// <summary>Plantilla Excel para la carga masiva de empleados, con encabezados, validaciones y una fila de ejemplo.</summary>
    ReportFile EmployeeImportTemplate();

    /// <summary>Plantilla Excel para la carga masiva de entradas y salidas (un renglón por empleado y día).</summary>
    ReportFile AccessImportTemplate();
}
