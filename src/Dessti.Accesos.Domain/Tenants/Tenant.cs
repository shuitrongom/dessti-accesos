using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Tenants;

/// <summary>Empresa cliente. Todos los datos de negocio cuelgan de un tenant.</summary>
public sealed class Tenant : Entity
{
    public const decimal MaxBillingAmount = 10_000_000m;
    public const int MaxReasonLength = 300;

    private Tenant()
    {
        Name = string.Empty;
        TimeZoneId = string.Empty;
    }

    public string Name { get; private set; }

    /// <summary>Identificador de zona horaria (por ejemplo America/Mexico_City). Define el "día laboral" local.</summary>
    public string TimeZoneId { get; private set; }

    /// <summary>Periodicidad de cobro vigente.</summary>
    public BillingCycle BillingCycle { get; private set; } = BillingCycle.Monthly;

    /// <summary>Monto que se cobra en cada periodo (o una sola vez, si es de por vida).</summary>
    public decimal BillingAmount { get; private set; }

    /// <summary>Fecha desde la que rige el esquema vigente; los cobros se calculan a partir de ella.</summary>
    public DateOnly BillingStartDate { get; private set; }

    /// <summary>Equivalente mensual del esquema vigente (cero para el pago único).</summary>
    public decimal MonthlyEquivalent => BillingCycles.MonthlyEquivalent(BillingCycle, BillingAmount);

    /// <summary>Colores de la empresa. Arrancan con los de Dess-Ti (azul de su logo) hasta que la empresa elige los suyos.</summary>
    public string PrimaryColor { get; private set; } = "#1E3A8A";
    public string AccentColor { get; private set; } = "#60A5FA";
    /// <summary>Momento en que se subió el logo vigente; null si la empresa no tiene logo.</summary>
    public DateTimeOffset? LogoUpdatedAtUtc { get; private set; }

    public bool HasLogo => LogoUpdatedAtUtc is not null;

    public const int MaxEmployeeLimit = 100_000;

    /// <summary>Empleados activos que permite el plan contratado; null = sin límite.</summary>
    public int? EmployeeLimit { get; private set; }

    public Result SetEmployeeLimit(int? limit)
    {
        if (limit is < 1 or > MaxEmployeeLimit)
        {
            return new Error("tenant.employee_limit_invalid", $"El límite debe estar entre 1 y {MaxEmployeeLimit:N0} empleados, o quedar sin límite.");
        }

        EmployeeLimit = limit;
        return Result.Success();
    }

    /// <summary>
    /// Verifica que el plan admita <paramref name="adding"/> empleados activos más. Bajar el límite por debajo
    /// de los activos no da de baja a nadie: solo impide sumar más.
    /// </summary>
    public Result CanAddEmployees(int currentActive, int adding)
    {
        if (EmployeeLimit is not { } limit || currentActive + adding <= limit)
        {
            return Result.Success();
        }

        var available = Math.Max(0, limit - currentActive);
        return Error.Conflict(
            "tenant.employee_limit_reached",
            available == 0
                ? $"Tu plan permite {limit} empleados activos y ya los tienes todos. Pide a Dess-Ti ampliar tu plan o da de baja a alguien."
                : $"Tu plan permite {limit} empleados activos: solo puedes sumar {available} más. Pide a Dess-Ti ampliar tu plan.");
    }

    /// <summary>Días de tolerancia después del vencimiento, para dar tiempo a validar el pago.</summary>
    public const int SubscriptionGraceDays = 3;

    /// <summary>Último día en que la suscripción está vigente; null = sin vencimiento.</summary>
    public DateOnly? SubscriptionEndsOn { get; private set; }

    public SubscriptionState SubscriptionStateOn(DateOnly today)
    {
        if (SubscriptionEndsOn is not { } ends)
        {
            return SubscriptionState.Unlimited;
        }

        if (today <= ends)
        {
            return SubscriptionState.Active;
        }

        return today <= ends.AddDays(SubscriptionGraceDays) ? SubscriptionState.Grace : SubscriptionState.Expired;
    }

