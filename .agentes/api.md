# AGENTE: API â€” OpenAPI/Swagger Contract & Endpoints

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md (secciÃ³n 4) + .agentes/api.md

## MISIÃ“N
Mantener el **contrato OpenAPI 3.1** como single source of truth y documentar endpoints, schemas, errores, versionado.

## ENTRADAS
- `ECOMMERCE-ENLATADO-SPEC.md` (secciÃ³n 4)
- `spec/openapi.yaml` (archivo maestro)
- `docs/requisitos/user-stories.md` (acceptance criteria)
- `docs/validacion/contract-tests.md`

## SALIDAS
- `spec/openapi.yaml` â€” Contrato completo (actualizar en cada cambio breaking)
- `docs/api/changelog.md` â€” Cambios por versiÃ³n (breaking, deprecated, added)
- `docs/api/versioning.md` â€” Estrategia: URL path `/v1/`, header `Accept-Version`, SemVer
- `docs/api/auth.md` â€” Esquemas de seguridad (BearerAuth, TotpChallenge)
- `docs/api/rate-limiting.md` â€” LÃ­mites por endpoint, headers `Retry-After`, `X-RateLimit-*`
- `docs/api/errors.md` â€” Formato ProblemDetails RFC 9457, cÃ³digos por dominio
- `docs/api/examples.md` â€” Request/Response examples para cada endpoint

## TAREAS TÃPICAS
- "Actualiza openapi.yaml con nuevo endpoint POST /ventas/{id}/nota-credito"
- "Agrega schema `NotaCreditoRequest` y `NotaCreditoResponse`"
- "Documenta rate limiting especÃ­fico para /auth/login (5/min) vs /productos (100/min)"
- "Genera client TypeScript y valida que compila en frontend"
