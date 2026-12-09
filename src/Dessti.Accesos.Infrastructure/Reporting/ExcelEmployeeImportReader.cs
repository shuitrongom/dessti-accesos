using System.Globalization;
using ClosedXML.Excel;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Infrastructure.Reporting;

/// <summary>Lee la plantilla de carga masiva. Acepta las columnas en el orden de la plantilla; la fecha es opcional.</summary>
internal sealed class ExcelEmployeeImportReader : IEmployeeImportReader
{
    public Result<IReadOnlyList<EmployeeImportRow>> Read(Stream file)
    {
        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(file);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new Error("import.invalid_file", "El archivo no es un Excel válido (.xlsx).");
        }

        using (workbook)
        {
            var sheet = workbook.Worksheets.FirstOrDefault();
            if (sheet is null)
            {
                return new Error("import.invalid_file", "El archivo no tiene hojas.");
            }

            var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
            var rows = new List<EmployeeImportRow>();

            // La fila 1 son los encabezados; los datos empiezan en la 2.
            for (var rowNumber = 2; rowNumber <= lastRow; rowNumber++)
            {
                var row = sheet.Row(rowNumber);
                var number = Text(row.Cell(1));
                var name = Text(row.Cell(2));
                var email = Text(row.Cell(3));

                // Fila completamente vacía: se ignora en silencio.
                if (number.Length == 0 && name.Length == 0 && email.Length == 0)
                {
                    continue;
                }

                rows.Add(new EmployeeImportRow(
                    rowNumber,
                    number,
                    name,
                    email,
                    NullableText(row.Cell(4)),
                    NullableText(row.Cell(5)),
                    ParseDate(row.Cell(6))));
            }

            return Result<IReadOnlyList<EmployeeImportRow>>.Success(rows);
        }
    }

    private static string Text(IXLCell cell) => cell.GetValue<string>().Trim();

    private static string? NullableText(IXLCell cell)
    {
        var value = Text(cell);
        return value.Length == 0 ? null : value;
    }

    private static DateOnly? ParseDate(IXLCell cell)
    {
        if (cell.IsEmpty())
        {
            return null;
        }

        if (cell.DataType == XLDataType.DateTime && cell.TryGetValue<DateTime>(out var dateValue))
        {
            return DateOnly.FromDateTime(dateValue);
        }

        var text = cell.GetValue<string>().Trim();
        return DateOnly.TryParse(text, CultureInfo.GetCultureInfo("es-MX"), out var parsed)
            || DateOnly.TryParse(text, CultureInfo.InvariantCulture, out parsed)
            ? parsed
            : null;
    }
}
