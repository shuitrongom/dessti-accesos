using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Hr;

/// <summary>
/// Zona de lectura mecánica (MRZ) del reverso de la credencial para votar (formato ICAO 9303 TD1, tres renglones de
/// 30 caracteres, modelos E en adelante). Cada campo trae un dígito verificador: si alguien altera un dato, no cuadra.
/// </summary>
public sealed record IneMrz(
    string DocumentNumber,
    bool DocumentNumberValid,
    string OptionalData,
    DateOnly? BirthDate,
    bool BirthDateValid,
    char Sex,
    DateOnly? ExpiryDate,
    bool ExpiryDateValid,
    bool CompositeValid,
    string Surnames,
    string GivenNames)
{
    public bool AllChecksValid => DocumentNumberValid && BirthDateValid && ExpiryDateValid && CompositeValid;
}

public static partial class IneMrzParser
{
    [GeneratedRegex("[^A-Z0-9<]")]
    private static partial Regex NotMrz();

    /// <summary>Lee los tres renglones de la MRZ (tolera espacios y minúsculas del reconocimiento de texto).</summary>
    public static IneMrz? Parse(string? line1, string? line2, string? line3)
    {
        var l1 = Clean(line1);
        var l2 = Clean(line2);
        var l3 = Clean(line3);
        if (l1.Length != 30 || l2.Length != 30 || l3.Length < 2 || !l1.StartsWith("ID", StringComparison.Ordinal) || l1[2..5] != "MEX")
        {
            return null;
        }

        var number = l1[5..14];
        var names = l3.Split("<<", 2, StringSplitOptions.None);

        return new IneMrz(
            number.Replace("<", string.Empty, StringComparison.Ordinal),
            Check(number) == l1[14],
            l1[15..30].Trim('<'),
            Date(l2[0..6], future: false),
            Check(l2[0..6]) == l2[6],
            l2[7],
            Date(l2[8..14], future: true),
            Check(l2[8..14]) == l2[14],
            Check(string.Concat(l1.AsSpan(5, 25), l2.AsSpan(0, 7), l2.AsSpan(8, 7), l2.AsSpan(18, 11))) == l2[29],
            names[0].Replace('<', ' ').Trim(),
            names.Length > 1 ? names[1].Replace('<', ' ').Trim() : string.Empty);
    }

    /// <summary>Dígito verificador ICAO 9303: pesos 7-3-1, letras A=10…Z=35, relleno "&lt;" = 0.</summary>
    public static char Check(string value)
    {
        int[] weights = [7, 3, 1];
        var sum = 0;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            var v = c switch
            {
                >= '0' and <= '9' => c - '0',
                >= 'A' and <= 'Z' => c - 'A' + 10,
                _ => 0,
            };
            sum += v * weights[i % 3];
        }

