using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ecommerce.Data.Migrations
{
    /// <inheritdoc />
    public partial class ForzarRls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // FORCE ROW LEVEL SECURITY para todas las tablas que tienen la política tenant_isolation
            // Sin FORCE, los dueños de las tablas (owners) y superusuarios BYPASSEAN RLS.
            // FORCE hace que RLS se aplique TAMBIÉN a los dueños de las tablas.
            // NOTA: Superusuarios y roles con BYPASSRLS SIEMPRE se saltean RLS (FORCE no los frena).
            // Por eso la app NUNCA debe conectarse con superusuario; usa rol ecommerce_app (NOSUPERUSER NOBYPASSRLS).
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    pol record;
                BEGIN
                    -- Recorremos pg_policies para encontrar todas las tablas con política 'tenant_isolation' en schema 'public'
                    FOR pol IN
                        SELECT schemaname, tablename
                        FROM pg_policies
                        WHERE policyname = 'tenant_isolation'
                          AND schemaname = 'public'
                    LOOP
                        EXECUTE format('ALTER TABLE %I.%I FORCE ROW LEVEL SECURITY', pol.schemaname, pol.tablename);
                    END LOOP;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Quitar FORCE ROW LEVEL SECURITY (vuelve a ENABLE solo, sin FORCE)
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    pol record;
                BEGIN
                    FOR pol IN
                        SELECT schemaname, tablename
                        FROM pg_policies
                        WHERE policyname = 'tenant_isolation'
                          AND schemaname = 'public'
                    LOOP
                        EXECUTE format('ALTER TABLE %I.%I NO FORCE ROW LEVEL SECURITY', pol.schemaname, pol.tablename);
                    END LOOP;
                END $$;
                """);
        }
    }
}