using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Access;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Application.Tests;

public sealed class FaceSuiteTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);
    private const string OldAppAgent = "DesstiAccesosApp/1.0.0 (iOS 18.2; iPhone 15 Pro; id=abc123)";
    private const string NewAppAgent = "DesstiAccesosApp/1.1.0 (iOS 18.2; iPhone 15 Pro; id=abc123)";

    private readonly FakeStore _store = new();
    private readonly FakeFaces _faces = new();
    private readonly Tenant _tenant;
    private readonly Employee _employee;

    public FaceSuiteTests()
    {
        _tenant = Tenant.Create("Demo", "America/Mexico_City", Now.AddYears(-3)).Value;
        _store.Tenant = _tenant;
        var weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        var policy = AttendancePolicy.Create(
            _tenant.Id,
            "Oficina",
            Enum.GetValues<DayOfWeek>().Select(d => new PolicyDay(d, weekdays.Contains(d), new TimeOnly(9, 0), new TimeOnly(18, 0), 10, 60, 60))).Value;
        _store.Policies.Add(policy);
        _employee = Employee.Create(_tenant.Id, "E1", "Ana Pérez", "e1@demo.com", new DateOnly(2024, 1, 1), Now.AddYears(-3)).Value;
        _employee.AssignPolicy(policy.Id);
        _store.EmployeeList.Add(_employee);
    }

    private FakeUser User(string agent) => new()
    {
        TenantId = _tenant.Id,
        EmployeeId = _employee.Id,
        Roles = [Roles.Employee],
        UserAgent = agent,
    };

    private FaceHandlers Faces(FakeUser user, DateTimeOffset? now = null) =>
        new(_faces, _store, new FakeImages(), new TeamScope(_store, user), user, _store, new FakeClock(now ?? Now));

    private Task<Result<AccessRegisteredDto>> Register(string agent, Guid? selfieId, DateTimeOffset? now = null) =>
        Build.Register(_store, User(agent), new FakeClock(now ?? Now), faces: _faces).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.CheckIn, null, 19.4326, -99.1332, AccessSource.Mobile, 8, null, false, selfieId),
            CancellationToken.None);

    private static readonly byte[] Photo = [1, 2, 3, 4, 5];

    [Fact]
    public async Task Sin_consentimiento_no_se_enrola()
    {
        var result = await Faces(User(NewAppAgent)).EnrollAsync(Photo, consent: false, CancellationToken.None);

        Assert.Equal("face.consent_required", result.Error!.Code);
        Assert.Empty(_faces.Enrollments);
    }

    [Fact]
    public async Task Primer_estado_pide_enrolar_y_despues_queda_vigente_90_dias()
    {
        var handler = Faces(User(NewAppAgent));
        var first = await handler.StatusAsync(CancellationToken.None);
        Assert.True(first.Value.NeedsEnrollment);
        Assert.Equal("first", first.Value.Reason);

        var enrolled = await handler.EnrollAsync(Photo, consent: true, CancellationToken.None);

        Assert.True(enrolled.IsSuccess);
        Assert.False(enrolled.Value.NeedsEnrollment);
        Assert.Equal(Now.AddDays(90), enrolled.Value.ExpiresAtUtc);
    }

    [Fact]
    public async Task A_los_90_dias_la_selfie_de_referencia_vence_y_se_pide_de_nuevo()
    {
        await Faces(User(NewAppAgent)).EnrollAsync(Photo, true, CancellationToken.None);

        var later = await Faces(User(NewAppAgent), Now.AddDays(91)).StatusAsync(CancellationToken.None);

        Assert.True(later.Value.NeedsEnrollment);
        Assert.Equal("expired", later.Value.Reason);

        var renewed = await Faces(User(NewAppAgent), Now.AddDays(91)).EnrollAsync(Photo, true, CancellationToken.None);
        Assert.Equal(Now.AddDays(91 + 90), renewed.Value.ExpiresAtUtc);
        Assert.Single(_faces.Enrollments);
    }

    [Fact]
    public async Task No_se_sube_selfie_sin_enrolamiento_vigente()
    {
        var result = await Faces(User(NewAppAgent)).UploadSelfieAsync(Photo, null, CancellationToken.None);

        Assert.Equal("face.enrollment_required", result.Error!.Code);
    }

    [Fact]
    public async Task App_nueva_sin_selfie_se_rechaza_y_queda_el_intento()
    {
        await Faces(User(NewAppAgent)).EnrollAsync(Photo, true, CancellationToken.None);

        var result = await Register(NewAppAgent, selfieId: null);

        Assert.Equal("face.selfie_required", result.Error!.Code);
        Assert.Equal(AccessRejection.SelfieRequired, Assert.Single(_store.Attempts).Reason);
    }

    [Fact]
    public async Task App_nueva_sin_enrolamiento_se_rechaza()
    {
        var result = await Register(NewAppAgent, selfieId: Guid.NewGuid());

        Assert.Equal("face.enrollment_required", result.Error!.Code);
    }

    [Fact]
    public async Task Con_selfie_reciente_registra_y_la_deja_ligada_al_movimiento()
    {
        var handler = Faces(User(NewAppAgent));
        await handler.EnrollAsync(Photo, true, CancellationToken.None);
        var selfie = (await handler.UploadSelfieAsync(Photo, true, CancellationToken.None)).Value;

        var result = await Register(NewAppAgent, selfie.Id);

        Assert.True(result.IsSuccess);
        var saved = _faces.Selfies.Single();
        Assert.Equal(result.Value.Id, saved.AccessEventId);
        Assert.True(saved.LivenessPassed);
    }

    [Fact]
    public async Task Una_selfie_no_se_puede_reutilizar_en_otro_movimiento()
    {
        var handler = Faces(User(NewAppAgent));
        await handler.EnrollAsync(Photo, true, CancellationToken.None);
        var selfie = (await handler.UploadSelfieAsync(Photo, null, CancellationToken.None)).Value;
        await Register(NewAppAgent, selfie.Id);

        var again = await Build.Register(_store, User(NewAppAgent), new FakeClock(Now.AddMinutes(1)), faces: _faces).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.MealStart, null, 19.4326, -99.1332, AccessSource.Mobile, 8, null, false, selfie.Id),
            CancellationToken.None);

        Assert.Equal("face.selfie_required", again.Error!.Code);
    }

    [Fact]
    public async Task Una_selfie_vieja_ya_no_sirve()
    {
        var handler = Faces(User(NewAppAgent));
        await handler.EnrollAsync(Photo, true, CancellationToken.None);
        var selfie = (await handler.UploadSelfieAsync(Photo, null, CancellationToken.None)).Value;

        var result = await Register(NewAppAgent, selfie.Id, Now.AddMinutes(11));

        Assert.Equal("face.selfie_required", result.Error!.Code);
    }

    [Fact]
    public async Task App_anterior_a_la_1_1_0_sigue_registrando_sin_selfie()
    {
        var result = await Register(OldAppAgent, selfieId: null);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Un_rechazo_por_ubicacion_deja_la_selfie_ligada_al_intento()
    {
        var site = WorkSite.Create(_tenant.Id, "Matriz", 19.4326, -99.1332, 50, requireInside: true).Value;
        _store.Sites.Add(site);
        _employee.AssignWorkSite(site.Id);
        var handler = Faces(User(NewAppAgent));
        await handler.EnrollAsync(Photo, true, CancellationToken.None);
        var selfie = (await handler.UploadSelfieAsync(Photo, null, CancellationToken.None)).Value;

        var result = await Build.Register(_store, User(NewAppAgent), new FakeClock(Now), faces: _faces).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.CheckIn, null, 19.5, -99.2, AccessSource.Mobile, 8, null, false, selfie.Id),
            CancellationToken.None);

        Assert.Equal("access.outside_geofence", result.Error!.Code);
        Assert.Equal(Assert.Single(_store.Attempts).Id, _faces.Selfies.Single().AccessAttemptId);
    }

    [Fact]
    public async Task Solo_administradores_y_supervisores_revisan_selfies()
    {
        var handler = Faces(User(NewAppAgent));
        await handler.EnrollAsync(Photo, true, CancellationToken.None);
        var selfie = (await handler.UploadSelfieAsync(Photo, null, CancellationToken.None)).Value;

        var asEmployee = await handler.ReviewAsync(selfie.Id, FaceReview.Verified, CancellationToken.None);
        Assert.Equal("face.review_forbidden", asEmployee.Error!.Code);

        var admin = new FakeUser { TenantId = _tenant.Id, Roles = [Roles.Admin] };
        var asAdmin = await Faces(admin).ReviewAsync(selfie.Id, FaceReview.Suspicious, CancellationToken.None);
        Assert.True(asAdmin.IsSuccess);
        Assert.Equal(FaceReview.Suspicious, _faces.Selfies.Single().Review);
    }

    [Fact]
    public async Task La_retencion_borra_solo_las_selfies_de_mas_de_90_dias()
    {
        var handler = Faces(User(NewAppAgent));
        await handler.EnrollAsync(Photo, true, CancellationToken.None);
        await handler.UploadSelfieAsync(Photo, null, CancellationToken.None);
        var old = AccessSelfie.Create(_tenant.Id, _employee.Id, "image/jpeg", Photo, null, Now.AddDays(-91));
        _faces.Selfies.Add(old);

        var deleted = await new SelfieRetentionService(_faces, new FakeClock(Now)).PurgeExpiredAsync(CancellationToken.None);

        Assert.Equal(1, deleted);
        Assert.DoesNotContain(old, _faces.Selfies);
        Assert.Single(_faces.Selfies);
    }

    private sealed class FakeImages : IImageProcessor
    {
        public Result<ProcessedImage> NormalizeAvatar(byte[] original) => new ProcessedImage(original, "image/jpeg");
    }

    private sealed class FakeFaces : IFaceRepository
    {
        public List<FaceEnrollment> Enrollments { get; } = [];
        public List<AccessSelfie> Selfies { get; } = [];

        public Task<FaceEnrollment?> GetEnrollmentAsync(Guid employeeId, CancellationToken ct) =>
            Task.FromResult(Enrollments.FirstOrDefault(e => e.EmployeeId == employeeId));

        public void AddEnrollment(FaceEnrollment enrollment) => Enrollments.Add(enrollment);

        public Task<AccessSelfie?> GetSelfieAsync(Guid id, CancellationToken ct) => Task.FromResult(Selfies.FirstOrDefault(s => s.Id == id));

        public Task<AccessSelfie?> GetSelfieOfMovementAsync(Guid movementId, CancellationToken ct) =>
            Task.FromResult(Selfies.FirstOrDefault(s => s.AccessEventId == movementId || s.AccessAttemptId == movementId));

        public void AddSelfie(AccessSelfie selfie) => Selfies.Add(selfie);

        public Task<int> DeleteSelfiesOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken ct) =>
            Task.FromResult(Selfies.RemoveAll(s => s.TakenAtUtc < cutoffUtc));
    }
}
