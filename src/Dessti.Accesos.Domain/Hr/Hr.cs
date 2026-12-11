using System.Text.RegularExpressions;
using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Hr;

public enum ContractType
{
    Indefinite = 1,
    FixedTerm = 2,
    Project = 3,
    Probation = 4,
    InitialTraining = 5,
    Seasonal = 6,
}

/// <summary>Expediente de Recursos Humanos de un empleado (datos personales, contacto de emergencia y contrato).</summary>
public sealed class EmployeeProfile : TenantEntity
{
    private EmployeeProfile()
    {
    }

    public Guid EmployeeId { get; private set; }
    public string? Curp { get; private set; }
    public string? Rfc { get; private set; }
    public string? Nss { get; private set; }
    public string? Gender { get; private set; }
    public string? MaritalStatus { get; private set; }
    public string? Phone { get; private set; }
    public string? PersonalEmail { get; private set; }
    public string? Address { get; private set; }
    public string? BloodType { get; private set; }
    public string? EmergencyName { get; private set; }
    public string? EmergencyPhone { get; private set; }
    public string? EmergencyRelation { get; private set; }
    public ContractType? Contract { get; private set; }
    public DateOnly? ContractEndsOn { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static EmployeeProfile Create(Guid tenantId, Guid employeeId, DateTimeOffset nowUtc) =>
        new() { TenantId = tenantId, EmployeeId = employeeId, UpdatedAtUtc = nowUtc };

    public Result Update(ProfileData data, DateTimeOffset nowUtc)
    {
        var curp = Clean(data.Curp)?.ToUpperInvariant();
        if (curp is not null && !MexicanIds.IsCurp(curp))
        {
            return new Error("hr.curp_invalid", "La CURP no tiene un formato válido (18 caracteres).");
        }

        var rfc = Clean(data.Rfc)?.ToUpperInvariant();
        if (rfc is not null && !MexicanIds.IsRfc(rfc))
        {
            return new Error("hr.rfc_invalid", "El RFC no tiene un formato válido.");
        }

        var nss = Clean(data.Nss);
        if (nss is not null && !MexicanIds.IsNss(nss))
        {
            return new Error("hr.nss_invalid", "El NSS debe tener 11 dígitos y un dígito verificador correcto.");
        }

        if (data.ContractEndsOn is not null && data.Contract is ContractType.Indefinite)
        {
            return new Error("hr.contract_end_indefinite", "Un contrato por tiempo indeterminado no tiene fecha de término.");
        }

        Curp = curp;
        Rfc = rfc;
        Nss = nss;
        Gender = Limit(data.Gender, 30);
        MaritalStatus = Limit(data.MaritalStatus, 30);
        Phone = Limit(data.Phone, 30);
        PersonalEmail = Limit(data.PersonalEmail, 200);
        Address = Limit(data.Address, 300);
        BloodType = Limit(data.BloodType, 5);
        EmergencyName = Limit(data.EmergencyName, 150);
        EmergencyPhone = Limit(data.EmergencyPhone, 30);
        EmergencyRelation = Limit(data.EmergencyRelation, 50);
        Contract = data.Contract;
        ContractEndsOn = data.ContractEndsOn;
        Notes = Limit(data.Notes, 1000);
        UpdatedAtUtc = nowUtc;
        return Result.Success();
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Limit(string? value, int max) => Clean(value) is { } v ? (v.Length > max ? v[..max] : v) : null;
}

public sealed record ProfileData(
    string? Curp,
    string? Rfc,
    string? Nss,
    string? Gender,
    string? MaritalStatus,
    string? Phone,
    string? PersonalEmail,
    string? Address,
    string? BloodType,
    string? EmergencyName,
    string? EmergencyPhone,
    string? EmergencyRelation,
    ContractType? Contract,
    DateOnly? ContractEndsOn,
    string? Notes);

/// <summary>Validación de formato de identificadores mexicanos (no consulta a ninguna autoridad).</summary>
public static partial class MexicanIds
{
    [GeneratedRegex("^[A-Z][AEIOUX][A-Z]{2}[0-9]{2}(0[1-9]|1[0-2])(0[1-9]|[12][0-9]|3[01])[HMX](AS|BC|BS|CC|CL|CM|CS|CH|DF|DG|GT|GR|HG|JC|MC|MN|MS|NT|NL|OC|PL|QT|QR|SP|SL|SR|TC|TS|TL|VZ|YN|ZS|NE)[B-DF-HJ-NP-TV-Z]{3}[A-Z0-9][0-9]$")]
    private static partial Regex CurpPattern();

    [GeneratedRegex("^[A-ZÑ&]{3,4}[0-9]{6}[A-Z0-9]{3}$")]
    private static partial Regex RfcPattern();

    private const string CurpAlphabet = "0123456789ABCDEFGHIJKLMNÑOPQRSTUVWXYZ";

    /// <summary>Formato oficial de la CURP más su dígito verificador (RENAPO).</summary>
    public static bool IsCurp(string value)
    {
        if (!CurpPattern().IsMatch(value))
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < 17; i++)
        {
            sum += CurpAlphabet.IndexOf(value[i], StringComparison.Ordinal) * (18 - i);
        }

        var digit = (10 - (sum % 10)) % 10;
        return value[17] - '0' == digit;
    }

    public static bool IsRfc(string value) => RfcPattern().IsMatch(value);

    /// <summary>NSS del IMSS: 11 dígitos con dígito verificador (algoritmo de Luhn sobre los 10 primeros).</summary>
    public static bool IsNss(string value)
    {
        if (value.Length != 11 || !value.All(char.IsAsciiDigit))
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < 10; i++)
        {
            var d = (value[i] - '0') * (i % 2 == 0 ? 1 : 2);
            sum += d > 9 ? d - 9 : d;
        }

        return (10 - (sum % 10)) % 10 == value[10] - '0';
    }
}

