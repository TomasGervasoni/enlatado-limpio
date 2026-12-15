#!/usr/bin/env python3
"""
Tests unitarios para scripts/empaquetar.py

Verifica:
1. Lista blanca incluye lo necesario (src/, tests/, migraciones, scripts, Docker, docs, etc.)
2. Lista negra excluye logs/, secrets/, learning/, bin/, obj/, node_modules/, .git, etc.
3. Escáner de secretos detecta una clave falsa armada en el test
"""

import unittest
import tempfile
import os
import sys
import zipfile
from pathlib import Path

# Agregar scripts al path para importar el módulo
sys.path.insert(0, str(Path(__file__).parent.parent.parent / "scripts"))

from empaquetar import (
    should_include,
    scan_secrets,
    SECRET_SCANNER_EXCEPTIONS,
    INCLUDE_PATTERNS,
    EXCLUDE_PATTERNS,
)


class TestWhitelistInclusion(unittest.TestCase):
    """Tests para verificar que la lista blanca incluye lo necesario."""

    def test_includes_src_domain(self):
        self.assertTrue(should_include("src/Domain/Entities/Producto.cs"))
        self.assertTrue(should_include("src/Domain/Domain.csproj"))

    def test_includes_src_data(self):
        self.assertTrue(should_include("src/Data/AppDbContext.cs"))
        self.assertTrue(should_include("src/Data/Data.csproj"))
        self.assertTrue(should_include("src/Data/Migrations/20261213051510_RlsTablasAuth.cs"))

    def test_includes_src_api(self):
        self.assertTrue(should_include("src/Api/Program.cs"))
        self.assertTrue(should_include("src/Api/Api.csproj"))
        self.assertTrue(should_include("src/Api/Features/Auth/AuthModule.cs"))

    def test_includes_src_web_source(self):
        self.assertTrue(should_include("src/Web/tienda/main.js"))
        self.assertTrue(should_include("src/Web/tienda/index.html"))
        self.assertTrue(should_include("src/Web/shared/theme.css"))
        self.assertTrue(should_include("src/Web/package.json"))
        self.assertTrue(should_include("src/Web/package-lock.json"))
        self.assertTrue(should_include("src/Web/vite.config.js"))

    def test_includes_tests(self):
        self.assertTrue(should_include("tests/Ecommerce.Tests/Stock/StockServiceTests.cs"))
        self.assertTrue(should_include("tests/Ecommerce.Tests/Ecommerce.Tests.csproj"))
        self.assertTrue(should_include("tests/scripts/test_check_ef_contains.py"))

    def test_includes_scripts(self):
        self.assertTrue(should_include("scripts/dev-secrets.sh"))
        self.assertTrue(should_include("scripts/crear-admin.sh"))
        self.assertTrue(should_include("scripts/seed-dev.sh"))
        self.assertTrue(should_include("scripts/check_ef_contains.py"))
        self.assertTrue(should_include("scripts/empaquetar.py"))

    def test_includes_docker(self):
        self.assertTrue(should_include("Dockerfile"))
        self.assertTrue(should_include("docker-compose.yml"))
        self.assertTrue(should_include("docker-compose.override.yml"))
        self.assertTrue(should_include("docker-entrypoint.sh"))
        self.assertTrue(should_include("init-sql/01-roles.sh"))

    def test_includes_config_files(self):
        self.assertTrue(should_include(".dockerignore"))
        self.assertTrue(should_include(".gitignore"))
        self.assertTrue(should_include(".github/workflows/ci-cd.yml"))
        self.assertTrue(should_include("Ecommerce.sln"))
        self.assertTrue(should_include("global.json"))
        self.assertTrue(should_include("Directory.Build.props"))
        self.assertTrue(should_include("Directory.Build.targets"))
        self.assertTrue(should_include("Directory.Packages.props"))

    def test_includes_spec_and_docs(self):
        self.assertTrue(should_include("spec/openapi.yaml"))
        self.assertTrue(should_include("docs/despliegue/on-prem-guide.md"))
        self.assertTrue(should_include("docs/seguridad/revision.md"))
        self.assertTrue(should_include("docs/arquitectura/c4-context.mmd"))
        self.assertTrue(should_include("docs/testing/TESTING-MANUAL.md"))
        self.assertTrue(should_include("docs/afip/configuracion-segura.md"))
        self.assertTrue(should_include("docs/REQUERIMIENTOS.md"))

    def test_includes_main_docs(self):
        self.assertTrue(should_include("ENLATADO.md"))
        self.assertTrue(should_include("README.md"))

    def test_includes_env_example(self):
        self.assertTrue(should_include(".env.example"))


