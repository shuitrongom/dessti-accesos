using System.Globalization;
using Dessti.Accesos.Application.Reporting;
using Dessti.Accesos.Domain.Attendance;
using SkiaSharp;

namespace Dessti.Accesos.Infrastructure.Reporting;

/// <summary>
/// Dibuja el reporte de asistencia como PDF vectorial con SkiaSharp: portada con identidad de la empresa,
/// indicadores, detalle diario y resumen por empleado. Las tablas se paginan solas, repiten encabezado
/// y cada página lleva pie con folio "Página X de Y".
/// </summary>
internal sealed class AttendancePdfRenderer : IDisposable
{
    // Carta horizontal en puntos (1/72 de pulgada), la unidad nativa del PDF.
    private const float PageWidth = 792f;
    private const float PageHeight = 612f;
    private const float Margin = 32f;
    private const float ContentWidth = PageWidth - (2 * Margin);
    private const float ContentBottom = PageHeight - 42f;
    private const float BandHeight = 96f;
    private const float CardsHeight = 60f;
    private const float SectionTitleHeight = 30f;
    private const float HeaderRowHeight = 22f;
    private const float RowHeight = 18f;
    private const float SectionGap = 22f;

    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-MX");

    private static readonly SKColor Ink = SKColor.Parse("#0F172A");
    private static readonly SKColor Body = SKColor.Parse("#334155");
    private static readonly SKColor Muted = SKColor.Parse("#64748B");
    private static readonly SKColor Hairline = SKColor.Parse("#E2E8F0");
    private static readonly SKColor Zebra = SKColor.Parse("#F8FAFC");

    private readonly AttendanceReportData data;
    private readonly SKColor primary;
    private readonly SKColor accent;
    private readonly Dictionary<(SKTypeface Face, float Size), SKFont> fonts = [];

    private AttendancePdfRenderer(AttendanceReportData data)
    {
        this.data = data;
        primary = ParseColor(data.Branding.PrimaryColor, SKColor.Parse("#1E3A8A"));
        accent = ParseColor(data.Branding.AccentColor, SKColor.Parse("#60A5FA"));
    }

    private enum Tone
    {
        Normal,
        Muted,
        Strong,
        Good,
        Warn,
        Bad,
        Info,
        Neutral,
    }

    public static byte[] Render(AttendanceReportData data)
    {
        using var renderer = new AttendancePdfRenderer(data);
        return renderer.RenderDocument();
    }

    public void Dispose()
    {
        foreach (var font in fonts.Values)
        {
            font.Dispose();
        }

        fonts.Clear();
    }

    private byte[] RenderDocument()
    {
        var pages = Plan();
        var generatedLocal = TimeZoneInfo.ConvertTime(data.GeneratedAtUtc, data.TimeZone);

        var metadata = new SKDocumentPdfMetadata
        {
            Title = $"Reporte de asistencia · {data.Branding.CompanyName}",
            Subject = $"Asistencia del {data.From:dd/MM/yyyy} al {data.To:dd/MM/yyyy}",
            Author = data.Branding.CompanyName,
            Creator = "Dessti Accesos",
            Producer = "Dessti Accesos",
            Keywords = "asistencia, accesos, reporte",
            Creation = generatedLocal.DateTime,
            Modified = generatedLocal.DateTime,
        };

        using var output = new MemoryStream();
        using (var document = SKDocument.CreatePdf(output, metadata))
        {
            for (var i = 0; i < pages.Count; i++)
            {
                var canvas = document.BeginPage(PageWidth, PageHeight);
                if (i == 0)
                {
                    DrawCover(canvas, generatedLocal);
                }
                else
                {
                    DrawRunningHeader(canvas);
                }

                foreach (var draw in pages[i])
                {
                    draw(canvas);
                }

                DrawFooter(canvas, i + 1, pages.Count);
                document.EndPage();
            }

            document.Close();
        }

        return output.ToArray();
    }

    // ───────────────────────────── Planeación de páginas ─────────────────────────────