public enum DocumentType
{
    Ine = 1,
    ProofOfAddress = 2,
    BirthCertificate = 3,
    Curp = 4,
    TaxCertificate = 5,
    SocialSecurity = 6,
    StudiesCertificate = 7,
    Contract = 8,
    MedicalCertificate = 9,
    Other = 99,
}

/// <summary>Documento del expediente. El archivo se guarda en la base (aislado por empresa con RLS).</summary>
public sealed class EmployeeDocument : TenantEntity
{
    public const int MaxBytes = 5 * 1024 * 1024;

    private static readonly string[] AllowedTypes = ["application/pdf", "image/jpeg", "image/png", "image/webp"];

    private EmployeeDocument()
    {
        FileName = string.Empty;
        ContentType = string.Empty;
        Content = [];
    }

    public Guid EmployeeId { get; private set; }
    public DocumentType Type { get; private set; }
    public string FileName { get; private set; }
    public string ContentType { get; private set; }
    public byte[] Content { get; private set; }
    public int SizeBytes { get; private set; }
    public DateOnly? ExpiresOn { get; private set; }
    public string? Notes { get; private set; }
    public Guid? UploadedByUserId { get; private set; }
    public DateTimeOffset UploadedAtUtc { get; private set; }

    public static Result<EmployeeDocument> Create(
        Guid tenantId,
        Guid employeeId,
        DocumentType type,
        string fileName,
        string contentType,
        byte[] content,
        DateOnly? expiresOn,
        string? notes,
        Guid? uploadedBy,
        DateTimeOffset nowUtc)
    {
        if (!Enum.IsDefined(type))
        {
            return new Error("hr.document_type_invalid", "El tipo de documento no es válido.");
        }

        if (content.Length == 0)
        {
            return new Error("hr.document_empty", "El archivo está vacío.");
        }

        if (content.Length > MaxBytes)
        {
            return new Error("hr.document_too_large", "El archivo pesa más de 5 MB.");
        }

        if (!AllowedTypes.Contains(contentType) || !MatchesSignature(contentType, content))
        {
            return new Error("hr.document_format", "Solo se aceptan PDF, JPG, PNG o WEBP.");
        }

        var name = Path.GetFileName(fileName ?? string.Empty).Trim();
        return new EmployeeDocument
        {
            TenantId = tenantId,
            EmployeeId = employeeId,
            Type = type,
            FileName = string.IsNullOrEmpty(name) ? "documento" : (name.Length > 150 ? name[^150..] : name),
            ContentType = contentType,
            Content = content,
            SizeBytes = content.Length,
            ExpiresOn = expiresOn,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()[..Math.Min(notes.Trim().Length, 300)],
            UploadedByUserId = uploadedBy,
            UploadedAtUtc = nowUtc,
        };
    }