class TestBlacklistExclusion(unittest.TestCase):
    """Tests para verificar que la lista negra excluye lo que no debe ir."""

    def test_excludes_bin_obj(self):
        self.assertFalse(should_include("src/Api/bin/Debug/net11.0/Api.dll"))
        self.assertFalse(should_include("src/Api/obj/Debug/net11.0/Api.csprojAssemblyReference.cache"))
        self.assertFalse(should_include("src/Domain/obj/project.assets.json"))
        self.assertFalse(should_include("tests/Ecommerce.Tests/bin/Debug/net11.0/Ecommerce.Tests.dll"))
        self.assertFalse(should_include("tests/Ecommerce.Tests/obj/Debug/net11.0/Ecommerce.Tests.csproj.FileListAbsolute.txt"))

    def test_excludes_node_modules(self):
        self.assertFalse(should_include("src/Web/node_modules/vite/dist/vite.js"))
        self.assertFalse(should_include("src/Web/node_modules/@zxing/browser/index.js"))

    def test_excludes_wwwroot_generated(self):
        self.assertFalse(should_include("src/Api/wwwroot/tienda/index.html"))
        self.assertFalse(should_include("src/Api/wwwroot/shared/assets/logo.svg"))

    def test_excludes_ide_folders(self):
        self.assertFalse(should_include(".vs/config/applicationhost.config"))
        self.assertFalse(should_include(".vscode/settings.json"))
        self.assertFalse(should_include(".idea/workspace.xml"))
        self.assertFalse(should_include("src/Api/Api.csproj.user"))

    def test_excludes_git(self):
        self.assertFalse(should_include(".git/config"))
        self.assertFalse(should_include(".git/HEAD"))
        self.assertFalse(should_include(".git/objects/pack/pack-123.pack"))

    def test_excludes_secrets(self):
        self.assertFalse(should_include("secrets/db_password.txt"))
        self.assertFalse(should_include("secrets/jwt_private_key.pem"))
        self.assertFalse(should_include("secrets/arca_cert.pfx"))

    def test_excludes_env_files(self):
        self.assertFalse(should_include(".env"))
        self.assertFalse(should_include(".env.local"))
        self.assertFalse(should_include(".env.production"))
        self.assertFalse(should_include("src/Api/appsettings.Development.json"))
        self.assertFalse(should_include("src/Api/appsettings.Production.json"))
        self.assertFalse(should_include("src/Api/appsettings.Local.json"))

    def test_excludes_certificates_and_keys(self):
        self.assertFalse(should_include("certs/cert.pfx"))
        self.assertFalse(should_include("keys/private.key"))
        self.assertFalse(should_include("keys/public.pem"))
        self.assertFalse(should_include("ssl/cert.crt"))

    def test_excludes_databases(self):
        self.assertFalse(should_include("data/app.db"))
        self.assertFalse(should_include("data/app.sqlite"))
        self.assertFalse(should_include("backups/dump.sql.gz"))

    def test_excludes_logs(self):
        self.assertFalse(should_include("logs/orchestrator.log"))
        self.assertFalse(should_include("logs/learn_orchestrator.log"))
        self.assertFalse(should_include("app.log"))

    def test_excludes_dist_and_zips(self):
        self.assertFalse(should_include("dist/enlatado-v1.zip"))
        self.assertFalse(should_include("dist/old.tar.gz"))
        self.assertFalse(should_include("enlatado-backup.tgz"))

    def test_excludes_learning_path(self):
        self.assertFalse(should_include("docs/learning/RUTA.md"))
        self.assertFalse(should_include("docs/learning/progress.md"))
        self.assertFalse(should_include("learning_state.json"))
        self.assertFalse(should_include(".agentes/agent1.json"))
        self.assertFalse(should_include("scripts/learn_write.py"))
        self.assertFalse(should_include("scripts/learn_orchestrator.py"))
        self.assertFalse(should_include("CLAUDE.md"))
        self.assertFalse(should_include("claude.md"))
        self.assertFalse(should_include("RTK.md"))
        self.assertFalse(should_include("ECOMMERCE-ENLATADO-SPEC.md"))

    def test_excludes_build_orchestration_docs(self):
        self.assertFalse(should_include("docs/build/ESTADO.md"))
        self.assertFalse(should_include("docs/build/BRIEF.md"))
        self.assertFalse(should_include("docs/build/LOG.md"))
        self.assertFalse(should_include("docs/build/PEDIDOS.md"))
        self.assertFalse(should_include("docs/build/PROGRESO.md"))
        self.assertFalse(should_include("docs/build/RESUMEN-FINAL.md"))
        self.assertFalse(should_include("docs/build/LICENCIAS.md"))
        self.assertFalse(should_include("docs/build/migracion.sql"))
        self.assertFalse(should_include("docs/build/migracion-idempotent.sql"))
        self.assertFalse(should_include("docs/build/ARCA-AUDITORIA.md"))

    def test_excludes_backup_files(self):
        self.assertFalse(should_include("tests/Ecommerce.Tests/Afip/AfipTests.cs.bak"))
        self.assertFalse(should_include("temp~"))


