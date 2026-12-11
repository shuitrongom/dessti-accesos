using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Hr;

namespace Dessti.Accesos.Application.Hr;

public sealed record HrPersonDto(Guid EmployeeId, string EmployeeNumber, string FullName, string? Department, string? JobTitle, DateOnly Date, int Years);

public sealed record HrCountDto(string Label, int Count);

public sealed record HrDocumentAlertDto(Guid DocumentId, Guid EmployeeId, string EmployeeName, DocumentType Type, DateOnly ExpiresOn, string Status);

/// <summary>Tablero de RH: plantilla, movimientos, rotación, antigüedad y pendientes del expediente.</summary>
public sealed record HrDashboardDto(
    int ActiveEmployees,
    int HiresThisMonth,
    int TerminationsThisMonth,
    int Terminations12Months,
    double TurnoverPercent12Months,
    double AverageSeniorityYears,
    int ProfilesIncomplete,
    int DocumentsExpired,
    int DocumentsExpiringSoon,
    int ContractsEndingSoon,
    int TrainingsExpiringSoon,
    int PendingOnboardingTasks,
    int PendingOffboardingTasks,
    IReadOnlyList<HrCountDto> ByDepartment,
    IReadOnlyList<HrCountDto> BySeniority,
    IReadOnlyList<HrCountDto> TerminationReasons,
    IReadOnlyList<HrPersonDto> UpcomingBirthdays,
    IReadOnlyList<HrPersonDto> UpcomingAnniversaries,
    IReadOnlyList<HrPersonDto> ContractsEnding,
    IReadOnlyList<HrDocumentAlertDto> DocumentAlerts);

public sealed record ProfileDto(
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
    string? Notes,
    DateOnly? BirthDate,
    int CompletenessPercent);

public sealed record DocumentDto(Guid Id, DocumentType Type, string FileName, string ContentType, int SizeBytes, DateOnly? ExpiresOn, string Status, string? Notes, DateTimeOffset UploadedAtUtc);

public sealed record MovementDto(Guid Id, MovementType Type, DateOnly EffectiveOn, string? FromValue, string? ToValue, TerminationReason? Reason, bool? Rehireable, string? Comment, DateTimeOffset RecordedAtUtc);

public sealed record ChecklistTaskDto(Guid Id, ChecklistKind Kind, string Title, int Order, bool Done, DateTimeOffset? DoneAtUtc);

public sealed record TrainingDto(Guid Id, string Course, string? Provider, string? Area, int Hours, DateOnly CompletedOn, DateOnly? ExpiresOn, bool HasDc3, string Status);

/// <summary>Expediente completo de un empleado.</summary>
public sealed record EmployeeFileDto(
    Guid EmployeeId,
    string EmployeeNumber,
    string FullName,
    string Email,
    string? Department,
    string? JobTitle,
    DateOnly HiredOn,
    DateOnly? TerminatedOn,
    bool IsActive,
    string? ManagerName,
    int SeniorityYears,
    ProfileDto Profile,
    IReadOnlyList<DocumentDto> Documents,
    IReadOnlyList<MovementDto> Movements,
    IReadOnlyList<ChecklistTaskDto> Checklist,
    IReadOnlyList<TrainingDto> Trainings);

public sealed record SaveProfileCommand(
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
    string? Notes,
    DateOnly? BirthDate);

/// <param name="Type">PositionChange, DepartmentChange o Note (la baja y el reingreso tienen su propia acción).</param>
public sealed record AddMovementCommand(MovementType Type, DateOnly EffectiveOn, string? NewValue, string? Comment);

public sealed record TerminateCommand(DateOnly Date, TerminationReason Reason, bool Rehireable, string? Comment);

public sealed record AddChecklistTaskCommand(ChecklistKind Kind, string Title);

public sealed record AddTrainingCommand(string Course, string? Provider, string? Area, int Hours, DateOnly CompletedOn, DateOnly? ExpiresOn, bool HasDc3);

public sealed record CommunicationDto(
    Guid Id,
    string Title,
    string Body,
    bool RequiresAcknowledgement,
    DateTimeOffset PublishedAtUtc,
    bool Archived,
    int Readers,
    int Audience,
    bool ReadByMe);

public sealed record CreateCommunicationCommand(string Title, string Body, bool RequiresAcknowledgement);

public sealed record DocumentFile(string FileName, string ContentType, byte[] Content);

/* ───────────── NOM-035 ───────────── */

public sealed record SurveyDto(Guid Id, Nom035Guide Guide, string Title, SurveyStatus Status, DateOnly StartsOn, DateOnly? EndsOn, int Responses, int Audience, bool AnsweredByMe);

public sealed record CreateSurveyCommand(Nom035Guide Guide, string? Title, DateOnly StartsOn, DateOnly? EndsOn);

public sealed record SurveyItemDto(int Number, string Text, string Section, string? Condition);

public sealed record SurveyFormDto(Guid Id, Nom035Guide Guide, string Title, IReadOnlyList<string> Scale, IReadOnlyList<SurveyItemDto> Items);

/// <param name="YesNo">Guía I: respuestas Sí/No en orden (6 si la Sección I es toda "No", o las 20).</param>
/// <param name="Options">Guías II y III: número de ítem → opción (0 = Siempre … 4 = Nunca).</param>
public sealed record SubmitSurveyCommand(IReadOnlyList<bool>? YesNo, IReadOnlyDictionary<int, int>? Options, bool ServesCustomers, bool IsSupervisor);