    /// <summary>El contenido debe corresponder al tipo declarado (firma de archivo), no solo a la extensión.</summary>
    private static bool MatchesSignature(string contentType, byte[] c) => contentType switch
    {
        "application/pdf" => c.Length > 4 && c[0] == 0x25 && c[1] == 0x50 && c[2] == 0x44 && c[3] == 0x46,
        "image/jpeg" => c.Length > 3 && c[0] == 0xFF && c[1] == 0xD8 && c[2] == 0xFF,
        "image/png" => c.Length > 8 && c[0] == 0x89 && c[1] == 0x50 && c[2] == 0x4E && c[3] == 0x47,
        "image/webp" => c.Length > 12 && c[0] == 0x52 && c[1] == 0x49 && c[2] == 0x46 && c[3] == 0x46 && c[8] == 0x57 && c[9] == 0x45,
        _ => false,
    };

    /// <summary>Vigencia: vencido, por vencer (30 días) o vigente.</summary>
    public string StatusOn(DateOnly today) =>
        ExpiresOn is not { } end ? "NoExpiry" : end < today ? "Expired" : end <= today.AddDays(30) ? "ExpiringSoon" : "Valid";
}

public enum MovementType
{
    Hire = 1,
    PositionChange = 2,
    DepartmentChange = 3,
    Termination = 4,
    Rehire = 5,
    Note = 9,
}

public enum TerminationReason
{
    Resignation = 1,
    JustifiedDismissal = 2,
    UnjustifiedDismissal = 3,
    ContractEnd = 4,
    MutualAgreement = 5,
    Retirement = 6,
    Death = 7,
    Abandonment = 8,
    Other = 99,
}

/// <summary>Historial laboral: alta, cambios de puesto o área, baja (con causa) y reingreso. Inmutable.</summary>
public sealed class EmployeeMovement : TenantEntity
{
    private EmployeeMovement()
    {
    }

    public Guid EmployeeId { get; private set; }
    public MovementType Type { get; private set; }
    public DateOnly EffectiveOn { get; private set; }
    public string? FromValue { get; private set; }
    public string? ToValue { get; private set; }
    public TerminationReason? Reason { get; private set; }
    public bool? Rehireable { get; private set; }
    public string? Comment { get; private set; }
    public Guid? RecordedByUserId { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }

    public static EmployeeMovement Create(
        Guid tenantId,
        Guid employeeId,
        MovementType type,
        DateOnly effectiveOn,
        string? from,
        string? to,
        TerminationReason? reason,
        bool? rehireable,
        string? comment,
        Guid? recordedBy,
        DateTimeOffset nowUtc) => new()
        {
            TenantId = tenantId,
            EmployeeId = employeeId,
            Type = type,
            EffectiveOn = effectiveOn,
            FromValue = Trim(from, 150),
            ToValue = Trim(to, 150),
            Reason = reason,
            Rehireable = rehireable,
            Comment = Trim(comment, 500),
            RecordedByUserId = recordedBy,
            RecordedAtUtc = nowUtc,
        };

    private static string? Trim(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim() is var v && v.Length > max ? v[..max] : value.Trim();
}

public enum ChecklistKind
{
    Onboarding = 1,
    Offboarding = 2,
}

/// <summary>Tarea de ingreso o de salida de un empleado (entregar equipo, alta en IMSS, finiquito…).</summary>
public sealed class ChecklistTask : TenantEntity
{
    private ChecklistTask() => Title = string.Empty;

    public Guid EmployeeId { get; private set; }
    public ChecklistKind Kind { get; private set; }
    public string Title { get; private set; }
    public int Order { get; private set; }
    public DateTimeOffset? DoneAtUtc { get; private set; }
    public Guid? DoneByUserId { get; private set; }

    public bool IsDone => DoneAtUtc is not null;

    public static ChecklistTask Create(Guid tenantId, Guid employeeId, ChecklistKind kind, string title, int order) =>
        new() { TenantId = tenantId, EmployeeId = employeeId, Kind = kind, Title = title.Trim().Length > 150 ? title.Trim()[..150] : title.Trim(), Order = order };

    public void Mark(bool done, Guid? userId, DateTimeOffset nowUtc)
    {
        DoneAtUtc = done ? nowUtc : null;
        DoneByUserId = done ? userId : null;
    }

