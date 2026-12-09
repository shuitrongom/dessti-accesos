using System.Globalization;
using ClosedXML.Excel;
using Dessti.Accesos.Application.Reporting;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;

namespace Dessti.Accesos.Infrastructure.Reporting;

/// <summary>
/// Genera los documentos de la empresa: PDF nativo (SkiaSharp, MIT) y Excel (ClosedXML, MIT).
/// Los horarios se expresan siempre en la zona horaria de la empresa, no en la del servidor.
/// </summary>
internal sealed class ReportGenerator : IReportGenerator
{
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-MX");

    private static readonly Dictionary<AttendanceStatus, string> StatusLabels = new()
    {
        [AttendanceStatus.OnTime] = "Puntual",
        [AttendanceStatus.Late] = "Retardo",
        [AttendanceStatus.Absent] = "Falta",
        [AttendanceStatus.Holiday] = "Festivo",
        [AttendanceStatus.RestDay] = "Descanso",
        [AttendanceStatus.Pending] = "En curso",
        [AttendanceStatus.NoSchedule] = "Sin horario",
        [AttendanceStatus.Justified] = "Justificado",
    };

    public ReportFile AttendancePdf(AttendanceReportData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new ReportFile(AttendancePdfRenderer.Render(data), "application/pdf", FileName(data, "pdf"));
    }

    public ReportFile AttendanceExcel(AttendanceReportData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var primary = XLColor.FromHtml(data.Branding.PrimaryColor);

        using var workbook = new XLWorkbook();
        workbook.Properties.Title = $"Reporte de asistencia · {data.Branding.CompanyName}";
        workbook.Properties.Author = "Dessti Accesos";
        workbook.Properties.Company = data.Branding.CompanyName;

        WriteDetailSheet(workbook, data, primary);
        WriteSummarySheet(workbook, data, primary);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new ReportFile(stream.ToArray(), ExcelContentType, FileName(data, "xlsx"));
    }

    private static readonly Dictionary<AccessKind, string> KindLabels = new()
    {
        [AccessKind.CheckIn] = "Entrada",
        [AccessKind.MealStart] = "Salida a comer",
        [AccessKind.MealEnd] = "Regreso de comer",
        [AccessKind.CheckOut] = "Salida",
    };

    private static readonly Dictionary<AccessRejection, string> RejectionLabels = new()
    {
        [AccessRejection.OutsideGeofence] = "Fuera de la geocerca",
        [AccessRejection.LocationRequired] = "Sin ubicación",
        [AccessRejection.InvalidSequence] = "Fuera de orden",
        [AccessRejection.LowAccuracy] = "GPS impreciso",
        [AccessRejection.UnapprovedDevice] = "Equipo no autorizado",
        [AccessRejection.InvalidKioskCode] = "Código de kiosco inválido",
    [AccessRejection.MockedLocation] = "Ubicación simulada",
    [AccessRejection.SelfieRequired] = "Sin selfie vigente",
    };