    /// <summary>
    /// Reparte las secciones en páginas antes de dibujar, para conocer el total de páginas del folio.
    /// Cada página es una lista de operaciones de dibujo ya posicionadas.
    /// </summary>
    private List<List<Action<SKCanvas>>> Plan()
    {
        var pages = new List<List<Action<SKCanvas>>> { new() };
        var firstTop = BandHeight + 3f + 18f + CardsHeight + SectionGap;
        var otherTop = Margin + 38f;
        var y = firstTop;

        pages[0].Add(DrawCards);

        void NewPage()
        {
            pages.Add([]);
            y = otherTop;
        }

        foreach (var table in BuildTables())
        {
            // Título + encabezado + al menos una fila deben caber juntos; si no, la sección empieza en página nueva.
            if (y + SectionTitleHeight + HeaderRowHeight + RowHeight > ContentBottom)
            {
                NewPage();
            }

            var titleY = y;
            pages[^1].Add(c => DrawSectionTitle(c, table, titleY));
            y += SectionTitleHeight;

            if (table.Rows.Count == 0)
            {
                var emptyY = y;
                pages[^1].Add(c => DrawEmpty(c, table, emptyY));
                y += HeaderRowHeight + 40f + SectionGap;
                continue;
            }

            var index = 0;
            while (index < table.Rows.Count)
            {
                var fit = (int)Math.Floor((ContentBottom - y - HeaderRowHeight) / RowHeight);
                if (fit <= 0)
                {
                    NewPage();
                    continue;
                }

                var count = Math.Min(fit, table.Rows.Count - index);
                var start = index;
                var top = y;
                pages[^1].Add(c => DrawTable(c, table, start, count, top));
                y += HeaderRowHeight + (count * RowHeight);
                index += count;

                if (index < table.Rows.Count)
                {
                    NewPage();
                }
            }

            y += SectionGap;
        }

        return pages;
    }

    private List<Table> BuildTables()
    {
        var detail = new Table(
            "Detalle diario",
            $"{data.Rows.Count.ToString("N0", Culture)} registros",
            [
                new Column("Fecha", 0.95f),
                new Column("No.", 0.62f),
                new Column("Empleado", 2.1f),
                new Column("Departamento", 1.2f),
                new Column("Estatus", 1.0f, IsStatus: true),
                new Column("Entrada", 0.7f, AlignRight: true),
                new Column("Comida", 0.75f, AlignRight: true),
                new Column("Regreso", 0.75f, AlignRight: true),
                new Column("Salida", 0.7f, AlignRight: true),
                new Column("Horas", 0.8f, AlignRight: true),
                new Column("Retardo", 0.75f, AlignRight: true),
                new Column("Exc. comida", 0.92f, AlignRight: true),
            ],
            [.. data.Rows.Select(DetailRow)]);

        var byEmployee = data.Rows
            .GroupBy(r => (r.EmployeeNumber, r.EmployeeName, r.Department))
            .OrderBy(g => g.Key.EmployeeName, StringComparer.CurrentCulture)
            .Select(SummaryRow)
            .ToList();

        var summary = new Table(
            "Resumen por empleado",
            $"{byEmployee.Count.ToString("N0", Culture)} empleados",
            [
                new Column("No.", 0.62f),
                new Column("Empleado", 2.2f),
                new Column("Departamento", 1.3f),
                new Column("Días lab.", 0.8f, AlignRight: true),
                new Column("Puntuales", 0.8f, AlignRight: true),
                new Column("Retardos", 0.8f, AlignRight: true),
                new Column("Faltas", 0.7f, AlignRight: true),
                new Column("Min. retardo", 0.95f, AlignRight: true),
                new Column("Horas", 1.0f, AlignRight: true),
                new Column("Puntualidad", 1.0f, IsStatus: true),
            ],
            byEmployee);

        // Sin registros no tiene sentido un resumen vacío: basta con el aviso del detalle.
        return data.Rows.Count == 0 ? [detail] : [detail, summary];
    }

