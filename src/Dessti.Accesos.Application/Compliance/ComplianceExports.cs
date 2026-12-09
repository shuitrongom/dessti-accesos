using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Access;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Incidences;
using Dessti.Accesos.Application.Reporting;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Compliance;

namespace Dessti.Accesos.Application.Compliance;

/// <summary>Totales de un empleado en el periodo de nómina.</summary>
public sealed record PayrollRow(
    string EmployeeNumber,
    string EmployeeName,
    string? Department,
    int Workdays,
    int DaysWorked,
    int OnTime,
    int Late,
    int LateMinutes,
    int Absences,
    int Justified,
    int VacationDays,
    int SickLeaveDays,
    int PermissionDays,
    int WorkedMinutes,
    int DoubleMinutes,
    int TripleMinutes,
    int RestDayMinutes,
    int UnauthorizedOvertimeMinutes,
    int EarlyLeaveMinutes,
    int MissingCheckOuts);

public sealed record PayrollReportData(
    ReportBranding Branding,
    DateOnly From,
    DateOnly To,
    DateTimeOffset GeneratedAtUtc,
    string GeneratedBy,
    IReadOnlyList<PayrollRow> Rows);

/// <summary>
/// Prenómina y expediente para la autoridad. La prenómina resume el periodo por empleado (faltas, retardos, incidencias
/// y horas extra dobles/triples) para capturar o importar en el sistema de nómina. Las horas extra se calculan por
/// semana (lunes a domingo) y se asignan al periodo en el que cierra cada semana.
/// </summary>
public sealed class ComplianceExports(
    ComplianceHandler compliance,
    IntegrityService integrity,
    AttendanceReportHandler attendanceReport,
    AccessHistoryHandler accessHistory,
    IncidenceHandlers incidenceHandlers,
    IAttendanceRepository attendance,
    IEmployeeRepository employees,
    ITenantRepository tenants,
    IReportGenerator reports,
    ICurrentUser currentUser,
    TimeProvider clock)
{
    public const int MaxPayrollDays = 62;

    public async Task<Result<ReportFile>> PayrollAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (to < from)
        {
            return new Error("payroll.invalid_range", "La fecha final no puede ser anterior a la inicial.");
        }

        if (to.DayNumber - from.DayNumber + 1 > MaxPayrollDays)
        {
            return new Error("payroll.range_too_large", $"El periodo de prenómina es de hasta {MaxPayrollDays} días.");
        }

        var people = await compliance.PeopleAsync(null, ct);
        if (people.IsFailure)
        {
            return people.Error!;
        }

        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return Error.NotFound("tenant.not_found", "La empresa no existe.");
        }

        var ids = people.Value.Select(p => p.Id).ToHashSet();
        var days = (await attendance.ListDaysAsync(null, from, to, ct, ids)).GroupBy(d => d.EmployeeId).ToDictionary(g => g.Key, g => g.ToList());

        // Semanas que cierran (domingo) dentro del periodo.
        var weeks = new Dictionary<Guid, (int Double, int Triple, int RestDay, int Unauthorized)>();
        for (var sunday = LaborLaw.WeekStart(from).AddDays(6); sunday <= to; sunday = sunday.AddDays(7))
        {
            if (sunday < from)
            {
                continue;
            }

            foreach (var row in await compliance.EvaluateAsync(people.Value, sunday.AddDays(-6), ct))
            {
                var current = weeks.GetValueOrDefault(row.EmployeeId);
                weeks[row.EmployeeId] = (
                    current.Double + row.Week.DoubleMinutes,
                    current.Triple + row.Week.TripleMinutes,
                    current.RestDay + row.Week.RestDayMinutes,
                    current.Unauthorized + row.Week.UnauthorizedOvertimeMinutes);
            }
        }

        var rows = people.Value
            .OrderBy(p => p.FullName, StringComparer.CurrentCulture)
            .Select(p =>
            {
                var list = days.GetValueOrDefault(p.Id) ?? [];
                var justified = list.Where(d => d.Status == AttendanceStatus.Justified).ToList();
                int CountBy(IncidenceType type) => justified.Count(d => d.Justification == type);
                var overtime = weeks.GetValueOrDefault(p.Id);
                return new PayrollRow(
                    p.EmployeeNumber,
                    p.FullName,
                    p.Department,
                    list.Count(d => d.Status is AttendanceStatus.OnTime or AttendanceStatus.Late or AttendanceStatus.Absent or AttendanceStatus.Justified),
                    list.Count(d => d.FirstCheckInUtc is not null),
                    list.Count(d => d.Status == AttendanceStatus.OnTime),
                    list.Count(d => d.Status == AttendanceStatus.Late),
                    list.Sum(d => d.LateMinutes),
                    list.Count(d => d.Status == AttendanceStatus.Absent),
                    justified.Count,
                    CountBy(IncidenceType.Vacation),
                    CountBy(IncidenceType.SickLeave),
                    CountBy(IncidenceType.Permission) + CountBy(IncidenceType.AbsenceJustification),
                    list.Sum(d => d.WorkedMinutes),
                    overtime.Double,
                    overtime.Triple,
                    overtime.RestDay,
                    overtime.Unauthorized,
                    list.Sum(d => d.EarlyLeaveMinutes),
                    list.Count(d => d.MissingCheckOut));
            })
            .ToList();

        var me = currentUser.EmployeeId is { } myId ? await employees.GetAsync(myId, ct) : null;
        return reports.PayrollExcel(new PayrollReportData(
            new ReportBranding(tenant.Name, tenant.PrimaryColor, tenant.AccentColor),
            from,
            to,
            clock.GetUtcNow(),
            me?.FullName ?? "Administración",
            rows));
    }

    /// <summary>
    /// Expediente de jornada de una persona para una inspección o un juicio: reporte de asistencia (PDF y Excel),
    /// bitácora de accesos, jornada semanal con horas extra, incidencias, verificación de integridad y un manifiesto con
    /// la huella SHA-256 de cada archivo.
    /// </summary>
    public async Task<Result<ReportFile>> DossierAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var people = await compliance.PeopleAsync(employeeId, ct);
        if (people.IsFailure)
        {
            return people.Error!;
        }

        var employee = people.Value[0];
        var attendanceData = await attendanceReport.BuildExportAsync(employee.Id, from, to, ct);
        if (attendanceData.IsFailure)
        {
            return attendanceData.Error!;
        }

        var accessData = await accessHistory.BuildExportAsync(new AccessHistoryQuery(employee.Id, from, to), ct);
        if (accessData.IsFailure)
        {
            return accessData.Error!;
        }

        var verification = await integrity.VerifyAsync(from, to, ct);
        if (verification.IsFailure)
        {
            return verification.Error!;
        }

        // La verificación es de toda la empresa: fuera del administrador solo se entrega el resumen, sin el detalle de
        // registros que podrían ser de otras personas.
        var integrityReport = currentUser.IsInRole(Roles.Admin)
            ? verification.Value
            : verification.Value with { Issues = [] };

        var files = new List<(string Name, byte[] Content)>
        {
            ("01_asistencia.pdf", reports.AttendancePdf(attendanceData.Value).Content),
            ("02_asistencia.xlsx", reports.AttendanceExcel(attendanceData.Value).Content),
            ("03_bitacora_accesos.xlsx", reports.AccessHistoryExcel(accessData.Value).Content),
            ("04_jornada_semanal.csv", await WeeklyCsvAsync(employee, from, to, ct)),
            ("05_incidencias.csv", await IncidencesCsvAsync(employee.Id, from, to, ct)),
            ("06_integridad.json", JsonSerializer.SerializeToUtf8Bytes(integrityReport, JsonOptions)),
        };

        var generated = clock.GetUtcNow();
        var manifest = new StringBuilder()
            .AppendLine("EXPEDIENTE DE REGISTRO ELECTRÓNICO DE JORNADA")
            .AppendLine(CultureInfo.InvariantCulture, $"Empresa: {attendanceData.Value.Branding.CompanyName}")
            .AppendLine(CultureInfo.InvariantCulture, $"Persona trabajadora: {employee.FullName} · No. {employee.EmployeeNumber}")
            .AppendLine(CultureInfo.InvariantCulture, $"Periodo: {from:yyyy-MM-dd} a {to:yyyy-MM-dd} (zona horaria {attendanceData.Value.TimeZone.Id})")
            .AppendLine(CultureInfo.InvariantCulture, $"Generado: {generated:yyyy-MM-dd HH:mm:ss} UTC por {attendanceData.Value.GeneratedBy}")
            .AppendLine(CultureInfo.InvariantCulture, $"Integridad del periodo: {verification.Value.Status} · {verification.Value.EventsChecked} registros · {verification.Value.SealedDays} días sellados · cadena {(verification.Value.ChainIntact ? "íntegra" : "ROTA")}")
            .AppendLine(CultureInfo.InvariantCulture, $"Último sello del periodo: {verification.Value.LastDigest ?? "(sin sellar)"}")
            .AppendLine()
            .AppendLine("Huella SHA-256 de cada archivo:");
        foreach (var (name, content) in files)
        {
            manifest.AppendLine(CultureInfo.InvariantCulture, $"{Convert.ToHexString(SHA256.HashData(content))}  {name}");
        }

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files.Append(("00_manifiesto.txt", Encoding.UTF8.GetBytes(manifest.ToString()))))
            {
                var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                entry.LastWriteTime = generated;
                await using var stream = entry.Open();
                await stream.WriteAsync(content, ct);
            }
        }

        var fileName = $"expediente_{Safe(employee.EmployeeNumber)}_{from:yyyy-MM-dd}_{to:yyyy-MM-dd}.zip";
        return new ReportFile(buffer.ToArray(), "application/zip", fileName);
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private async Task<byte[]> WeeklyCsvAsync(Domain.Employees.Employee employee, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var csv = new StringBuilder("Semana (lunes),Trabajado (h),Ordinario (h),Extra doble (h),Extra triple (h),Descanso/festivo trabajado (h),Extra no autorizado (h),Jornada legal (h),Nivel,Hallazgos\r\n");
        for (var week = LaborLaw.WeekStart(from); week <= to; week = week.AddDays(7))
        {
            var row = (await compliance.EvaluateAsync([employee], week, ct))[0].Week;
            csv.Append(string.Join(
                ',',
                Cell(week.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                Hours(row.WorkedMinutes),
                Hours(row.OrdinaryMinutes),
                Hours(row.DoubleMinutes),
                Hours(row.TripleMinutes),
                Hours(row.RestDayMinutes),
                Hours(row.UnauthorizedOvertimeMinutes),
                Hours(row.LegalWeeklyMinutes),
                Cell(row.Level.ToString()),
                Cell(string.Join(" | ", row.Findings.Select(f => f.Message)))));
            csv.Append("\r\n");
        }

        return Utf8WithBom(csv.ToString());
    }

    private async Task<byte[]> IncidencesCsvAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var list = await incidenceHandlers.ListAsync(new IncidenceQuery(employeeId, null, null, from, to, PageSize: IncidenceHandlers.MaxPageSize), ct);
        var csv = new StringBuilder("Tipo,Desde,Hasta,Movimiento,Hora,Minutos extra,Motivo,Estatus,Solicitada (UTC),Revisó,Revisada (UTC),Comentario\r\n");
        foreach (var i in list.IsSuccess ? list.Value.Items : [])
        {
            csv.Append(string.Join(
                ',',
                Cell(IncidenceHandlers.TypeLabels[i.Type]),
                Cell(i.FromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                Cell(i.ToDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                Cell(i.PunchKind?.ToString() ?? string.Empty),
                Cell(i.PunchTime?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty),
                Cell(i.Minutes?.ToString(CultureInfo.InvariantCulture) ?? string.Empty),
                Cell(i.Reason),
                Cell(i.Status.ToString()),
                Cell(i.RequestedAtUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                Cell(i.ReviewedByName ?? string.Empty),
                Cell(i.ReviewedAtUtc?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? string.Empty),
                Cell(i.ReviewComment ?? string.Empty)));
            csv.Append("\r\n");
        }

        return Utf8WithBom(csv.ToString());
    }

    private static string Hours(int minutes) => (minutes / 60.0).ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>Celda CSV entrecomillada y sin fórmulas (evita inyección al abrirla en Excel).</summary>
    private static string Cell(string value)
    {
        var text = value.Length > 0 && "=+-@\t\r".Contains(value[0], StringComparison.Ordinal) ? $"'{value}" : value;
        return $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    private static byte[] Utf8WithBom(string text) => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)];

    private static string Safe(string value) => string.Concat(value.Where(char.IsLetterOrDigit));
}