    public ReportFile AccessHistoryExcel(AccessHistoryReportData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var primary = XLColor.FromHtml(data.Branding.PrimaryColor);

        using var workbook = new XLWorkbook();
        workbook.Properties.Title = $"Historial de accesos · {data.Branding.CompanyName}";
        workbook.Properties.Author = "Dessti Accesos";
        workbook.Properties.Company = data.Branding.CompanyName;

        var sheet = workbook.Worksheets.Add("Movimientos");
        var headers = new[]
        {
            "Fecha", "Hora", "No. empleado", "Empleado", "Movimiento", "Resultado", "Motivo de rechazo", "Distancia (m)",
            "Origen", "Registró", "Geocerca", "Equipo", "IP", "Latitud", "Longitud",
        };

        sheet.Cell(1, 1).Value = $"Historial de accesos · {data.Branding.CompanyName}";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 15;
        sheet.Range(1, 1, 1, headers.Length).Merge();

        var generated = TimeZoneInfo.ConvertTime(data.GeneratedAtUtc, data.TimeZone);
        var scope = data.EmployeeScope is { } s ? $" · {s}" : string.Empty;
        sheet.Cell(2, 1).Value =
            $"Del {data.From.ToString("d 'de' MMMM yyyy", Culture)} al {data.To.ToString("d 'de' MMMM yyyy", Culture)}{scope} · " +
            $"{data.Summary.Accepted:N0} aceptados, {data.Summary.Rejected:N0} rechazados · " +
            $"generado el {generated.ToString("dd/MM/yyyy HH:mm", Culture)} por {data.GeneratedBy} · horarios en {data.TimeZone.Id}";
        sheet.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#64748B");
        sheet.Range(2, 1, 2, headers.Length).Merge();

        const int headerRow = 4;
        for (var i = 0; i < headers.Length; i++)
        {
            sheet.Cell(headerRow, i + 1).Value = headers[i];
        }

        var row = headerRow + 1;
        foreach (var m in data.Items)
        {
            var local = TimeZoneInfo.ConvertTime(m.OccurredAtUtc, data.TimeZone);
            var rejected = m.Outcome == Application.Access.MovementOutcome.Rejected;
            sheet.Cell(row, 1).Value = m.LocalDate.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(row, 2).Value = local.TimeOfDay;
            sheet.Cell(row, 3).Value = m.EmployeeNumber;
            sheet.Cell(row, 4).Value = m.EmployeeName;
            sheet.Cell(row, 5).Value = KindLabels.GetValueOrDefault(m.Kind, m.Kind.ToString());
            sheet.Cell(row, 6).Value = rejected ? "Rechazado" : "Aceptado";
            sheet.Cell(row, 7).Value = m.RejectionReason is { } reason ? RejectionLabels.GetValueOrDefault(reason, reason.ToString()) : string.Empty;
            if (m.DistanceMeters is { } distance)
            {
                sheet.Cell(row, 8).Value = distance;
            }

            sheet.Cell(row, 9).Value = m.Source switch
            {
                AccessSource.Web => "Web",
                AccessSource.Mobile => "App móvil",
                AccessSource.Import => "Carga masiva",
                AccessSource.Correction => "Corrección aprobada",
                AccessSource.Kiosk => "Kiosco QR",
                _ => rejected ? "Intento" : string.Empty,
            };
            sheet.Cell(row, 10).Value = m.SelfService switch
            {
                true => "El empleado",
                false => m.Source switch
                {
                    AccessSource.Import => "Carga masiva",
                    AccessSource.Correction => "Incidencia aprobada",
                    _ => "Administración",
                },
                null => string.Empty,
            };
            sheet.Cell(row, 11).Value = m.WithinGeofence switch
            {
                true => "Dentro",
                false => "Fuera",
                null => string.Empty,
            };
            sheet.Cell(row, 12).Value = m.Device ?? string.Empty;
            sheet.Cell(row, 13).Value = m.IpAddress ?? string.Empty;
            if (m.Latitude is { } lat && m.Longitude is { } lon)
            {
                sheet.Cell(row, 14).Value = lat;
                sheet.Cell(row, 15).Value = lon;
            }

            var status = sheet.Cell(row, 6);
            status.Style.Font.Bold = true;
            status.Style.Fill.BackgroundColor = XLColor.FromHtml(rejected ? "#FEE2E2" : "#DCFCE7");
            status.Style.Font.FontColor = XLColor.FromHtml(rejected ? "#991B1B" : "#166534");
            if (m.WithinGeofence == false)
            {
                sheet.Cell(row, 11).Style.Font.FontColor = XLColor.FromHtml("#B45309");
            }

            row++;
        }

        sheet.Column(1).Style.DateFormat.Format = "ddd dd/mm/yyyy";
        sheet.Column(2).Style.DateFormat.Format = "hh:mm:ss";
        sheet.Columns(14, 15).Style.NumberFormat.Format = "0.000000";

        if (data.Items.Count > 0)
        {
            var table = sheet.Range(headerRow, 1, row - 1, headers.Length).CreateTable("Movimientos");
            table.Theme = XLTableTheme.TableStyleLight1;
            table.ShowAutoFilter = true;
        }
        else
        {
            sheet.Cell(headerRow + 1, 1).Value = "No hay movimientos en el periodo seleccionado.";
        }

        StyleHeader(sheet.Range(headerRow, 1, headerRow, headers.Length), primary);
        sheet.Columns(1, headers.Length).AdjustToContents(headerRow, row, 8, 40);
        sheet.SheetView.FreezeRows(headerRow);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
        sheet.PageSetup.SetRowsToRepeatAtTop(headerRow, headerRow);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new ReportFile(stream.ToArray(), ExcelContentType, $"accesos_{data.From:yyyy-MM-dd}_{data.To:yyyy-MM-dd}.xlsx");
    }

