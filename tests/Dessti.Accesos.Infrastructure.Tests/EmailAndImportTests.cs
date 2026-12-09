using ClosedXML.Excel;
using Dessti.Accesos.Infrastructure.Email;
using Dessti.Accesos.Infrastructure.Reporting;

namespace Dessti.Accesos.Infrastructure.Tests;

public class EmailAndImportTests
{
    private readonly EmailComposer _composer = new();

    [Fact]
    public void Texto_propio_de_la_empresa_se_escapa_y_respeta_parrafos()
    {
        var message = _composer.Welcome(
            "ana@demo.com", "Ana", "Demo", "Temp-123456!", "https://app/login",
            "¡Bienvenida al equipo!\n\nCualquier duda <script>alert(1)</script> escribe a RH.");

        // HtmlEncode convierte "¡" en &#161; (se ve igual en el correo); lo importante es el párrafo propio.
        Assert.Contains("Bienvenida al equipo!</p>", message.HtmlBody);
        Assert.Contains("<p>Cualquier duda", message.HtmlBody);
        Assert.DoesNotContain("<script>", message.HtmlBody);
        Assert.Contains("&lt;script&gt;", message.HtmlBody);
        Assert.Contains("Temp-123456!", message.HtmlBody); // La contraseña siempre se incluye.
    }

    [Fact]
    public void Correo_de_baja_no_lleva_boton_ni_enlace()
    {
        var message = _composer.AccessSuspended("ana@demo.com", "Ana", "Demo");

        Assert.Contains("dado de baja", message.HtmlBody);
        Assert.DoesNotContain("<a href", message.HtmlBody);
    }

    [Fact]
    public void Plantilla_de_entradas_y_salidas_se_lee_de_vuelta()
    {
        var template = new ReportGenerator().AccessImportTemplate();

        using var workbook = new XLWorkbook(new MemoryStream(template.Content));
        var sheet = workbook.Worksheet("Registros");
        sheet.Cell(2, 1).Value = "E001";
        sheet.Cell(2, 2).Value = new DateTime(2026, 11, 3);
        sheet.Cell(2, 3).Value = new TimeSpan(9, 2, 0);
        sheet.Cell(2, 6).Value = "18:05";
        sheet.Cell(3, 1).Value = "E002";
        sheet.Cell(3, 2).Value = "2026-11-03";
        sheet.Cell(3, 3).Value = "25:99";

        using var filled = new MemoryStream();
        workbook.SaveAs(filled);
        filled.Position = 0;

        var rows = new ExcelAccessImportReader().Read(filled).Value;

        Assert.Equal(2, rows.Count);
        Assert.Equal(new DateOnly(2026, 11, 3), rows[0].Date);
        Assert.Equal(new TimeOnly(9, 2), rows[0].CheckIn);
        Assert.Equal(new TimeOnly(18, 5), rows[0].CheckOut);
        Assert.Null(rows[0].ParseError);
        Assert.Contains("no es válida", rows[1].ParseError);
    }
}
