using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Attendance;

public sealed class Holiday : TenantEntity
{
    private Holiday() => Name = string.Empty;

    public DateOnly Date { get; private set; }
    public string Name { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Result<Holiday> Create(Guid tenantId, DateOnly date, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return new Error("holiday.name_required", "El nombre del día festivo es obligatorio.");
        }

        return new Holiday { TenantId = tenantId, Date = date, Name = name.Trim() };
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
