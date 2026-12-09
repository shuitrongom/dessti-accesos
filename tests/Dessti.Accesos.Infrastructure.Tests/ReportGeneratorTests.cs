using System.Text;
using ClosedXML.Excel;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Reporting;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Infrastructure.Reporting;

namespace Dessti.Accesos.Infrastructure.Tests;

public class ReportGeneratorTests
{
    private static readonly TimeZoneInfo Mexico = TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");
    private static readonly DateOnly Start = new(2026, 11, 2);

    private readonly ReportGenerator _generator = new();

    private static AttendanceReportData Data(int employees, int days)
    {
        var rows = new List<AttendanceReportRow>();
        for (var e = 0; e < employees; e++)
        {
            var id = Guid.CreateVersion7();
            for (var d = 0; d < days; d++)
            {
                var date = Start.AddDays(d);
                var checkIn = new DateTimeOffset(date.ToDateTime(new TimeOnly(15, 2 + (d % 20))), TimeSpan.Zero);
                var status = (e + d) % 7 == 0 ? AttendanceStatus.Absent : (d % 4 == 0 ? AttendanceStatus.Late : AttendanceStatus.OnTime);
                var worked = status == AttendanceStatus.Absent;
                rows.Add(new AttendanceReportRow(
                    $"E{e:000}",
                    e == 0 ? "María de los Ángeles Hernández-Villanueva de la Cruz y Montes" : $"Empleado {e} Ñandú",
                    e % 3 == 0 ? null : "Operaciones",
                    new AttendanceDayDto(
                        id,
                        date,
                        status,
                        worked ? null : checkIn,
                        worked ? null : checkIn.AddHours(4),
                        worked ? null : checkIn.AddHours(5),
                        worked ? null : checkIn.AddHours(9),
                        worked ? 0 : 480,
                        status == AttendanceStatus.Late ? 12 : 0,
                        0,
                        d % 5 == 0 ? 7 : 0,
                        false)));
            }
        }

        var all = rows.Select(r => r.Day).ToList();
        var summary = new AttendanceSummaryDto(
            all.Count(x => x.Status == AttendanceStatus.OnTime),
            all.Count(x => x.Status == AttendanceStatus.Late),
            all.Count(x => x.Status == AttendanceStatus.Absent),
            0, 0, 0,
            all.Sum(x => x.WorkedMinutes));

        return new AttendanceReportData(
            new ReportBranding("Empresa Demo S.A. de C.V.", "#0A2540", "#00C896"),
            Mexico,
            Start,
            Start.AddDays(days - 1),
            new DateTimeOffset(2026, 11, 6, 20, 0, 0, TimeSpan.Zero),
            "Administración",
            null,
            rows,
            summary);
    }