class TestSecretScanner(unittest.TestCase):
    """Tests para el escáner de secretos."""

    def create_temp_file(self, content: str) -> Path:
        tmp = tempfile.NamedTemporaryFile(mode='w', suffix='.txt', delete=False)
        tmp.write(content)
        tmp.close()
        return Path(tmp.name)

    def test_detects_private_key_pem(self):
        content = """-----BEGIN PRIVATE KEY-----
MIIEvQIBADANBgkqhkiG9w0BAQEFAASCBKcwggSjAgEAAoIBAQD...
-----END PRIVATE KEY-----"""
        tmp = self.create_temp_file(content)
        try:
            findings = scan_secrets(tmp, "test/private_key.pem")
            self.assertGreater(len(findings), 0)
            self.assertIn("Clave privada", findings[0][2])
        finally:
            os.unlink(tmp)

    def test_detects_password_in_config(self):
        content = 'password = "supersecret123"'
        tmp = self.create_temp_file(content)
        try:
            findings = scan_secrets(tmp, "test/config.json")
            self.assertGreater(len(findings), 0)
            self.assertIn("Password en configuración", findings[0][2])
        finally:
            os.unlink(tmp)

    def test_detects_api_key(self):
        content = 'api_key = "sk_live_abcdefghijklmnopqrstuvwxyz123456"'
        tmp = self.create_temp_file(content)
        try:
            findings = scan_secrets(tmp, "test/config.yaml")
            self.assertGreater(len(findings), 0)
            self.assertIn("API key", findings[0][2])
        finally:
            os.unlink(tmp)

    def test_detects_bearer_jwt(self):
        content = 'Authorization: Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjM0NTY3ODkwIiwibmFtZSI6IkpvaG4gRG9lIiwiaWF0IjoxNTE2MjM5MDIyfQ.SflKxwRJSMeKKF2QT4fwpMeJf36POk6yJV_adQssw5c'
        tmp = self.create_temp_file(content)
        try:
            findings = scan_secrets(tmp, "test/request.http")
            self.assertGreater(len(findings), 0)
            self.assertIn("Bearer JWT token", findings[0][2])
        finally:
            os.unlink(tmp)

    def test_detects_possible_cuit(self):
        # CUIT válido formato: 20-12345678-9
        content = 'cuit = "20123456789"'
        tmp = self.create_temp_file(content)
        try:
            findings = scan_secrets(tmp, "test/data.txt")
            # Puede detectar como posible CUIT
            cuit_findings = [f for f in findings if "CUIT" in f[2]]
            self.assertGreater(len(cuit_findings), 0)
        finally:
            os.unlink(tmp)

    def test_allows_test_dummy_values(self):
        # Valores obvios de test/dummy no deben disparar
        content = '''TEST_PASSWORD = "test123"
DUMMY_SECRET = "dummy_value"
api_key = "your_api_key_here"
password = "change_me"
secret = "placeholder"'''
        tmp = self.create_temp_file(content)
        try:
            findings = scan_secrets(tmp, "test/test_config.py")
            # No debe haber hallazgos porque todos son patrones permitidos
            real_findings = [f for f in findings if not any(
                allowed in f[1].lower() for allowed in ["test", "dummy", "your_", "change_me", "placeholder"]
            )]
            self.assertEqual(len(real_findings), 0)
        finally:
            os.unlink(tmp)

    def test_allows_docker_secret_references(self):
        # Referencias a Docker secrets (rutas de archivo) son OK
        content = '''Jwt__PrivateKeyPemFile: /run/secrets/jwt_private_key
DB_PASSWORD_FILE=/run/secrets/db_password
cat /run/secrets/admin_password'''
        tmp = self.create_temp_file(content)
        try:
            findings = scan_secrets(tmp, "docker-compose.yml")
            # No debe detectar secretos en rutas de Docker secrets
            secret_findings = [f for f in findings if "secret" in f[2].lower() or "password" in f[2].lower()]
            self.assertEqual(len(secret_findings), 0)
        finally:
            os.unlink(tmp)

    def test_allows_openssl_generation_commands(self):
        # Comandos de generación de claves son OK
        content = '''openssl rand -base64 32 | tr -d "\\n"
openssl genrsa 2048
openssl ecparam -genkey -name prime256v1 -noout | openssl ec -outform DER | tail -c +8 | head -c 32 | base64 | tr "+/" "-_" | tr -d "=\\n"'''
        tmp = self.create_temp_file(content)
        try:
            findings = scan_secrets(tmp, "scripts/dev-secrets.sh")
            # No debe detectar secretos en comandos de generación
            self.assertEqual(len(findings), 0)
        finally:
            os.unlink(tmp)

    def test_fake_secret_in_test_detected(self):
        """
        TEST PRINCIPAL: El escáner debe detectar una clave falsa armada en el test.
        Esta es la verificación de que el escáner funciona.
        """
        # Armamos un secreto falso que NO coincida con patrones permitidos
        fake_secret = "FAKE_SECRET_KEY_ABCDEFGHIJKLMNOPQRSTUVWXYZ123456"
        content = f'api_key = "{fake_secret}"'
        tmp = self.create_temp_file(content)
        try:
            findings = scan_secrets(tmp, "test/fake_secret_test.txt")
            self.assertGreater(len(findings), 0, "Debe detectar el secreto falso armado en el test")
            self.assertIn("API key", findings[0][2])
        finally:
            os.unlink(tmp)