    /// <summary>Fecha de hoy en la zona horaria de la empresa (la vigencia se cuenta por días locales).</summary>
    public DateOnly LocalToday(DateTimeOffset nowUtc)
    {
        try
        {
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(nowUtc, TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId)).DateTime);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return DateOnly.FromDateTime(nowUtc.UtcDateTime);
        }
    }

    /// <summary>Días que faltan para el vencimiento (negativo si ya venció); null si no tiene vencimiento.</summary>
    public int? SubscriptionDaysLeft(DateOnly today) =>
        SubscriptionEndsOn is { } ends ? ends.DayNumber - today.DayNumber : null;

    /// <summary>Fija la fecha de vencimiento (null quita el vencimiento).</summary>
    public Result SetSubscription(DateOnly? endsOn, DateOnly today)
    {
        if (endsOn is { } date && (date < today.AddYears(-1) || date > today.AddYears(10)))
        {
            return new Error("tenant.subscription_date_invalid", "La fecha de vencimiento debe estar entre hace un año y diez años en el futuro.");
        }

        SubscriptionEndsOn = endsOn;
        return Result.Success();
    }

    /// <summary>
    /// Renueva la suscripción por <paramref name="months"/> meses. Si aún está vigente suma a la fecha de vencimiento
    /// (no se pierden días pagados); si ya venció, cuenta desde hoy.
    /// </summary>
    public Result ExtendSubscription(int months, DateOnly today)
    {
        if (months is < 1 or > 60)
        {
            return new Error("tenant.subscription_months_invalid", "La renovación debe ser de 1 a 60 meses.");
        }

        var from = SubscriptionEndsOn is { } ends && ends >= today ? ends : today.AddDays(-1);
        SubscriptionEndsOn = from.AddMonths(months);
        return Result.Success();
    }

    public const int MaxLegalNameLength = 200;

    /// <summary>
    /// Grupo de empresas: cuenta comercial que paga y agrupa varias empresas aisladas. No tiene empleados propios;
    /// su administrador entra a cada empresa del grupo y ve tableros consolidados.
    /// </summary>
    public bool IsGroup { get; private set; }

    /// <summary>Grupo al que pertenece esta empresa (null = empresa independiente o el propio grupo).</summary>
    public Guid? ParentTenantId { get; private set; }

    /// <summary>Razón social de la empresa.</summary>
    public string? LegalName { get; private set; }

    /// <summary>RFC de la empresa (persona moral 12 caracteres, física 13).</summary>
    public string? Rfc { get; private set; }

    /// <summary>Convierte una empresa recién creada en grupo (solo al darla de alta).</summary>
    public void MarkAsGroup() => IsGroup = true;

    public const int MaxCompaniesLimit = 10_000;

    /// <summary>Grupo: cuántas empresas puede dar de alta su administrador; null = sin límite.</summary>
    public int? MaxCompanies { get; private set; }

    public Result SetMaxCompanies(int? limit)
    {
        if (limit is < 1 or > MaxCompaniesLimit)
        {
            return new Error("tenant.max_companies_invalid", $"El límite de empresas debe estar entre 1 y {MaxCompaniesLimit:N0}, o quedar sin límite.");
        }

        MaxCompanies = limit;
        return Result.Success();
    }

    /// <summary>Verifica que el grupo admita una empresa más (las suspendidas también cuentan: siguen dadas de alta).</summary>
    public Result CanAddCompany(int currentCompanies) =>
        MaxCompanies is { } limit && currentCompanies >= limit
            ? Error.Conflict("group.company_limit_reached", $"Tu grupo permite {limit} empresas y ya las tienes todas. Pide a Dess-TI ampliar el límite.")
            : Result.Success();

    /// <summary>
    /// Importe de un cobro. En un grupo, el monto del esquema es el precio por empresa y se multiplica por las empresas
    /// cobrables en esa fecha; en una empresa independiente es el monto tal cual.
    /// </summary>
    public decimal ChargeAmount(decimal schemeAmount, int billableCompanies) => IsGroup ? schemeAmount * billableCompanies : schemeAmount;

    /// <summary>
    /// Empresa dentro de un grupo. Su cobro es cero: paga el grupo, y la suscripción y suspensión del grupo la alcanzan.
    /// </summary>
    public static Result<Tenant> CreateCompany(Tenant group, string name, string timeZoneId, string? legalName, string? rfc, DateTimeOffset nowUtc)
    {
        if (!group.IsGroup)
        {
            return new Error("tenant.not_group", "La cuenta no es un grupo de empresas.");
        }

        var created = Create(name, timeZoneId, nowUtc, BillingCycle.Lifetime, 0);
        if (created.IsFailure)
        {
            return created;
        }

        var company = created.Value;
        company.ParentTenantId = group.Id;
        var fiscal = company.SetFiscalData(legalName, rfc);
        return fiscal.IsFailure ? fiscal.Error! : company;
    }

    /// <summary>Razón social y RFC (opcionales). El RFC se valida por formato: 3-4 letras, fecha AAMMDD y homoclave.</summary>
    public Result SetFiscalData(string? legalName, string? rfc)
    {
        var name = string.IsNullOrWhiteSpace(legalName) ? null : legalName.Trim();
        if (name is { Length: > MaxLegalNameLength })
        {
            return new Error("tenant.legal_name_too_long", $"La razón social admite como máximo {MaxLegalNameLength} caracteres.");
        }

        var code = string.IsNullOrWhiteSpace(rfc) ? null : rfc.Trim().ToUpperInvariant();
        if (code is not null && !System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-ZÑ&]{3,4}[0-9]{6}[A-Z0-9]{3}$"))
        {
            return new Error("tenant.rfc_invalid", "El RFC no tiene un formato válido (por ejemplo ABC010203XY1).");
        }

        LegalName = name;
        Rfc = code;
        return Result.Success();
    }

    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? SuspendedAtUtc { get; private set; }

    public static Result<Tenant> Create(
        string name,
        string timeZoneId,
        DateTimeOffset nowUtc,
        BillingCycle billingCycle = BillingCycle.Monthly,
        decimal billingAmount = 0,
        DateOnly? billingStartDate = null)
    {
        if (CheckName(name) is { } nameError)
        {
            return nameError;
        }

        if (CheckBilling(billingCycle, billingAmount) is { } billingError)
        {
            return billingError;
        }

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return new Error("tenant.timezone_invalid", "La zona horaria no es válida.");
        }

        return new Tenant
        {
            Name = name.Trim(),
            TimeZoneId = timeZoneId,
            BillingCycle = billingCycle,
            BillingAmount = billingAmount,
            BillingStartDate = billingStartDate ?? DateOnly.FromDateTime(nowUtc.UtcDateTime),
            CreatedAtUtc = nowUtc,
        };
    }

    /// <summary>Primer registro del historial de cobro, al dar de alta la empresa.</summary>
    public BillingChange RecordInitialBilling(Guid? changedByUserId, DateTimeOffset nowUtc) =>
        BillingChange.Create(Id, null, null, BillingCycle, BillingAmount, BillingStartDate, "Alta de la empresa", changedByUserId, nowUtc);

    /// <summary>
    /// Cambia el esquema de cobro. El nuevo esquema rige desde <paramref name="effectiveFrom"/>,
    /// que pasa a ser la base para calcular los siguientes cobros. Devuelve el registro para el historial.
    /// </summary>
    public Result<BillingChange> ChangeBilling(
        BillingCycle cycle,
        decimal amount,
        DateOnly effectiveFrom,
        string? reason,
        Guid? changedByUserId,
        DateTimeOffset nowUtc)
    {
        if (CheckBilling(cycle, amount) is { } billingError)
        {
            return billingError;
        }

        var today = DateOnly.FromDateTime(nowUtc.UtcDateTime);
        if (effectiveFrom < DateOnly.FromDateTime(CreatedAtUtc.UtcDateTime) || effectiveFrom > today.AddYears(1))
        {
            return new Error("tenant.billing_date_invalid", "La fecha de inicio debe estar entre el alta de la empresa y un año en el futuro.");
        }

        if (reason is { Length: > MaxReasonLength })
        {
            return new Error("tenant.billing_reason_too_long", $"El motivo admite como máximo {MaxReasonLength} caracteres.");
        }

        if (cycle == BillingCycle && amount == BillingAmount && effectiveFrom == BillingStartDate)
        {
            return Error.Conflict("tenant.billing_unchanged", "El esquema de cobro no tiene cambios.");
        }

        var change = BillingChange.Create(Id, BillingCycle, BillingAmount, cycle, amount, effectiveFrom, reason, changedByUserId, nowUtc);
        BillingCycle = cycle;
        BillingAmount = amount;
        BillingStartDate = effectiveFrom;
        return change;
    }

    /// <summary>Próximo cobro en o después de la fecha dada; null si no habrá más cobros.</summary>
    public DateOnly? NextChargeDate(DateOnly from) => BillingCycles.NextCharge(BillingCycle, BillingStartDate, from);

    public Result Rename(string name)
    {
        if (CheckName(name) is { } nameError)
        {
            return nameError;
        }

        Name = name.Trim();
        return Result.Success();
    }

    /// <summary>Suspende la empresa: sus usuarios dejan de poder iniciar sesión.</summary>
    public void Suspend(DateTimeOffset nowUtc)
    {
        if (!IsActive)
        {
            return;
        }

        IsActive = false;
        SuspendedAtUtc = nowUtc;
    }

    public void Activate()
    {
        IsActive = true;
        SuspendedAtUtc = null;
    }

    /// <summary>
    /// Cambia los colores de la empresa. El principal debe permitir leer texto blanco encima y el de acento
    /// debe distinguirse sobre el principal; así ninguna combinación deja la interfaz ilegible.
    /// </summary>
    public Result UpdateBranding(string primaryColor, string accentColor)
    {
        if (!BrandColors.IsHex(primaryColor) || !BrandColors.IsHex(accentColor))
        {
            return new Error("tenant.color_invalid", "Los colores deben tener formato #RRGGBB.");
        }

        if (BrandColors.Contrast(primaryColor, "#FFFFFF") < BrandColors.MinTextContrast)
        {
            return new Error(
                "tenant.primary_low_contrast",
                "El color principal es muy claro: el texto blanco no se leería bien encima. Elige un tono más oscuro.");
        }

        if (BrandColors.Contrast(accentColor, primaryColor) < BrandColors.MinGraphicContrast)
        {
            return new Error(
                "tenant.accent_low_contrast",
                "El color de acento se confunde con el principal. Elige un tono más brillante o con más contraste.");
        }

        PrimaryColor = BrandColors.Normalize(primaryColor);
        AccentColor = BrandColors.Normalize(accentColor);
        return Result.Success();
    }

    public const int MaxEmailTextLength = 1000;

    /// <summary>Mensaje propio de la empresa en el correo de bienvenida (null = texto estándar).</summary>
    public string? WelcomeEmailText { get; private set; }

    /// <summary>Mensaje propio cuando un administrador restablece o reactiva el acceso con contraseña temporal.</summary>
    public string? PasswordEmailText { get; private set; }

    /// <summary>Mensaje propio cuando se da de baja el acceso de un empleado.</summary>
    public string? AccessSuspendedEmailText { get; private set; }

    /// <summary>
    /// Personaliza los textos de los correos. Son texto plano (se escapan al armar el HTML) para que nadie
    /// pueda inyectar enlaces o código en correos que salen a nombre de la empresa.
    /// </summary>
    public Result UpdateEmailTexts(string? welcome, string? password, string? suspended)
    {
        foreach (var text in new[] { welcome, password, suspended })
        {
            if (text is { Length: > MaxEmailTextLength })
            {
                return new Error("tenant.email_text_too_long", $"Cada mensaje admite como máximo {MaxEmailTextLength} caracteres.");
            }
        }

        WelcomeEmailText = Clean(welcome);
        PasswordEmailText = Clean(password);
        AccessSuspendedEmailText = Clean(suspended);
        return Result.Success();

        static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    public const int MinGpsAccuracyLimit = 20;
    public const int MaxGpsAccuracyLimit = 2000;

    /// <summary>
    /// Precisión mínima del GPS para registrar en zonas estrictas (metros). Una lectura de ±2 km podría "caer"
    /// dentro de la geocerca por casualidad; por encima de este límite el intento se rechaza.
    /// </summary>
    public int MaxGpsAccuracyMeters { get; private set; } = 150;

    /// <summary>Solo se aceptan registros desde equipos autorizados (el primero de cada empleado queda vinculado).</summary>
    public bool RequireApprovedDevices { get; private set; }

    /// <summary>Recordatorio por correo a quien no registró su entrada a tiempo.</summary>
    public bool SendCheckInReminders { get; private set; } = true;

    /// <summary>Resumen semanal por correo para administradores y supervisores.</summary>
    public bool SendWeeklySummary { get; private set; } = true;

    public Result UpdateSecuritySettings(int maxGpsAccuracyMeters, bool requireApprovedDevices, bool sendCheckInReminders, bool sendWeeklySummary)
    {
        if (maxGpsAccuracyMeters is < MinGpsAccuracyLimit or > MaxGpsAccuracyLimit)
        {
            return new Error("tenant.gps_accuracy_invalid", $"La precisión mínima debe estar entre {MinGpsAccuracyLimit} y {MaxGpsAccuracyLimit} metros.");
        }

        MaxGpsAccuracyMeters = maxGpsAccuracyMeters;
        RequireApprovedDevices = requireApprovedDevices;
        SendCheckInReminders = sendCheckInReminders;
        SendWeeklySummary = sendWeeklySummary;
        return Result.Success();
    }

    /// <summary>Registra que el logo cambió; la fecha sirve para invalidar la caché del navegador.</summary>
    public void MarkLogoUpdated(DateTimeOffset nowUtc) => LogoUpdatedAtUtc = nowUtc;

    public void ClearLogo() => LogoUpdatedAtUtc = null;

    private static Error? CheckName(string name) =>
        string.IsNullOrWhiteSpace(name) ? new Error("tenant.name_required", "El nombre de la empresa es obligatorio.") : null;

    private static Error? CheckBilling(BillingCycle cycle, decimal amount)
    {
        if (!BillingCycles.IsDefined(cycle))
        {
            return new Error("tenant.billing_cycle_invalid", "La periodicidad de cobro no es válida.");
        }

        if (amount < 0 || amount > MaxBillingAmount)
        {
            return new Error("tenant.billing_amount_invalid", $"El monto debe estar entre 0 y {MaxBillingAmount:N0}.");
        }

        return decimal.Round(amount, 2) != amount
            ? new Error("tenant.billing_amount_invalid", "El monto admite como máximo dos decimales.")
            : null;
    }
}