    private Cell[] DetailRow(AttendanceReportRow row)
    {
        var d = row.Day;
        var (label, tone) = Status(d.Status);
        var checkOut = d.LastCheckOutUtc is null && d.MissingCheckOut
            ? new Cell("Sin salida", Tone.Warn)
            : new Cell(Time(d.LastCheckOutUtc));

        return
        [
            new Cell(d.Date.ToString("ddd dd/MM", Culture)),
            new Cell(row.EmployeeNumber, Tone.Muted),
            new Cell(row.EmployeeName, Tone.Strong),
            new Cell(row.Department ?? "—", Tone.Muted),
            new Cell(label, tone),
            new Cell(Time(d.FirstCheckInUtc)),
            new Cell(Time(d.MealStartUtc)),
            new Cell(Time(d.MealEndUtc)),
            checkOut,
            new Cell(d.WorkedMinutes > 0 ? Hours(d.WorkedMinutes) : "—"),
            d.LateMinutes > 0 ? new Cell($"{d.LateMinutes} min", Tone.Warn) : new Cell("—", Tone.Muted),
            d.MealOverMinutes > 0 ? new Cell($"{d.MealOverMinutes} min", Tone.Warn) : new Cell("—", Tone.Muted),
        ];
    }

    private static Cell[] SummaryRow(IGrouping<(string Number, string Name, string? Department), AttendanceReportRow> group)
    {
        var days = group.Select(r => r.Day).ToList();
        var workdays = days.Count(d => d.Status is AttendanceStatus.OnTime or AttendanceStatus.Late or AttendanceStatus.Absent);
        var onTime = days.Count(d => d.Status == AttendanceStatus.OnTime);
        var late = days.Count(d => d.Status == AttendanceStatus.Late);
        var absent = days.Count(d => d.Status == AttendanceStatus.Absent);
        var lateMinutes = days.Sum(d => d.LateMinutes);
        var worked = days.Sum(d => d.WorkedMinutes);

        Cell punctuality;
        if (workdays == 0)
        {
            punctuality = new Cell("Sin datos", Tone.Neutral);
        }
        else
        {
            var rate = (double)onTime / workdays;
            var tone = rate >= 0.9 ? Tone.Good : rate >= 0.75 ? Tone.Warn : Tone.Bad;
            punctuality = new Cell(rate.ToString("P0", Culture), tone);
        }

        return
        [
            new Cell(group.Key.Number, Tone.Muted),
            new Cell(group.Key.Name, Tone.Strong),
            new Cell(group.Key.Department ?? "—", Tone.Muted),
            new Cell(workdays.ToString(Culture)),
            new Cell(onTime.ToString(Culture)),
            late > 0 ? new Cell(late.ToString(Culture), Tone.Warn) : new Cell("0", Tone.Muted),
            absent > 0 ? new Cell(absent.ToString(Culture), Tone.Bad) : new Cell("0", Tone.Muted),
            lateMinutes > 0 ? new Cell(lateMinutes.ToString("N0", Culture)) : new Cell("—", Tone.Muted),
            new Cell(worked > 0 ? Hours(worked) : "—"),
            punctuality,
        ];
    }

    // ───────────────────────────── Dibujo ─────────────────────────────