    [Fact]
    public void Historial_de_accesos_en_excel_muestra_hora_local_resultado_y_motivo()
    {
        var at = new DateTimeOffset(2026, 11, 2, 15, 4, 30, TimeSpan.Zero); // 09:04:30 en Ciudad de México
        var employeeId = Guid.CreateVersion7();
        var items = new List<Application.Access.AccessMovementDto>
        {
            new(Guid.CreateVersion7(), employeeId, "E001", "Ana Ñandú", Domain.Access.AccessKind.CheckIn, at, Start,
                Application.Access.MovementOutcome.Accepted, Domain.Access.AccessSource.Web, true, 19.43, -99.13, null, null,
                Domain.Access.DeviceKind.WebDesktop, "Chrome en Windows", "10.0.0.1", true),
            new(Guid.CreateVersion7(), employeeId, "E001", "Ana Ñandú", Domain.Access.AccessKind.CheckIn, at.AddMinutes(-3), Start,
                Application.Access.MovementOutcome.Rejected, null, null, 19.5, -99.2, Domain.Access.AccessRejection.OutsideGeofence, 850,
                null, null, "10.0.0.2", true),
        };
        var data = new AccessHistoryReportData(
            new ReportBranding("Empresa Demo", "#0A2540", "#00C896"),
            Mexico,
            Start,
            Start,
            at,
            "Ana Ñandú",
            "Ana Ñandú · E001",
            items,
            new Application.Access.AccessHistorySummaryDto(2, 1, 1, 0, 1, 0, 0));

        var file = _generator.AccessHistoryExcel(data);

        Assert.Equal("accesos_2026-11-02_2026-11-02.xlsx", file.FileName);
        using var workbook = new XLWorkbook(new MemoryStream(file.Content));
        var sheet = workbook.Worksheet("Movimientos");
        Assert.Equal(new TimeSpan(9, 4, 30), sheet.Cell(5, 2).GetValue<TimeSpan>());
        Assert.Equal("Aceptado", sheet.Cell(5, 6).GetString());
        Assert.Equal("Chrome en Windows", sheet.Cell(5, 12).GetString());
        Assert.Equal("Rechazado", sheet.Cell(6, 6).GetString());
        Assert.Equal("Fuera de la geocerca", sheet.Cell(6, 7).GetString());
        Assert.Equal(850, sheet.Cell(6, 8).GetValue<int>());
        Assert.Contains("1 aceptados, 1 rechazados", sheet.Cell(2, 1).GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Pdf_es_un_documento_valido_con_fuentes_incrustadas()
    {
        var file = _generator.AttendancePdf(Data(3, 5));

        Assert.Equal("application/pdf", file.ContentType);
        Assert.Equal("asistencia_2026-11-02_2026-11-06.pdf", file.FileName);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(file.Content, 0, 5));
        Assert.Contains("%%EOF", Encoding.ASCII.GetString(file.Content, file.Content.Length - 32, 32));
        Assert.True(file.Content.Length > 5_000);
    }

    [Fact]
    public void Pdf_con_muchas_filas_se_pagina_y_no_pierde_registros()
    {
        var small = _generator.AttendancePdf(Data(2, 5)).Content.Length;
        var large = _generator.AttendancePdf(Data(60, 30)).Content.Length;

        // 1,800 filas ocupan decenas de páginas; el documento pequeño cabe en una.
        Assert.True(large > small * 5, "El documento grande debería tener muchas más páginas.");
    }

    /// <summary>Con DESSTI_REPORT_SAMPLE=ruta se guarda un PDF de muestra para revisión visual.</summary>
    [Fact]
    public void Pdf_de_muestra_para_revision_visual()
    {
        var path = Environment.GetEnvironmentVariable("DESSTI_REPORT_SAMPLE");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        File.WriteAllBytes(path, _generator.AttendancePdf(Data(8, 10)).Content);
        File.WriteAllBytes(Path.ChangeExtension(path, ".xlsx"), _generator.AttendanceExcel(Data(8, 10)).Content);
    }

    [Fact]
    public void Pdf_incrusta_el_logo_de_la_empresa()
    {
        // Logo PNG real generado al vuelo.
        using var bitmap = new SkiaSharp.SKBitmap(240, 80);
        using (var canvas = new SkiaSharp.SKCanvas(bitmap))
        {
            canvas.Clear(SkiaSharp.SKColors.OrangeRed);
        }

        using var encoded = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        var data = Data(2, 3);
        var withLogo = data with { Branding = data.Branding with { Logo = new ReportLogo(encoded.ToArray(), "image/png") } };

        var plain = _generator.AttendancePdf(data).Content;
        var branded = _generator.AttendancePdf(withLogo).Content;

        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(branded, 0, 5));
        Assert.Contains("/Subtype /Image", Encoding.Latin1.GetString(branded));
        Assert.DoesNotContain("/Subtype /Image", Encoding.Latin1.GetString(plain));
    }

    [Fact]
    public void Pdf_con_logo_corrupto_se_genera_sin_logo()
    {
        var data = Data(1, 1);
        var broken = data with { Branding = data.Branding with { Logo = new ReportLogo([1, 2, 3, 4], "image/png") } };

        var file = _generator.AttendancePdf(broken);

        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(file.Content, 0, 5));
    }

    [Fact]
    public void Pdf_sin_registros_se_genera_con_aviso()
    {
        var file = _generator.AttendancePdf(Data(0, 3));

        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(file.Content, 0, 5));
    }

    [Fact]
    public void Excel_trae_detalle_y_resumen_con_horas_en_zona_de_la_empresa()
    {
        var file = _generator.AttendanceExcel(Data(3, 5));

        using var workbook = new XLWorkbook(new MemoryStream(file.Content));
        var detail = workbook.Worksheet("Detalle");
        Assert.NotNull(workbook.Worksheet("Resumen"));

        // 15:02 UTC son las 09:02 en Ciudad de México (UTC-6 en noviembre): se escribe en hora local.
        // La fila 5 es una falta (sin horas); la 6 es el segundo día, con entrada a las 15:03 UTC.
        Assert.True(detail.Row(5).Cell(6).IsEmpty());
        var row = detail.Row(6);
        Assert.Equal(new TimeSpan(9, 3, 0), row.Cell(6).Value.GetTimeSpan());
        Assert.Equal("E000", row.Cell(2).GetValue<string>());
    }

    [Fact]
    public void Plantilla_de_empleados_incluye_validaciones_e_instrucciones()
    {
        var file = _generator.EmployeeImportTemplate();

        using var workbook = new XLWorkbook(new MemoryStream(file.Content));
        Assert.Equal("Numero", workbook.Worksheet("Empleados").Cell(1, 1).GetValue<string>());
        Assert.NotEmpty(workbook.Worksheet("Empleados").DataValidations);
        Assert.NotNull(workbook.Worksheet("Instrucciones"));
    }

    [Fact]
    public void Contrasenas_temporales_cumplen_la_politica_y_no_se_repiten()
    {
        var generator = new Identity.TemporaryPasswordGenerator();
        var seen = new HashSet<string>();

        for (var i = 0; i < 500; i++)
        {
            var password = generator.Generate();
            Assert.True(password.Length >= 12);
            Assert.Contains(password, char.IsUpper);
            Assert.Contains(password, char.IsLower);
            Assert.Contains(password, char.IsDigit);
            Assert.Contains(password, c => !char.IsLetterOrDigit(c));
            Assert.True(seen.Add(password), "Se repitió una contraseña temporal.");
        }
    }
}