    public ReportFile PayrollExcel(Application.Compliance.PayrollReportData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var primary = XLColor.FromHtml(data.Branding.PrimaryColor);

        using var workbook = new XLWorkbook();
        workbook.Properties.Title = $"Prenómina · {data.Branding.CompanyName}";
        workbook.Properties.Author = "Dessti Accesos";
        workbook.Properties.Company = data.Branding.CompanyName;

        var sheet = workbook.Worksheets.Add("Prenómina");
        var headers = new[]
        {
            "No. empleado", "Empleado", "Departamento", "Días laborales", "Días con entrada", "Puntuales", "Retardos", "Min. retardo",
            "Faltas", "Justificados", "Vacaciones", "Incapacidad", "Permisos", "Horas trabajadas", "Extra doble (h)", "Extra triple (h)",
            "Descanso/festivo trabajado (h)", "Extra no autorizado (h)", "Min. salida anticipada", "Sin salida",
        };

        sheet.Cell(1, 1).Value = $"Prenómina · {data.Branding.CompanyName}";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 15;
        sheet.Range(1, 1, 1, headers.Length).Merge();
        sheet.Cell(2, 1).Value =
            $"Del {data.From.ToString("d 'de' MMMM yyyy", Culture)} al {data.To.ToString("d 'de' MMMM yyyy", Culture)} · " +
            $"generado el {data.GeneratedAtUtc.UtcDateTime.ToString("dd/MM/yyyy HH:mm", Culture)} UTC por {data.GeneratedBy} · " +
            "las horas extra se calculan por semana (lunes a domingo) y se asignan al periodo en que cierra la semana";
        sheet.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#64748B");
        sheet.Range(2, 1, 2, headers.Length).Merge();

        const int headerRow = 4;
        for (var i = 0; i < headers.Length; i++)
        {
            sheet.Cell(headerRow, i + 1).Value = headers[i];
        }

        var row = headerRow + 1;
        foreach (var r in data.Rows)
        {
            var values = new XLCellValue[]
            {
                r.EmployeeNumber, r.EmployeeName, r.Department ?? string.Empty, r.Workdays, r.DaysWorked, r.OnTime, r.Late, r.LateMinutes,
                r.Absences, r.Justified, r.VacationDays, r.SickLeaveDays, r.PermissionDays, Math.Round(r.WorkedMinutes / 60.0, 2),
                Math.Round(r.DoubleMinutes / 60.0, 2), Math.Round(r.TripleMinutes / 60.0, 2), Math.Round(r.RestDayMinutes / 60.0, 2),
                Math.Round(r.UnauthorizedOvertimeMinutes / 60.0, 2), r.EarlyLeaveMinutes, r.MissingCheckOuts,
            };
            for (var i = 0; i < values.Length; i++)
            {
                sheet.Cell(row, i + 1).Value = values[i];
            }

            if (r.TripleMinutes > 0)
            {
                sheet.Cell(row, 16).Style.Fill.BackgroundColor = XLColor.FromHtml("#FEE2E2");
                sheet.Cell(row, 16).Style.Font.FontColor = XLColor.FromHtml("#991B1B");
            }

            if (r.Absences > 0)
            {
                sheet.Cell(row, 9).Style.Font.FontColor = XLColor.FromHtml("#991B1B");
            }

            row++;
        }

        if (data.Rows.Count > 0)
        {
            var table = sheet.Range(headerRow, 1, row - 1, headers.Length).CreateTable("Prenomina");
            table.Theme = XLTableTheme.TableStyleLight1;
            table.ShowTotalsRow = true;
            foreach (var header in headers.Skip(3))
            {
                table.Field(header).TotalsRowFunction = XLTotalsRowFunction.Sum;
            }

            table.Field("Empleado").TotalsRowLabel = "Total";
            sheet.Columns(14, 18).Style.NumberFormat.Format = "0.00";
        }
        else
        {
            sheet.Cell(headerRow + 1, 1).Value = "No hay personal en el periodo seleccionado.";
        }

        StyleHeader(sheet.Range(headerRow, 1, headerRow, headers.Length), primary);
        sheet.Columns(1, headers.Length).AdjustToContents(headerRow, row, 8, 40);
        sheet.SheetView.FreezeRows(headerRow);
        sheet.SheetView.FreezeColumns(2);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new ReportFile(stream.ToArray(), ExcelContentType, $"prenomina_{data.From:yyyy-MM-dd}_{data.To:yyyy-MM-dd}.xlsx");
    }