    private void DrawCover(SKCanvas canvas, DateTimeOffset generatedLocal)
    {
        using (var band = Fill(primary))
        {
            canvas.DrawRect(0, 0, PageWidth, BandHeight, band);
        }

        using (var stripe = Fill(accent))
        {
            canvas.DrawRect(0, BandHeight, PageWidth, 3f, stripe);
        }

        var onBand = SKColors.White;
        var onBandSoft = SKColors.White.WithAlpha(190);

        // Con logo, se muestra en una placa blanca a la izquierda y el texto se recorre.
        var textLeft = Margin;
        if (DrawLogo(canvas) is { } logoWidth)
        {
            textLeft = Margin + logoWidth + 16f;
        }

        Text(canvas, "DESSTI ACCESOS", textLeft, 30f, ReportFonts.Bold, 8.5f, accent);
        Text(canvas, "Reporte de asistencia", textLeft, 56f, ReportFonts.Bold, 21f, onBand);
        var period = $"{data.Branding.CompanyName}  ·  del {LongDate(data.From)} al {LongDate(data.To)}";
        Text(canvas, Fit(period, ReportFonts.Medium, 10.5f, (ContentWidth * 0.66f) - (textLeft - Margin)), textLeft, 78f, ReportFonts.Medium, 10.5f, onBandSoft);

        var right = PageWidth - Margin;
        Text(canvas, "Generado", right, 34f, ReportFonts.Medium, 8f, onBandSoft, SKTextAlign.Right);
        Text(canvas, generatedLocal.ToString("dd MMM yyyy, HH:mm", Culture), right, 49f, ReportFonts.SemiBold, 10f, onBand, SKTextAlign.Right);
        Text(canvas, Fit($"por {data.GeneratedBy}", ReportFonts.Regular, 8.5f, ContentWidth * 0.3f), right, 63f, ReportFonts.Regular, 8.5f, onBandSoft, SKTextAlign.Right);
        if (data.EmployeeScope is { } scope)
        {
            Text(canvas, Fit(scope, ReportFonts.Medium, 8.5f, ContentWidth * 0.3f), right, 78f, ReportFonts.Medium, 8.5f, onBandSoft, SKTextAlign.Right);
        }
    }

