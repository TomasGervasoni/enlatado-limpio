using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ecommerce.Data.Migrations
{
    /// <inheritdoc />
    public partial class RlsTablasAuth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // FIX Bug B: TotpSecrets y RefreshTokens son datos de USUARIO (se buscan por UsuarioId / hash del token),
            // no datos de negocio de la sucursal. Con RLS activado, el rol ecommerce_app (NOSUPERUSER NOBYPASSRLS)
            // no puede leer/escribir estas tablas durante login/refresh/logout porque AÚN no se conoce la sucursal
            // (el claim sucursal_id viene en el JWT, que se genera DESPUÉS del login).
            //
            // Solución: quitar RLS de estas dos tablas. La seguridad se mantiene en capa aplicación:
            // - AuthOperations.FindUser usa IgnoreQueryFilters() + filtro por UsuarioId (PK) + Activo
            // - AuthOperations.Issue/Refresh/Logout buscan RefreshTokens por TokenHash (índice único) + Include(Usuario)
            // - TotpSecrets se accede por UsuarioId (índice único) via Include en Usuario
            // Nadie puede leer tokens/secrets ajenos porque SIEMPRE se filtra por usuario autenticado (claim sub/JWT).
            //
            // Tablas afectadas: "TotpSecrets", "RefreshTokens"
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    t text;
                BEGIN
                    FOREACH t IN ARRAY ARRAY['TotpSecrets', 'RefreshTokens']
                    LOOP
                        -- 1. Quitar política tenant_isolation si existe
                        EXECUTE format('DROP POLICY IF EXISTS tenant_isolation ON %I', t);
                        -- 2. Quitar FORCE ROW LEVEL SECURITY (vuelve a ENABLE solo)
                        EXECUTE format('ALTER TABLE %I NO FORCE ROW LEVEL SECURITY', t);
                        -- 3. Deshabilitar RLS completamente en estas tablas
                        EXECUTE format('ALTER TABLE %I DISABLE ROW LEVEL SECURITY', t);
                    END LOOP;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Revertir: volver a habilitar RLS, recrear política tenant_isolation y FORCE
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    t text;
                BEGIN
                    FOREACH t IN ARRAY ARRAY['TotpSecrets', 'RefreshTokens']
                    LOOP
                        -- 1. Habilitar RLS
                        EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
                        -- 2. Recrear política tenant_isolation (misma definición que migración AddCoreEntities)
                        EXECUTE format('CREATE POLICY tenant_isolation ON %I USING ("SucursalId" = NULLIF(current_setting(''app.current_sucursal'', true), '''')::integer) WITH CHECK ("SucursalId" = NULLIF(current_setting(''app.current_sucursal'', true), '''')::integer)', t);
                        -- 3. FORCE ROW LEVEL SECURITY
                        EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
                    END LOOP;
                END $$;
                """);
        }
    }
}