    public ReportFile EmployeeImportTemplate()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Empleados");
        var columns = new[] { "Numero", "NombreCompleto", "Correo", "Departamento", "Puesto", "FechaIngreso" };
        for (var i = 0; i < columns.Length; i++)
        {
            sheet.Cell(1, i + 1).Value = columns[i];
        }

        StyleHeader(sheet.Range(1, 1, 1, columns.Length), XLColor.FromHtml("#1E3A8A"));

        sheet.Cell(2, 1).Value = "E001";
        sheet.Cell(2, 2).Value = "Ana López García";
        sheet.Cell(2, 3).Value = "ana.lopez@empresa.com";
        sheet.Cell(2, 4).Value = "Ventas";
        sheet.Cell(2, 5).Value = "Ejecutiva de cuenta";
        sheet.Cell(2, 6).Value = DateTime.Today;
        sheet.Range(2, 1, 2, columns.Length).Style.Font.FontColor = XLColor.FromHtml("#94A3B8");

        // Validaciones de Excel: guían a quien captura antes de que el servidor revise cada fila.
        const int lastRow = 2001;
        sheet.Column(6).Style.DateFormat.Format = "yyyy-mm-dd";
        var dates = sheet.Range(2, 6, lastRow, 6).CreateDataValidation();
        dates.Date.Between(new DateTime(1950, 1, 1), new DateTime(2100, 12, 31));
        dates.ErrorTitle = "Fecha inválida";
        dates.ErrorMessage = "Escribe la fecha de ingreso como AAAA-MM-DD.";
        dates.InputTitle = "Fecha de ingreso";
        dates.InputMessage = "Formato AAAA-MM-DD, por ejemplo 2026-01-15.";

        var numbers = sheet.Range(2, 1, lastRow, 1).CreateDataValidation();
        numbers.TextLength.Between(1, 20);
        numbers.ErrorMessage = "El número de empleado admite de 1 a 20 caracteres.";

        var names = sheet.Range(2, 2, lastRow, 2).CreateDataValidation();
        names.TextLength.Between(3, 150);
        names.ErrorMessage = "El nombre debe tener entre 3 y 150 caracteres.";

        sheet.Cell(1, 1).CreateComment().AddText("Obligatorio. Único por empresa.");
        sheet.Cell(1, 3).CreateComment().AddText("Obligatorio. Se usa para iniciar sesión y recibir la bienvenida.");
        sheet.Cell(1, 6).CreateComment().AddText("Obligatorio. Formato AAAA-MM-DD.");

        sheet.Columns(1, columns.Length).Width = 24;
        sheet.SheetView.FreezeRows(1);

        var help = workbook.Worksheets.Add("Instrucciones");
        var lines = new[]
        {
            "Carga masiva de empleados",
            string.Empty,
            "1. Captura un empleado por fila en la hoja «Empleados». Puedes borrar la fila de ejemplo.",
            "2. Numero, NombreCompleto, Correo y FechaIngreso son obligatorios. Departamento y Puesto son opcionales.",
            "3. El número y el correo no deben repetirse ni existir ya en el sistema.",
            "4. Cada empleado recibe por correo una contraseña temporal y deberá cambiarla al entrar.",
            "5. Si alguna fila tiene errores, no se guarda ninguna: corrige las filas indicadas y vuelve a subir el archivo.",
            "Máximo 2,000 empleados por archivo.",
        };

        for (var i = 0; i < lines.Length; i++)
        {
            help.Cell(i + 1, 1).Value = lines[i];
        }