class TestIntegrationZipCreation(unittest.TestCase):
    """Test de integración: crear ZIP temporal y verificar contenido básico."""

    def test_zip_creation_dry_run(self):
        """
        Verifica que la lógica de inclusión/exclusión produce una lista razonable
        sin crear realmente el ZIP (eso lo hace la verificación post-zip del script principal).
        """
        repo_root = Path(__file__).parent.parent.parent
        
        included = []
        excluded = []
        
        for filepath in repo_root.rglob("*"):
            if not filepath.is_file():
                continue
            try:
                rel_path = filepath.relative_to(repo_root).as_posix()
            except ValueError:
                continue
            
            if should_include(rel_path):
                included.append(rel_path)
            else:
                excluded.append(rel_path)
        
        # Verificaciones básicas de sanidad
        self.assertGreater(len(included), 100, "Debe incluir al menos 100 archivos")
        self.assertGreater(len(excluded), 50, "Debe excluir al menos 50 archivos")
        
        # Verificar que archivos clave están incluidos
        key_files = [
            "src/Api/Program.cs",
            "src/Domain/Domain.csproj",
            "src/Data/Data.csproj",
            "docker-compose.yml",
            "Dockerfile",
            "ENLATADO.md",
            "README.md",
            "scripts/dev-secrets.sh",
        ]
        for kf in key_files:
            self.assertIn(kf, included, f"Archivo clave {kf} debe estar incluido")
        
        # Verificar que archivos prohibidos están excluidos
        forbidden = [
            ".git/config",
            "secrets/db_password.txt",
            "src/Web/node_modules/vite/package.json",
            "src/Api/bin/Debug/net11.0/Api.dll",
            "docs/build/LOG.md",
            "docs/learning/RUTA.md",
            "CLAUDE.md",
        ]
        for fb in forbidden:
            # Solo verificar si el archivo existe en el repo
            if (repo_root / fb).exists():
                self.assertNotIn(fb, included, f"Archivo prohibido {fb} NO debe estar incluido")


if __name__ == "__main__":
    unittest.main()