        return (char)('0' + (sum % 10));
    }

    private static string Clean(string? line) =>
        line is null ? string.Empty : NotMrz().Replace(line.ToUpperInvariant().Replace(' ', '<'), string.Empty);

    /// <summary>AAMMDD → fecha. La de nacimiento siempre es pasada; la de vigencia, futura o reciente.</summary>
    private static DateOnly? Date(string yymmdd, bool future)
    {
        if (!int.TryParse(yymmdd, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            return null;
        }

        var yy = int.Parse(yymmdd[..2], CultureInfo.InvariantCulture);
        var mm = int.Parse(yymmdd[2..4], CultureInfo.InvariantCulture);
        var dd = int.Parse(yymmdd[4..6], CultureInfo.InvariantCulture);
        var century = future ? 2000 : (yy > (DateTime.UtcNow.Year % 100) ? 1900 : 2000);
        try
        {
            return new DateOnly(century + yy, mm, Math.Max(1, dd));
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}

/// <summary>Datos de la credencial capturados (por el reconocimiento de texto del teléfono o a mano).</summary>
public sealed record IneData(
    string? FullName,
    string? Curp,
    string? ElectorKey,
    string? Cic,
    string? CitizenId,
    int? ValidUntilYear,
    string? MrzLine1,
    string? MrzLine2,
    string? MrzLine3);

public sealed record IneCheck(string Code, string Label, bool Passed, string? Detail, bool Critical);

public enum IneStatus
{
    /// <summary>Todas las validaciones pasaron.</summary>
    Verified = 1,

    /// <summary>Alguna validación no pasó o faltan datos: RH debe revisarla.</summary>
    NeedsReview = 2,

    /// <summary>Vencida, duplicada o con datos que no corresponden.</summary>
    Rejected = 3,
}

public static partial class IneValidator
{
    [GeneratedRegex("^[A-Z]{6}[0-9]{8}[HM][0-9]{3}$")]
    private static partial Regex ElectorKeyPattern();

    /// <summary>
    /// Validaciones sin consultar al INE: formato y dígito verificador de la CURP, formato de la clave de elector y su
    /// coherencia con la CURP, dígitos verificadores de la MRZ, vigencia, coincidencia del nombre y duplicados.
    /// </summary>
    public static (IneStatus Status, IReadOnlyList<IneCheck> Checks) Validate(IneData data, string employeeName, DateOnly today, bool duplicated)
    {
        var checks = new List<IneCheck>();
        var curp = Upper(data.Curp);
        var key = Upper(data.ElectorKey);
        var mrz = IneMrzParser.Parse(data.MrzLine1, data.MrzLine2, data.MrzLine3);

        var curpOk = curp is not null && MexicanIds.IsCurp(curp);
        checks.Add(new("curp", "CURP con formato y dígito verificador válidos", curpOk, curp is null ? "No se capturó la CURP." : null, true));

        var keyOk = key is not null && ElectorKeyPattern().IsMatch(key);
        checks.Add(new("elector_key", "Clave de elector con formato válido (18 caracteres)", keyOk, key is null ? "No se capturó la clave de elector." : null, true));

        if (curpOk && keyOk)
        {
            // Fecha de nacimiento (AAMMDD) y sexo deben ser los mismos en la CURP y en la clave de elector.
            var sameBirth = curp![4..10] == key![6..12];
            var sameSex = curp[10] == key[14];
            checks.Add(new("curp_key_match", "La CURP y la clave de elector corresponden a la misma persona", sameBirth && sameSex,
                sameBirth && sameSex ? null : "La fecha de nacimiento o el sexo no coinciden entre la CURP y la clave de elector.", true));
        }

        if (!string.IsNullOrWhiteSpace(data.Cic))
        {
            checks.Add(new("cic", "CIC de 9 dígitos", Regex.IsMatch(data.Cic.Trim(), "^[0-9]{9}$"), null, false));
        }

        if (mrz is null)
        {
            checks.Add(new("mrz", "Lectura del reverso (zona de lectura mecánica)", false,
                string.IsNullOrWhiteSpace(data.MrzLine1) ? "No se leyó el reverso de la credencial." : "El reverso no se pudo leer completo.", false));
        }
        else
        {
            checks.Add(new("mrz_checks", "Dígitos verificadores del reverso correctos (documento, nacimiento, vigencia y total)", mrz.AllChecksValid,
                mrz.AllChecksValid ? null : "Algún dígito verificador no cuadra: el reverso pudo alterarse o se leyó mal.", true));

            if (curpOk && mrz.BirthDate is { } birth)
            {
                var curpBirth = curp![4..10];
                checks.Add(new("mrz_birth", "Fecha de nacimiento del reverso igual a la de la CURP", birth.ToString("yyMMdd", CultureInfo.InvariantCulture) == curpBirth, null, true));
            }

            if (curpOk)
            {
                var curpSex = curp![10] == 'H' ? 'M' : curp[10] == 'M' ? 'F' : 'X';
                // ICAO usa M/F; se acepta también la letra de la CURP (H/M) por si el modelo la imprime así.
                checks.Add(new("mrz_sex", "Sexo del reverso igual al de la CURP", mrz.Sex == curpSex || mrz.Sex == curp[10], null, false));
            }

            if (!string.IsNullOrWhiteSpace(data.Cic))
            {
                checks.Add(new("mrz_cic", "El CIC capturado es el del reverso", mrz.DocumentNumber == data.Cic.Trim(), null, false));
            }

            var mrzName = $"{mrz.GivenNames} {mrz.Surnames}";
            checks.Add(new("mrz_name", "El nombre del reverso coincide con el del empleado", NameSimilarity(mrzName, employeeName) >= 0.75,
                $"Reverso: {mrzName}", true));
        }

        // Vigencia: la credencial es válida hasta el 31 de diciembre del año impreso.
        var validYear = data.ValidUntilYear ?? mrz?.ExpiryDate?.Year;
        var current = validYear is { } y && today <= new DateOnly(y, 12, 31);
        checks.Add(new("validity", "Credencial vigente", current, validYear is null ? "No se capturó la vigencia." : $"Vigente hasta {validYear}.", true));

        if (!string.IsNullOrWhiteSpace(data.FullName))
        {
            checks.Add(new("name", "El nombre de la credencial coincide con el del empleado", NameSimilarity(data.FullName, employeeName) >= 0.75,
                $"Credencial: {data.FullName.Trim()}", true));
        }

        checks.Add(new("duplicate", "La credencial no está registrada a otro empleado", !duplicated,
            duplicated ? "La misma CURP, clave de elector o CIC ya está en otro empleado de la empresa." : null, true));

        var status = duplicated || (validYear is not null && !current)
            ? IneStatus.Rejected
            : checks.Where(c => c.Critical).All(c => c.Passed) && mrz is not null ? IneStatus.Verified : IneStatus.NeedsReview;
        return (status, checks);
    }

    /// <summary>Proporción de palabras del nombre (sin acentos) que aparecen en el otro, tomando el más corto como base.</summary>
    public static double NameSimilarity(string a, string b)
    {
        var x = Tokens(a);
        var y = Tokens(b);
        if (x.Count == 0 || y.Count == 0)
        {
            return 0;
        }

        var (shorter, longer) = x.Count <= y.Count ? (x, y) : (y, x);
        return shorter.Count(longer.Contains) / (double)shorter.Count;
    }

    private static HashSet<string> Tokens(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder();
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.IsLetter(c) ? char.ToUpperInvariant(c) : ' ');
            }
        }

        return builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => t.Length > 1 && t is not ("DE" or "DEL" or "LA" or "LOS")).ToHashSet();
    }

    private static string? Upper(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant().Replace(" ", string.Empty, StringComparison.Ordinal);
}

