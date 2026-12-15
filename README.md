# EnlatadoLimpio — plantilla de tienda (API .NET + PostgreSQL)

Base reutilizable para tiendas: API multi-sucursal (productos, ventas, caja, pedidos, pagos, ARCA, reportes) con JWT, Docker y tests.

## Arranque
1. `cp .env.example .env` y `bash scripts/dev-secrets.sh` (genera secretos en `./secrets/`).
2. `docker compose up -d` (API + Postgres).
3. `bash scripts/crear-admin.sh` para el primer usuario.
4. Salud: `GET /health`. Contrato: `spec/openapi.yaml`.

## Verificar
`dotnet build Ecommerce.sln` y `dotnet test Ecommerce.sln` (los de integración usan Docker/Testcontainers).

## Sitio público (`src/Api/wwwroot/`)
Placeholder estático servido por la API: `index.html` (meta, Open Graph, JSON-LD, CSS inline), `favicon.svg`, `404.html`, `robots.txt`, `sitemap.xml`.
Al crear un cliente, reemplazar `NOMBRE-TIENDA`, `DESCRIPCION-TIENDA` y `TU-DOMINIO` y agregar `og.png` (1200×630).

## Checklist por cliente (checklist-web-cliente)
- [ ] Placeholders reemplazados (`grep -r "TU-DOMINIO\|NOMBRE-TIENDA" src/Api/wwwroot`)
- [ ] `og.png` 1200×630 subido
- [ ] Responsive probado en 360 px y escritorio
- [ ] LCP ≤ 2,5 s (Lighthouse), imágenes WebP/AVIF con `width/height`
- [ ] Sitemap enviado a Search Console
- [ ] Revisión legal AR (defensa del consumidor, datos personales)

Más: `docs/`, `ECOMMERCE-ENLATADO-SPEC.md`, `RESINCRONIZAR.md`.