        help.Cell(1, 1).Style.Font.Bold = true;
        help.Cell(1, 1).Style.Font.FontSize = 14;
        help.Column(1).Width = 110;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new ReportFile(stream.ToArray(), ExcelContentType, "plantilla_empleados.xlsx");
    }

    public ReportFile AccessImportTemplate()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Registros");
        var columns = new[] { "NumeroEmpleado", "Fecha", "Entrada", "SalidaComida", "RegresoComida", "Salida" };
        for (var i = 0; i < columns.Length; i++)
        {
            sheet.Cell(1, i + 1).Value = columns[i];
        }

        StyleHeader(sheet.Range(1, 1, 1, columns.Length), XLColor.FromHtml("#1E3A8A"));

        const int lastRow = 5001;
        sheet.Column(2).Style.DateFormat.Format = "yyyy-mm-dd";
        sheet.Range(2, 3, lastRow, 6).Style.DateFormat.Format = "hh:mm";

        var dates = sheet.Range(2, 2, lastRow, 2).CreateDataValidation();
        dates.Date.Between(new DateTime(2000, 1, 1), new DateTime(2100, 12, 31));
        dates.ErrorTitle = "Fecha inválida";
        dates.ErrorMessage = "Escribe la fecha como AAAA-MM-DD.";

        var times = sheet.Range(2, 3, lastRow, 6).CreateDataValidation();
        times.Time.Between(TimeSpan.Zero, new TimeSpan(23, 59, 59));
        times.ErrorTitle = "Hora inválida";
        times.ErrorMessage = "Escribe la hora en formato 24 h, por ejemplo 09:05 o 18:30.";
        times.InputTitle = "Hora (24 h)";
        times.InputMessage = "Ejemplo: 09:05. Deja vacía la comida si no la hubo.";

        sheet.Cell(1, 1).CreateComment().AddText("Número de empleado tal como está en el sistema.");
        sheet.Cell(1, 3).CreateComment().AddText("Obligatoria. Hora local de la empresa, formato 24 h.");
        sheet.Cell(1, 4).CreateComment().AddText("Opcional. Si la capturas, captura también el regreso.");
        sheet.Columns(1, columns.Length).Width = 20;
        sheet.SheetView.FreezeRows(1);

        var help = workbook.Worksheets.Add("Instrucciones");
        var lines = new[]
        {
            "Carga masiva de entradas y salidas",
            string.Empty,
            "1. Captura un renglón por empleado y por día en la hoja «Registros».",
            "2. NumeroEmpleado, Fecha y Entrada son obligatorios. La comida (salida y regreso) va completa o vacía; la salida es opcional.",
            "3. Las horas son en la zona horaria de la empresa y deben ir en orden: entrada, salida a comer, regreso, salida.",
            "4. No se sobrescriben días que ya tienen registros ni se aceptan fechas futuras.",
            "5. Si alguna fila tiene errores no se guarda ninguna: corrige las filas indicadas y vuelve a subir el archivo.",
            "6. Al guardar, cada día se recalcula con la política del empleado (puntualidad, retardos, comida y horas).",
            "Ejemplo: E001 | 2026-11-03 | 09:02 | 14:00 | 14:55 | 18:05",
            "Máximo 5,000 renglones por archivo.",
        };

        for (var i = 0; i < lines.Length; i++)
        {
            help.Cell(i + 1, 1).Value = lines[i];
        }

        help.Cell(1, 1).Style.Font.Bold = true;
        help.Cell(1, 1).Style.Font.FontSize = 14;
        help.Column(1).Width = 120;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new ReportFile(stream.ToArray(), ExcelContentType, "plantilla_entradas_salidas.xlsx");
    }

    private static void WriteDetailSheet(XLWorkbook workbook, AttendanceReportData data, XLColor primary)
    {
        var sheet = workbook.Worksheets.Add("Detalle");
        var headers = new[]
        {
            "Fecha", "No. empleado", "Empleado", "Departamento", "Estatus", "Entrada", "Sale a comer",
            "Regresa de comer", "Salida", "Horas trabajadas", "Retardo (min)", "Salida anticipada (min)", "Exceso comida (min)", "Sin salida",
            "Intentos rechazados",
        };

        WriteTitle(sheet, data, headers.Length);
        const int headerRow = 4;
        for (var i = 0; i < headers.Length; i++)
        {
            sheet.Cell(headerRow, i + 1).Value = headers[i];
        }

        StyleHeader(sheet.Range(headerRow, 1, headerRow, headers.Length), primary);

        var row = headerRow + 1;
        foreach (var r in data.Rows)
        {
            var d = r.Day;
            sheet.Cell(row, 1).Value = d.Date.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(row, 2).Value = r.EmployeeNumber;
            sheet.Cell(row, 3).Value = r.EmployeeName;
            sheet.Cell(row, 4).Value = r.Department ?? string.Empty;
            sheet.Cell(row, 5).Value = StatusLabels.GetValueOrDefault(d.Status, d.Status.ToString());
            SetTime(sheet.Cell(row, 6), d.FirstCheckInUtc, data.TimeZone);
            SetTime(sheet.Cell(row, 7), d.MealStartUtc, data.TimeZone);
            SetTime(sheet.Cell(row, 8), d.MealEndUtc, data.TimeZone);
            SetTime(sheet.Cell(row, 9), d.LastCheckOutUtc, data.TimeZone);
            sheet.Cell(row, 10).Value = Math.Round(d.WorkedMinutes / 60.0, 2);
            sheet.Cell(row, 11).Value = d.LateMinutes;
            sheet.Cell(row, 12).Value = d.EarlyLeaveMinutes;
            sheet.Cell(row, 13).Value = d.MealOverMinutes;
            sheet.Cell(row, 14).Value = d.MissingCheckOut ? "Sí" : "No";
            sheet.Cell(row, 15).Value = d.RejectedAttempts;
            ColorStatus(sheet.Cell(row, 5), d.Status);
            row++;
        }

        sheet.Column(1).Style.DateFormat.Format = "ddd dd/mm/yyyy";
        sheet.Range(headerRow + 1, 6, Math.Max(row - 1, headerRow + 1), 9).Style.DateFormat.Format = "hh:mm";
        sheet.Column(10).Style.NumberFormat.Format = "0.00";

        if (data.Rows.Count > 0)
        {
            var table = sheet.Range(headerRow, 1, row - 1, headers.Length).CreateTable("Asistencia");
            table.Theme = XLTableTheme.TableStyleLight1;
            table.ShowAutoFilter = true;
            StyleHeader(sheet.Range(headerRow, 1, headerRow, headers.Length), primary);
        }
        else
        {
            sheet.Cell(headerRow + 1, 1).Value = "No hay registros en el periodo seleccionado.";
        }

        sheet.Columns(1, headers.Length).AdjustToContents(headerRow, row, 10, 40);
        sheet.SheetView.FreezeRows(headerRow);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
        sheet.PageSetup.SetRowsToRepeatAtTop(headerRow, headerRow);
    }

    private static void WriteSummarySheet(XLWorkbook workbook, AttendanceReportData data, XLColor primary)
    {
        var sheet = workbook.Worksheets.Add("Resumen");
        var headers = new[]
        {
            "No. empleado", "Empleado", "Departamento", "Días laborales", "Puntuales", "Retardos", "Faltas",
            "Min. retardo", "Min. exceso comida", "Horas trabajadas", "Puntualidad",
        };

        WriteTitle(sheet, data, headers.Length);
        const int headerRow = 4;
        for (var i = 0; i < headers.Length; i++)
        {
            sheet.Cell(headerRow, i + 1).Value = headers[i];
        }

        var row = headerRow + 1;
        var groups = data.Rows
            .GroupBy(r => (r.EmployeeNumber, r.EmployeeName, r.Department))
            .OrderBy(g => g.Key.EmployeeName, StringComparer.CurrentCulture);

        foreach (var g in groups)
        {
            var days = g.Select(x => x.Day).ToList();
            var workdays = days.Count(d => d.Status is AttendanceStatus.OnTime or AttendanceStatus.Late or AttendanceStatus.Absent);
            var onTime = days.Count(d => d.Status == AttendanceStatus.OnTime);

            sheet.Cell(row, 1).Value = g.Key.EmployeeNumber;
            sheet.Cell(row, 2).Value = g.Key.EmployeeName;
            sheet.Cell(row, 3).Value = g.Key.Department ?? string.Empty;
            sheet.Cell(row, 4).Value = workdays;
            sheet.Cell(row, 5).Value = onTime;
            sheet.Cell(row, 6).Value = days.Count(d => d.Status == AttendanceStatus.Late);
            sheet.Cell(row, 7).Value = days.Count(d => d.Status == AttendanceStatus.Absent);
            sheet.Cell(row, 8).Value = days.Sum(d => d.LateMinutes);
            sheet.Cell(row, 9).Value = days.Sum(d => d.MealOverMinutes);
            sheet.Cell(row, 10).Value = Math.Round(days.Sum(d => d.WorkedMinutes) / 60.0, 2);
            if (workdays > 0)
            {
                sheet.Cell(row, 11).Value = (double)onTime / workdays;
            }

            row++;
        }

        if (row > headerRow + 1)
        {
            var table = sheet.Range(headerRow, 1, row - 1, headers.Length).CreateTable("ResumenEmpleados");
            table.Theme = XLTableTheme.TableStyleLight1;
            table.ShowTotalsRow = true;
            foreach (var column in new[] { "Días laborales", "Puntuales", "Retardos", "Faltas", "Min. retardo", "Min. exceso comida", "Horas trabajadas" })
            {
                table.Field(column).TotalsRowFunction = XLTotalsRowFunction.Sum;
            }

            table.Field("Empleado").TotalsRowLabel = "Total";
            sheet.Column(10).Style.NumberFormat.Format = "0.00";
            sheet.Column(11).Style.NumberFormat.Format = "0%";

            var rates = sheet.Range(headerRow + 1, 11, row - 1, 11);
            rates.AddConditionalFormat().ColorScale().LowestValue(XLColor.FromHtml("#FCA5A5")).Midpoint(XLCFContentType.Number, 0.85, XLColor.FromHtml("#FDE68A")).HighestValue(XLColor.FromHtml("#86EFAC"));
        }

        StyleHeader(sheet.Range(headerRow, 1, headerRow, headers.Length), primary);
        sheet.Columns(1, headers.Length).AdjustToContents(headerRow, row, 10, 40);
        sheet.SheetView.FreezeRows(headerRow);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
    }

    private static void WriteTitle(IXLWorksheet sheet, AttendanceReportData data, int width)
    {
        sheet.Cell(1, 1).Value = $"Reporte de asistencia · {data.Branding.CompanyName}";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 15;
        sheet.Range(1, 1, 1, width).Merge();

        var generated = TimeZoneInfo.ConvertTime(data.GeneratedAtUtc, data.TimeZone);
        var scope = data.EmployeeScope is { } s ? $" · {s}" : string.Empty;
        sheet.Cell(2, 1).Value =
            $"Del {data.From.ToString("d 'de' MMMM yyyy", Culture)} al {data.To.ToString("d 'de' MMMM yyyy", Culture)}{scope} · " +
            $"generado el {generated.ToString("dd/MM/yyyy HH:mm", Culture)} por {data.GeneratedBy} · horarios en {data.TimeZone.Id}";
        sheet.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#64748B");
        sheet.Range(2, 1, 2, width).Merge();
    }

    private static void StyleHeader(IXLRange range, XLColor primary)
    {
        range.Style.Font.Bold = true;
        range.Style.Font.FontColor = XLColor.White;
        range.Style.Fill.BackgroundColor = primary;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Alignment.WrapText = true;
    }

    private static void SetTime(IXLCell cell, DateTimeOffset? utc, TimeZoneInfo tz)
    {
        if (utc is { } value)
        {
            // Excel guarda la hora como fracción de día; así el usuario puede sumar o filtrar.
            cell.Value = TimeZoneInfo.ConvertTime(value, tz).TimeOfDay;
        }
    }

    private static void ColorStatus(IXLCell cell, AttendanceStatus status)
    {
        var (fill, font) = status switch
        {
            AttendanceStatus.OnTime => ("#DCFCE7", "#166534"),
            AttendanceStatus.Late => ("#FEF3C7", "#92400E"),
            AttendanceStatus.Absent => ("#FEE2E2", "#991B1B"),
            AttendanceStatus.Holiday or AttendanceStatus.Pending => ("#E0F2FE", "#075985"),
            _ => ("#F1F5F9", "#475569"),
        };

        cell.Style.Fill.BackgroundColor = XLColor.FromHtml(fill);
        cell.Style.Font.FontColor = XLColor.FromHtml(font);
        cell.Style.Font.Bold = true;
    }

    private static string FileName(AttendanceReportData data, string extension) =>
        $"asistencia_{data.From:yyyy-MM-dd}_{data.To:yyyy-MM-dd}.{extension}";
}