public sealed record LevelCountDto(Nom035Level Level, int Count);

public sealed record GroupResultDto(string Name, double AverageScore, Nom035Level Level);

/// <param name="ClinicalReferrals">Guía I: personas que requieren valoración clínica (numeral 5.5); vacío en II y III.</param>
public sealed record SurveyResultsDto(
    SurveyDto Survey,
    double ParticipationPercent,
    int RecommendedSample,
    double AverageFinalScore,
    Nom035Level AverageLevel,
    IReadOnlyList<LevelCountDto> Distribution,
    IReadOnlyList<GroupResultDto> Categories,
    IReadOnlyList<GroupResultDto> Domains,
    IReadOnlyList<HrPersonDto> ClinicalReferrals,
    string ActionRequired);

/* ───────────── INE ───────────── */

/// <param name="FrontBase64">Foto del frente (JPEG en base64).</param>
/// <param name="BackBase64">Foto del reverso (JPEG en base64).</param>
public sealed record SubmitIneCommand(
    string? FrontBase64,
    string? BackBase64,
    string? FullName,
    string? Curp,
    string? ElectorKey,
    string? Cic,
    string? CitizenId,
    int? ValidUntilYear,
    string? MrzLine1,
    string? MrzLine2,
    string? MrzLine3,
    bool Consent);

public sealed record IneCheckDto(string Code, string Label, bool Passed, string? Detail, bool Critical);

public sealed record IneVerificationDto(
    Guid Id,
    IneStatus Status,
    string? FullName,
    string? Curp,
    string? ElectorKey,
    string? Cic,
    int? ValidUntilYear,
    bool MrzRead,
    string Source,
    IReadOnlyList<IneCheckDto> Checks,
    Guid? FrontDocumentId,
    Guid? BackDocumentId,
    DateTimeOffset CapturedAtUtc,
    string? ReviewNote,
    DateTimeOffset? ReviewedAtUtc);

public sealed record ReviewIneCommand(bool Approve, string? Note);

public interface IHrService
{
    /// <summary>El empleado sube su INE desde la app (o RH la captura por él con <paramref name="employeeId"/>).</summary>
    Task<Result<IneVerificationDto>> SubmitIneAsync(Guid? employeeId, SubmitIneCommand command, CancellationToken ct);
    Task<Result<IneVerificationDto?>> CurrentIneAsync(Guid? employeeId, CancellationToken ct);
    Task<Result<IneVerificationDto>> ReviewIneAsync(Guid verificationId, ReviewIneCommand command, CancellationToken ct);

    Task<Result<IReadOnlyList<SurveyDto>>> SurveysAsync(CancellationToken ct);
    Task<Result<SurveyDto>> CreateSurveyAsync(CreateSurveyCommand command, CancellationToken ct);
    Task<Result> CloseSurveyAsync(Guid id, CancellationToken ct);
    Task<Result<SurveyResultsDto>> SurveyResultsAsync(Guid id, CancellationToken ct);
    Task<Result<SurveyFormDto>> SurveyFormAsync(Guid id, CancellationToken ct);
    Task<Result> SubmitSurveyAsync(Guid id, SubmitSurveyCommand command, CancellationToken ct);

    Task<Result<HrDashboardDto>> DashboardAsync(CancellationToken ct);
    Task<Result<EmployeeFileDto>> FileAsync(Guid employeeId, CancellationToken ct);

    /// <summary>Expediente del propio empleado (portal del empleado). Sin notas internas de RH.</summary>
    Task<Result<EmployeeFileDto>> MyFileAsync(CancellationToken ct);

    Task<Result<ProfileDto>> SaveProfileAsync(Guid employeeId, SaveProfileCommand command, CancellationToken ct);
    Task<Result<DocumentDto>> UploadDocumentAsync(Guid employeeId, DocumentType type, string fileName, string contentType, byte[] content, DateOnly? expiresOn, string? notes, CancellationToken ct);
    Task<Result<DocumentFile>> DownloadDocumentAsync(Guid documentId, CancellationToken ct);
    Task<Result> DeleteDocumentAsync(Guid documentId, CancellationToken ct);
    Task<Result<MovementDto>> AddMovementAsync(Guid employeeId, AddMovementCommand command, CancellationToken ct);
    Task<Result<MovementDto>> TerminateAsync(Guid employeeId, TerminateCommand command, CancellationToken ct);
    Task<Result<IReadOnlyList<ChecklistTaskDto>>> StartChecklistAsync(Guid employeeId, ChecklistKind kind, CancellationToken ct);
    Task<Result<ChecklistTaskDto>> AddChecklistTaskAsync(Guid employeeId, AddChecklistTaskCommand command, CancellationToken ct);
    Task<Result<ChecklistTaskDto>> SetTaskDoneAsync(Guid taskId, bool done, CancellationToken ct);
    Task<Result<TrainingDto>> AddTrainingAsync(Guid employeeId, AddTrainingCommand command, CancellationToken ct);
    Task<Result> DeleteTrainingAsync(Guid trainingId, CancellationToken ct);

    Task<Result<IReadOnlyList<CommunicationDto>>> CommunicationsAsync(CancellationToken ct);
    Task<Result<CommunicationDto>> CreateCommunicationAsync(CreateCommunicationCommand command, CancellationToken ct);
    Task<Result> ArchiveCommunicationAsync(Guid id, CancellationToken ct);
    Task<Result> AcknowledgeAsync(Guid id, CancellationToken ct);
}
