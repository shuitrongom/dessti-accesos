using System.Globalization;
using ClosedXML.Excel;
using Dessti.Accesos.Application.Access;
using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Infrastructure.Reporting;

/// <summary>
/// Lee la plantilla de entradas y salidas. Acepta fechas y horas escritas como valor de Excel o como texto
/// (2026-11-03, 03/11/2026; 09:05, 9:05, 18:30). Una celda ilegible se informa en el log, no detiene la lectura.
/// </summary>
internal sealed class ExcelAccessImportReader : IAccessImportReader
{
    private static readonly CultureInfo Mx = CultureInfo.GetCultureInfo("es-MX");
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy"];
    private static readonly string[] TimeFormats = ["HH:mm", "H:mm", "HH:mm:ss", "H:mm:ss"];

    public Result<IReadOnlyList<AccessImportRow>> Read(Stream file)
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
            var sheet = workbook.Worksheets.FirstOrDefault(w => w.Name.Equals("Registros", StringComparison.OrdinalIgnoreCase))
                ?? workbook.Worksheets.FirstOrDefault();
            if (sheet is null)
            {
                return new Error("import.invalid_file", "El archivo no tiene hojas.");
            }

            var rows = new List<AccessImportRow>();
            var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
            for (var r = 2; r <= lastRow; r++)
            {
                var row = sheet.Row(r);
                var number = row.Cell(1).GetValue<string>().Trim();
                if (number.Length == 0 && row.Cell(2).IsEmpty() && row.Cell(3).IsEmpty())
                {
                    continue;
                }

                string? error = null;
                var date = ReadDate(row.Cell(2), ref error);
                var checkIn = ReadTime(row.Cell(3), "Entrada", ref error);
                var mealStart = ReadTime(row.Cell(4), "SalidaComida", ref error);
                var mealEnd = ReadTime(row.Cell(5), "RegresoComida", ref error);
                var checkOut = ReadTime(row.Cell(6), "Salida", ref error);
                if (number.Length == 0)
                {
                    error ??= "Falta el número de empleado.";
                }

                rows.Add(new AccessImportRow(r, number, date, checkIn, mealStart, mealEnd, checkOut, error));
            }

            return Result<IReadOnlyList<AccessImportRow>>.Success(rows);
        }
    }

    private static DateOnly? ReadDate(IXLCell cell, ref string? error)
    {
        if (cell.IsEmpty())
        {
            return null;
        }

        if (cell.DataType == XLDataType.DateTime && cell.TryGetValue<DateTime>(out var value))
        {
            return DateOnly.FromDateTime(value);
        }

        var text = cell.GetValue<string>().Trim();
        if (DateOnly.TryParseExact(text, DateFormats, Mx, DateTimeStyles.None, out var parsed))
        {
            return parsed;
        }

        error ??= $"La fecha '{text}' no es válida; usa AAAA-MM-DD.";
        return null;
    }

    private static TimeOnly? ReadTime(IXLCell cell, string column, ref string? error)
    {
        if (cell.IsEmpty())
        {
            return null;
        }

        switch (cell.DataType)
        {
            case XLDataType.TimeSpan when cell.TryGetValue<TimeSpan>(out var span):
                return TimeOnly.FromTimeSpan(span);
            case XLDataType.DateTime when cell.TryGetValue<DateTime>(out var dateTime):
                return TimeOnly.FromDateTime(dateTime);
            case XLDataType.Number when cell.TryGetValue<double>(out var fraction) && fraction is >= 0 and < 1:
                // Excel guarda la hora como fracción del día.
                return TimeOnly.FromTimeSpan(TimeSpan.FromDays(fraction));
        }

        var text = cell.GetValue<string>().Trim();
        if (TimeOnly.TryParseExact(text, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed;
        }

        error ??= $"La hora de {column} ('{text}') no es válida; usa formato 24 h, por ejemplo 09:05.";
        return null;
    }
}