/// <summary>Registro de una credencial para votar validada (una vigente por empleado; las anteriores se conservan).</summary>
public sealed class IneVerification : TenantEntity
{
    private IneVerification() => ChecksJson = "[]";

    public Guid EmployeeId { get; private set; }
    public string? FullName { get; private set; }
    public string? Curp { get; private set; }
    public string? ElectorKey { get; private set; }
    public string? Cic { get; private set; }
    public string? CitizenId { get; private set; }
    public int? ValidUntilYear { get; private set; }
    public bool MrzRead { get; private set; }
    public IneStatus Status { get; private set; }
    public string ChecksJson { get; private set; }
    public string Source { get; private set; } = "App";
    public Guid? FrontDocumentId { get; private set; }
    public Guid? BackDocumentId { get; private set; }
    public DateTimeOffset CapturedAtUtc { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }
    public string? ReviewNote { get; private set; }

    public static IneVerification Create(
        Guid tenantId, Guid employeeId, IneData data, IneStatus status, string checksJson, string source, Guid? front, Guid? back, DateTimeOffset nowUtc) => new()
        {
            TenantId = tenantId,
            EmployeeId = employeeId,
            FullName = Limit(data.FullName, 150),
            Curp = Limit(data.Curp?.Trim().ToUpperInvariant(), 18),
            ElectorKey = Limit(data.ElectorKey?.Trim().ToUpperInvariant().Replace(" ", string.Empty, StringComparison.Ordinal), 18),
            Cic = Limit(data.Cic?.Trim(), 13),
            CitizenId = Limit(data.CitizenId?.Trim(), 13),
            ValidUntilYear = data.ValidUntilYear,
            MrzRead = IneMrzParser.Parse(data.MrzLine1, data.MrzLine2, data.MrzLine3) is not null,
            Status = status,
            ChecksJson = checksJson,
            Source = source,
            FrontDocumentId = front,
            BackDocumentId = back,
            CapturedAtUtc = nowUtc,
        };

    /// <summary>Revisión manual de RH (por ejemplo, tras cotejar la credencial física).</summary>
    public Result Review(bool approve, string? note, Guid? userId, DateTimeOffset nowUtc)
    {
        if (!approve && string.IsNullOrWhiteSpace(note))
        {
            return new Error("ine.review_note_required", "Indica el motivo del rechazo.");
        }

        Status = approve ? IneStatus.Verified : IneStatus.Rejected;
        ReviewNote = Limit(note, 300);
        ReviewedByUserId = userId;
        ReviewedAtUtc = nowUtc;
        return Result.Success();
    }

    private static string? Limit(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Length > max ? value.Trim()[..max] : value.Trim();
}
