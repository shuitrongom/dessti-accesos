using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Access;

/// <summary>Resultado de la revisión de una selfie (manual hoy; automática cuando se active la comparación facial).</summary>
public enum FaceReview
{
    NotEvaluated = 0,

    /// <summary>Un responsable confirmó que es la persona.</summary>
    Verified = 1,

    /// <summary>El sistema o un revisor la marcó para que alguien la revise.</summary>
    NeedsReview = 2,

    /// <summary>Un responsable determinó que no corresponde a la persona.</summary>
    Suspicious = 3,
}

/// <summary>
/// Selfie de referencia del empleado (enrolamiento). Vale 90 días: al vencer, la app pide tomarla de nuevo.
/// Se guarda como imagen ya normalizada (cuadrada y sin metadatos), una fila por empleado.
/// </summary>
public sealed class FaceEnrollment : TenantEntity
{
    public const int ValidityDays = 90;
    public const int MaxBytes = 256 * 1024;

    /// <summary>Versión del aviso de datos biométricos que aceptó el empleado.</summary>
    public const string CurrentConsentVersion = "2026-12";

    private FaceEnrollment()
    {
        ContentType = string.Empty;
        Content = [];
        ConsentVersion = string.Empty;
    }

    public Guid EmployeeId { get; private set; }
    public string ContentType { get; private set; }
    public byte[] Content { get; private set; }
    public DateTimeOffset EnrolledAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset ConsentAtUtc { get; private set; }
    public string ConsentVersion { get; private set; }

    public static FaceEnrollment Create(Guid tenantId, Guid employeeId, string contentType, byte[] content, DateTimeOffset nowUtc) => new()
    {
        TenantId = tenantId,
        EmployeeId = employeeId,
        ContentType = contentType,
        Content = content,
        EnrolledAtUtc = nowUtc,
        ExpiresAtUtc = nowUtc.AddDays(ValidityDays),
        ConsentAtUtc = nowUtc,
        ConsentVersion = CurrentConsentVersion,
    };

    /// <summary>Nueva toma (por vencimiento o por decisión del empleado): reinicia los 90 días.</summary>
    public void Renew(string contentType, byte[] content, DateTimeOffset nowUtc)
    {
        ContentType = contentType;
        Content = content;
        EnrolledAtUtc = nowUtc;
        ExpiresAtUtc = nowUtc.AddDays(ValidityDays);
        ConsentAtUtc = nowUtc;
        ConsentVersion = CurrentConsentVersion;
    }

    public bool IsValidAt(DateTimeOffset nowUtc) => nowUtc < ExpiresAtUtc;
}

/// <summary>
/// Selfie tomada al registrar un movimiento desde la app. Primero se sube (queda "sin usar" unos minutos) y luego el
/// registro la consume: así queda ligada al movimiento (o al intento rechazado) y no se puede reutilizar.
/// Se elimina a los 90 días.
/// </summary>
public sealed class AccessSelfie : TenantEntity
{
    public const int MaxBytes = 256 * 1024;
    public const int RetentionDays = 90;

    /// <summary>Tiempo máximo entre tomar la selfie y registrar el movimiento.</summary>
    public static readonly TimeSpan UseWindow = TimeSpan.FromMinutes(10);

    private AccessSelfie()
    {
        ContentType = string.Empty;
        Content = [];
    }

    public Guid EmployeeId { get; private set; }
    public Guid? AccessEventId { get; private set; }
    public Guid? AccessAttemptId { get; private set; }
    public string ContentType { get; private set; }
    public byte[] Content { get; private set; }
    public DateTimeOffset TakenAtUtc { get; private set; }
    public FaceReview Review { get; private set; }

    /// <summary>Similitud con la selfie de referencia (0 a 1). La llena la comparación automática cuando esté activa.</summary>
    public double? MatchScore { get; private set; }

    /// <summary>Resultado de la prueba de vida (parpadeo o giro de cabeza), si la app la realizó.</summary>
    public bool? LivenessPassed { get; private set; }

    public Guid? ReviewedByUserId { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }

    public static AccessSelfie Create(Guid tenantId, Guid employeeId, string contentType, byte[] content, bool? livenessPassed, DateTimeOffset nowUtc) => new()
    {
        TenantId = tenantId,
        EmployeeId = employeeId,
        ContentType = contentType,
        Content = content,
        TakenAtUtc = nowUtc,
        LivenessPassed = livenessPassed,
        Review = FaceReview.NotEvaluated,
    };

    public bool IsAvailableFor(Guid employeeId, DateTimeOffset nowUtc) =>
        EmployeeId == employeeId
        && AccessEventId is null
        && AccessAttemptId is null
        && nowUtc - TakenAtUtc <= UseWindow
        && TakenAtUtc - nowUtc <= TimeSpan.FromMinutes(2);

    public void LinkToEvent(Guid accessEventId) => AccessEventId = accessEventId;

    public void LinkToAttempt(Guid attemptId) => AccessAttemptId = attemptId;

    public void SetReview(FaceReview review, Guid? reviewerUserId, DateTimeOffset nowUtc)
    {
        Review = review;
        ReviewedByUserId = reviewerUserId;
        ReviewedAtUtc = nowUtc;
    }

    /// <summary>Resultado de la comparación automática con la selfie de referencia.</summary>
    public void RecordMatch(double score, FaceReview review)
    {
        MatchScore = Math.Round(Math.Clamp(score, 0, 1), 4);
        Review = review;
    }
}