    public static readonly string[] OnboardingTemplate =
    [
        "Firma de contrato individual de trabajo",
        "Alta en el IMSS (aviso de afiliación)",
        "Expediente: INE, CURP, RFC, NSS, comprobante de domicilio y acta",
        "Entrega del reglamento interior y aviso de privacidad",
        "Alta en la app de asistencia y enrolamiento facial",
        "Asignación de política, sede y jefe directo",
        "Entrega de equipo, uniforme y credencial",
        "Inducción al puesto y capacitación inicial",
    ];

    public static readonly string[] OffboardingTemplate =
    [
        "Carta de renuncia o acta de terminación firmada",
        "Cálculo y firma de finiquito o liquidación",
        "Baja en el IMSS (aviso de baja)",
        "Devolución de equipo, uniforme y credencial",
        "Revocar accesos a sistemas y a la app",
        "Entrega de constancia laboral",
        "Entrevista de salida",
    ];
}

/// <summary>Capacitación recibida (para la constancia DC-3 de la STPS y el control de vigencias).</summary>
public sealed class TrainingRecord : TenantEntity
{
    private TrainingRecord()
    {
        Course = string.Empty;
    }

    public Guid EmployeeId { get; private set; }
    public string Course { get; private set; }
    public string? Provider { get; private set; }
    public string? Area { get; private set; }
    public int Hours { get; private set; }
    public DateOnly CompletedOn { get; private set; }
    public DateOnly? ExpiresOn { get; private set; }
    public bool HasDc3 { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }

    public static Result<TrainingRecord> Create(
        Guid tenantId,
        Guid employeeId,
        string course,
        string? provider,
        string? area,
        int hours,
        DateOnly completedOn,
        DateOnly? expiresOn,
        bool hasDc3,
        DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(course))
        {
            return new Error("hr.training_course_required", "El nombre del curso es obligatorio.");
        }

        if (hours is < 1 or > 2000)
        {
            return new Error("hr.training_hours_invalid", "La duración debe estar entre 1 y 2,000 horas.");
        }

        if (expiresOn is { } end && end < completedOn)
        {
            return new Error("hr.training_dates_invalid", "La vigencia no puede terminar antes de la fecha del curso.");
        }

        return new TrainingRecord
        {
            TenantId = tenantId,
            EmployeeId = employeeId,
            Course = course.Trim().Length > 200 ? course.Trim()[..200] : course.Trim(),
            Provider = string.IsNullOrWhiteSpace(provider) ? null : provider.Trim(),
            Area = string.IsNullOrWhiteSpace(area) ? null : area.Trim(),
            Hours = hours,
            CompletedOn = completedOn,
            ExpiresOn = expiresOn,
            HasDc3 = hasDc3,
            RecordedAtUtc = nowUtc,
        };
    }
}

/// <summary>Comunicado interno de RH con confirmación de lectura.</summary>
public sealed class HrCommunication : TenantEntity
{
    private HrCommunication()
    {
        Title = string.Empty;
        Body = string.Empty;
    }

    public string Title { get; private set; }
    public string Body { get; private set; }
    public bool RequiresAcknowledgement { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTimeOffset PublishedAtUtc { get; private set; }
    public DateTimeOffset? ArchivedAtUtc { get; private set; }

    public static Result<HrCommunication> Create(Guid tenantId, string title, string body, bool requiresAck, Guid? userId, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 150)
        {
            return new Error("hr.communication_title", "El título es obligatorio (máximo 150 caracteres).");
        }

        if (string.IsNullOrWhiteSpace(body) || body.Trim().Length > 5000)
        {
            return new Error("hr.communication_body", "El mensaje es obligatorio (máximo 5,000 caracteres).");
        }

        return new HrCommunication
        {
            TenantId = tenantId,
            Title = title.Trim(),
            Body = body.Trim(),
            RequiresAcknowledgement = requiresAck,
            CreatedByUserId = userId,
            PublishedAtUtc = nowUtc,
        };
    }

    public void Archive(DateTimeOffset nowUtc) => ArchivedAtUtc ??= nowUtc;
}

public sealed class CommunicationRead : TenantEntity
{
    private CommunicationRead()
    {
    }

    public Guid CommunicationId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public DateTimeOffset ReadAtUtc { get; private set; }

    public static CommunicationRead Create(Guid tenantId, Guid communicationId, Guid employeeId, DateTimeOffset nowUtc) =>
        new() { TenantId = tenantId, CommunicationId = communicationId, EmployeeId = employeeId, ReadAtUtc = nowUtc };
}
