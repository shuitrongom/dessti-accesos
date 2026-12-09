using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dessti.Accesos.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Row-Level Security de PostgreSQL: segunda barrera de aislamiento entre empresas, por debajo de los
    /// filtros de EF Core. Aunque una consulta olvide el filtro, la base de datos solo devuelve filas de la
    /// empresa fijada en la sesión (<c>app.tenant_id</c>), salvo en el alcance de plataforma/sistema
    /// (<c>app.bypass_rls = 'on'</c>), que el código abre de forma explícita.
    ///
    /// FORCE ROW LEVEL SECURITY es indispensable: la aplicación es dueña de las tablas y, sin FORCE,
    /// el dueño se salta las políticas. El rol de la aplicación no debe ser superusuario ni tener BYPASSRLS.
    ///
    /// Sin RLS a propósito: tablas de identidad (users, refresh_tokens, password_reset_tokens, roles...),
    /// porque el inicio de sesión busca por correo antes de conocer la empresa; y billing_changes, que solo
    /// usa la plataforma.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261107080000_TenantRowLevelSecurity")]
    public partial class TenantRowLevelSecurity : Migration
    {
        private const string Policy = "tenant_isolation";

        // Tabla y columna que identifica a la empresa.
        private static readonly (string Table, string Column)[] Tables =
        [
            ("tenants", "id"),
            ("employees", "tenant_id"),
            ("work_sites", "tenant_id"),
            ("access_events", "tenant_id"),
            ("attendance_policies", "tenant_id"),
            ("holidays", "tenant_id"),
            ("attendance_days", "tenant_id"),
            ("audit_entries", "tenant_id"),
        ];

        private static string Predicate(string column) =>
            $"current_setting('app.bypass_rls', true) = 'on' " +
            $"OR {column} = NULLIF(current_setting('app.tenant_id', true), '')::uuid";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (table, column) in Tables)
            {
                migrationBuilder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"ALTER TABLE {table} FORCE ROW LEVEL SECURITY;");
                migrationBuilder.Sql(
                    $"CREATE POLICY {Policy} ON {table} USING ({Predicate(column)}) WITH CHECK ({Predicate(column)});");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (table, _) in Tables)
            {
                migrationBuilder.Sql($"DROP POLICY IF EXISTS {Policy} ON {table};");
                migrationBuilder.Sql($"ALTER TABLE {table} NO FORCE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"ALTER TABLE {table} DISABLE ROW LEVEL SECURITY;");
            }
        }
    }
}