    /// <summary>Dibuja el logo de la empresa ajustado a una placa; devuelve el ancho ocupado o null si no hay logo válido.</summary>
    private float? DrawLogo(SKCanvas canvas)
    {
        if (data.Branding.Logo is not { } logo)
        {
            return null;
        }

        using var image = SKImage.FromEncodedData(logo.Content);
        if (image is null)
        {
            return null;
        }

        const float maxHeight = 52f;
        const float maxWidth = 150f;
        const float padding = 8f;
        var scale = Math.Min(maxHeight / image.Height, maxWidth / image.Width);
        var width = image.Width * scale;
        var height = image.Height * scale;

        var plate = new SKRect(Margin, (BandHeight - height) / 2f - padding, Margin + width + (padding * 2), ((BandHeight + height) / 2f) + padding);
        using (var fill = Fill(SKColors.White))
        {
            canvas.DrawRoundRect(plate, 8f, 8f, fill);
        }

        var target = new SKRect(plate.Left + padding, plate.Top + padding, plate.Left + padding + width, plate.Top + padding + height);
        using var paint = new SKPaint { IsAntialias = true };
        canvas.DrawImage(image, target, new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
        return plate.Width;
    }

    private void DrawCards(SKCanvas canvas)
    {
        var s = data.Summary;
        var workdays = s.OnTime + s.Late + s.Absent;
        var punctuality = workdays == 0 ? "—" : ((double)s.OnTime / workdays).ToString("P0", Culture);

        var cards = new (string Label, string Value, string Caption, SKColor Color)[]
        {
            ("Puntuales", s.OnTime.ToString("N0", Culture), "días a tiempo", SKColor.Parse("#059669")),
            ("Retardos", s.Late.ToString("N0", Culture), "días con retardo", SKColor.Parse("#D97706")),
            ("Faltas", s.Absent.ToString("N0", Culture), "días sin registro", SKColor.Parse("#DC2626")),
            ("Horas trabajadas", Hours(s.TotalWorkedMinutes), "en el periodo", primary),
            ("Puntualidad", punctuality, "de los días laborales", accent),
        };

        const float gap = 10f;
        var width = (ContentWidth - (gap * (cards.Length - 1))) / cards.Length;
        var top = BandHeight + 3f + 18f;

        using var cardFill = Fill(SKColors.White);
        using var cardBorder = Stroke(Hairline, 0.8f);
        for (var i = 0; i < cards.Length; i++)
        {
            var (label, value, caption, color) = cards[i];
            var left = Margin + (i * (width + gap));
            var rect = new SKRect(left, top, left + width, top + CardsHeight);
            canvas.DrawRoundRect(rect, 7f, 7f, cardFill);
            canvas.DrawRoundRect(rect, 7f, 7f, cardBorder);

            using (var bar = Fill(color))
            {
                canvas.DrawRoundRect(new SKRect(left, top + 12f, left + 3f, top + CardsHeight - 12f), 1.5f, 1.5f, bar);
            }

            Text(canvas, label.ToUpperInvariant(), left + 14f, top + 17f, ReportFonts.SemiBold, 7f, Muted);
            Text(canvas, Fit(value, ReportFonts.Bold, 18f, width - 24f), left + 14f, top + 39f, ReportFonts.Bold, 18f, Ink);
            Text(canvas, caption, left + 14f, top + 51f, ReportFonts.Regular, 7.5f, Muted);
        }
    }

    private void DrawRunningHeader(SKCanvas canvas)
    {
        using (var stripe = Fill(primary))
        {
            canvas.DrawRect(0, 0, PageWidth, 4f, stripe);
        }

        var title = $"Reporte de asistencia  ·  {data.Branding.CompanyName}";
        Text(canvas, Fit(title, ReportFonts.SemiBold, 10f, ContentWidth * 0.6f), Margin, Margin + 6f, ReportFonts.SemiBold, 10f, Ink);
        Text(canvas, $"Del {LongDate(data.From)} al {LongDate(data.To)}", PageWidth - Margin, Margin + 6f, ReportFonts.Regular, 8.5f, Muted, SKTextAlign.Right);

        using var line = Stroke(Hairline, 0.8f);
        canvas.DrawLine(Margin, Margin + 16f, PageWidth - Margin, Margin + 16f, line);
    }

    private void DrawFooter(SKCanvas canvas, int page, int total)
    {
        var lineY = PageHeight - 30f;
        using (var line = Stroke(Hairline, 0.8f))
        {
            canvas.DrawLine(Margin, lineY, PageWidth - Margin, lineY, line);
        }

        var baseline = PageHeight - 17f;
        Text(canvas, Fit($"Dessti Accesos  ·  {data.Branding.CompanyName}", ReportFonts.Medium, 7.5f, ContentWidth * 0.4f), Margin, baseline, ReportFonts.Medium, 7.5f, Muted);
        Text(canvas, $"Horarios en zona {data.TimeZone.Id}  ·  Documento confidencial", PageWidth / 2f, baseline, ReportFonts.Regular, 7.5f, Muted, SKTextAlign.Center);
        Text(canvas, $"Página {page} de {total}", PageWidth - Margin, baseline, ReportFonts.SemiBold, 7.5f, Body, SKTextAlign.Right);
    }

    private void DrawSectionTitle(SKCanvas canvas, Table table, float top)
    {
        using (var bullet = Fill(accent))
        {
            canvas.DrawRoundRect(new SKRect(Margin, top + 4f, Margin + 4f, top + 16f), 2f, 2f, bullet);
        }

        Text(canvas, table.Title, Margin + 11f, top + 14.5f, ReportFonts.Bold, 12f, Ink);
        if (table.Subtitle is { } subtitle)
        {
            Text(canvas, subtitle, PageWidth - Margin, top + 14.5f, ReportFonts.Medium, 8.5f, Muted, SKTextAlign.Right);
        }
    }

    private void DrawEmpty(SKCanvas canvas, Table table, float top)
    {
        DrawHeaderRow(canvas, table, top);
        var rect = new SKRect(Margin, top + HeaderRowHeight, PageWidth - Margin, top + HeaderRowHeight + 40f);
        using (var fill = Fill(Zebra))
        {
            canvas.DrawRect(rect, fill);
        }

        Text(canvas, "No hay registros en el periodo seleccionado.", PageWidth / 2f, rect.MidY + 3.5f, ReportFonts.Medium, 9.5f, Muted, SKTextAlign.Center);
    }

    private void DrawTable(SKCanvas canvas, Table table, int start, int count, float top)
    {
        DrawHeaderRow(canvas, table, top);
        var widths = Widths(table);

        using var zebra = Fill(Zebra);
        using var line = Stroke(Hairline, 0.5f);

        var y = top + HeaderRowHeight;
        for (var r = 0; r < count; r++)
        {
            var cells = table.Rows[start + r];
            if (r % 2 == 1)
            {
                canvas.DrawRect(Margin, y, ContentWidth, RowHeight, zebra);
            }

            var x = Margin;
            for (var c = 0; c < table.Columns.Count; c++)
            {
                var column = table.Columns[c];
                var cell = cells[c];
                if (column.IsStatus)
                {
                    DrawPill(canvas, cell, x + 6f, y, widths[c] - 12f);
                }
                else
                {
                    DrawCellText(canvas, cell, column, x, y, widths[c]);
                }

                x += widths[c];
            }

            y += RowHeight;
            canvas.DrawLine(Margin, y, PageWidth - Margin, y, line);
        }
    }

    private void DrawHeaderRow(SKCanvas canvas, Table table, float top)
    {
        using (var fill = Fill(primary))
        {
            canvas.DrawRoundRect(new SKRect(Margin, top, PageWidth - Margin, top + HeaderRowHeight), 4f, 4f, fill);
        }

        var widths = Widths(table);
        var x = Margin;
        for (var c = 0; c < table.Columns.Count; c++)
        {
            var column = table.Columns[c];
            var label = Fit(column.Title.ToUpperInvariant(), ReportFonts.SemiBold, 6.8f, widths[c] - 12f);
            var tx = column.AlignRight ? x + widths[c] - 6f : x + 6f;
            Text(canvas, label, tx, top + 13.8f, ReportFonts.SemiBold, 6.8f, SKColors.White, column.AlignRight ? SKTextAlign.Right : SKTextAlign.Left);
            x += widths[c];
        }
    }

    private void DrawCellText(SKCanvas canvas, Cell cell, Column column, float x, float y, float width)
    {
        var (face, color) = cell.Tone switch
        {
            Tone.Strong => (ReportFonts.SemiBold, Ink),
            Tone.Muted => (ReportFonts.Regular, Muted),
            Tone.Warn => (ReportFonts.SemiBold, SKColor.Parse("#B45309")),
            Tone.Bad => (ReportFonts.SemiBold, SKColor.Parse("#B91C1C")),
            Tone.Good => (ReportFonts.SemiBold, SKColor.Parse("#047857")),
            _ => (ReportFonts.Regular, Body),
        };

        const float size = 7.8f;
        var text = Fit(cell.Text, face, size, width - 12f);
        var baseline = y + (RowHeight / 2f) + 2.8f;
        if (column.AlignRight)
        {
            Text(canvas, text, x + width - 6f, baseline, face, size, color, SKTextAlign.Right);
        }
        else
        {
            Text(canvas, text, x + 6f, baseline, face, size, color);
        }
    }

    private void DrawPill(SKCanvas canvas, Cell cell, float x, float rowTop, float maxWidth)
    {
        var (background, foreground) = cell.Tone switch
        {
            Tone.Good => (SKColor.Parse("#DCFCE7"), SKColor.Parse("#166534")),
            Tone.Warn => (SKColor.Parse("#FEF3C7"), SKColor.Parse("#92400E")),
            Tone.Bad => (SKColor.Parse("#FEE2E2"), SKColor.Parse("#991B1B")),
            Tone.Info => (SKColor.Parse("#E0F2FE"), SKColor.Parse("#075985")),
            _ => (SKColor.Parse("#F1F5F9"), SKColor.Parse("#475569")),
        };

        const float size = 7f;
        var text = Fit(cell.Text, ReportFonts.SemiBold, size, maxWidth - 14f);
        var width = Math.Min(maxWidth, Font(ReportFonts.SemiBold, size).MeasureText(text) + 14f);
        var top = rowTop + 3.5f;
        var rect = new SKRect(x, top, x + width, top + RowHeight - 7f);

        using (var fill = Fill(background))
        {
            canvas.DrawRoundRect(rect, rect.Height / 2f, rect.Height / 2f, fill);
        }

        Text(canvas, text, rect.MidX, rect.MidY + 2.5f, ReportFonts.SemiBold, size, foreground, SKTextAlign.Center);
    }

    // ───────────────────────────── Utilidades ─────────────────────────────

    private static float[] Widths(Table table)
    {
        var total = table.Columns.Sum(c => c.Weight);
        return [.. table.Columns.Select(c => c.Weight / total * ContentWidth)];
    }

    private void Text(SKCanvas canvas, string text, float x, float y, SKTypeface face, float size, SKColor color, SKTextAlign align = SKTextAlign.Left)
    {
        using var paint = Fill(color);
        canvas.DrawText(text, x, y, align, Font(face, size), paint);
    }

    /// <summary>Recorta el texto con puntos suspensivos para que no invada la columna vecina.</summary>
    private string Fit(string text, SKTypeface face, float size, float maxWidth)
    {
        var font = Font(face, size);
        if (font.MeasureText(text) <= maxWidth)
        {
            return text;
        }

        const string ellipsis = "…";
        var low = 0;
        var high = text.Length;
        while (low < high)
        {
            var mid = (low + high + 1) / 2;
            if (font.MeasureText(string.Concat(text.AsSpan(0, mid).TrimEnd(), ellipsis)) <= maxWidth)
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }

        return low == 0 ? ellipsis : string.Concat(text.AsSpan(0, low).TrimEnd(), ellipsis);
    }

    private SKFont Font(SKTypeface face, float size)
    {
        if (!fonts.TryGetValue((face, size), out var font))
        {
            font = new SKFont(face, size) { Subpixel = true, Edging = SKFontEdging.Antialias };
            fonts[(face, size)] = font;
        }

        return font;
    }

    private static SKPaint Fill(SKColor color) => new() { Color = color, IsAntialias = true, Style = SKPaintStyle.Fill };

    private static SKPaint Stroke(SKColor color, float width) =>
        new() { Color = color, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width };

    private static SKColor ParseColor(string value, SKColor fallback) => SKColor.TryParse(value, out var color) ? color : fallback;

    private string Time(DateTimeOffset? utc) =>
        utc is { } value ? TimeZoneInfo.ConvertTime(value, data.TimeZone).ToString("HH:mm", Culture) : "—";

    private static string LongDate(DateOnly date) => date.ToString("d 'de' MMMM yyyy", Culture);

    private static string Hours(int minutes)
    {
        var h = minutes / 60;
        var m = minutes % 60;
        return h == 0 ? $"{m} min" : $"{h.ToString("N0", Culture)} h {m:D2}";
    }

    private static (string Label, Tone Tone) Status(AttendanceStatus status) => status switch
    {
        AttendanceStatus.OnTime => ("Puntual", Tone.Good),
        AttendanceStatus.Late => ("Retardo", Tone.Warn),
        AttendanceStatus.Absent => ("Falta", Tone.Bad),
        AttendanceStatus.Holiday => ("Festivo", Tone.Info),
        AttendanceStatus.RestDay => ("Descanso", Tone.Neutral),
        AttendanceStatus.Pending => ("En curso", Tone.Info),
        AttendanceStatus.NoSchedule => ("Sin horario", Tone.Neutral),
        AttendanceStatus.Justified => ("Justificado", Tone.Info),
        _ => (status.ToString(), Tone.Neutral),
    };

    private sealed record Column(string Title, float Weight, bool AlignRight = false, bool IsStatus = false);

    private sealed record Table(string Title, string? Subtitle, IReadOnlyList<Column> Columns, IReadOnlyList<Cell[]> Rows);

    private readonly record struct Cell(string Text, Tone Tone = Tone.Normal);
}
