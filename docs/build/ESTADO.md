# ESTADO DE ORQUESTACIÓN (para retomar tras /clear)

Rol de Claude: orquestador. NO escribe código de features: lanza agentes en background y supervisa.
Plan y reglas: `docs/build/BRIEF.md`. Resultados de cada agente: `docs/build/LOG.md`. Salida cruda: `logs/agents/<fase>.out`.

**REGLA FIJA: nemotron para TODO. Codex solo si nemotron se traba seguido en lo mismo.** (No hace falta que el usuario lo repita.)

## GUARDIA OBLIGATORIA (scripts/agent_guard.py) — desde 13/12
Todo agente se lanza ENVUELTO en la guardia, con `--allow` solo para su zona. Lo que toque afuera se restaura solo (los archivos nuevos van a logs/guard/<tarea>/cuarentena-*/). Los csproj, sln, .github, .gitignore, CLAUDE.md y ESTADO.md solo se habilitan con `--allow-protected`.
- Lanzar: `nohup python scripts/agent_guard.py run --task p6a --allow "src/Api/Features/X/*" --allow "tests/Ecommerce.Tests/X/*" --allow "docs/build/LOG.md" --cmd '<comando nemotron/codex de abajo, con su > logs/agents/p6a.out 2>&1>' > logs/guard/p6a.run 2>&1 &`
- Ver violaciones: `tail logs/guard/p6a.log` (exit 3 = hubo violaciones revertidas).
- Antes de cada commit: `python scripts/agent_guard.py check baseline` (detecta cambios hechos por cualquiera, por ejemplo otro proyecto). Después de verificar y commitear: `python scripts/agent_guard.py snapshot baseline`.
- Foto `baseline` sacada 13/12 con 50/50 tests OK (antes del commit pendiente).

## Cómo se lanza un agente (SIEMPRE dentro de la guardia de arriba) (desde Bash, raíz del repo)
- codex: `nohup sh -c 'cat logs/agents/<fase>.txt logs/agents/common.txt | codex exec --skip-git-repo-check -s workspace-write -c sandbox_workspace_write.network_access=true -C "$(pwd)" - > logs/agents/<fase>.out 2>&1' &`
- nemotron: `nohup sh -c 'opencode run --auto -m nvidia/nvidia/nemotron-3-ultra-550b-a55b "$(cat logs/agents/<fase>.txt logs/agents/common.txt)" > logs/agents/<fase>.out 2>&1' &`
- `common.txt` = instrucciones comunes. Cada `<fase>.txt` = tarea específica.
- El sandbox de codex NO puede bajar NuGet: si una fase necesita paquetes, agregalos antes con `dotnet add src/Api/Api.csproj package X`.
- Ignorar el proceso opencode que lee `specs/001-pipeline-engine.md`: es otro proyecto del usuario.
- Si un agente muere (429, cuota), avisar al usuario: él lo resetea o cambia la API.
- **Esfuerzo alto siempre**: codex `-c model_reasoning_effort="xhigh"`; nemotron `-m "nvidia/nvidia/nemotron-3-ultra-550b-a55b#high"`. Anti-bucle: si repiten el mismo error, Claude corrige o da la pista. Si fallan mucho: dividir en tareas más chicas y más agentes (carpetas separadas).
- **Cuidar tokens de Claude**: el código lo escriben SOLO codex y nemotron-3-ultra. Claude solo lanza y supervisa con `tail` corto. Si se acaba la cuota o la key de un agente → avisar "se acabó <agente>, rotá la clave" y no reintentar en bucle.

## Fases
| Fase | Estado |
|---|---|
| 1 Entidades + DbContext + migración RLS + esqueleto Api (codex) | ✅ build sln OK |
| 2b Infra Docker/CI/docs (nemotron) | ✅ sin verificar (Docker apagado) |
| 2c OpenAPI (nemotron) | ✅ 52 paths, YAML válido (cortó por 429 al final) |
| 2a Auth (codex) → `p2a` | ✅ build OK, 3 tests OK (warn NU1903 Microsoft.Bcl.Cryptography 10.0.2; falta prueba PG) |
| 3b Clientes + Caja (nemotron) → `p3b` | ✅ Domain/Data build OK; sln bloqueada por AFIP en curso (FacturaAfip.Estado/Observaciones). Tests sin correr. Pedidos en PEDIDOS.md |
| 3a Ventas/Stock/Productos (codex) → `p3a` | ✅ build OK, tests 2+2 OK (solo DTOs; falta integración PG). Pedidos de modelo en docs/build/PEDIDOS.md |
| 3c Compras/Proveedores + Reportes (codex) → `p3c` | ✅ build OK, tests Compras 4/4 + Reportes 3/3. Más pedidos de modelo en PEDIDOS.md |
| 4a AFIP WSAA+WSFEv1 (codex) → `p4a` | ✅ build sln OK, tests Afip 7/7 (fake, sin AFIP real). Config por proceso, no por tenant |
| 4c Integrar PEDIDOS.md al modelo + migración + policies (codex) → `p4c` | ✅ Data/Api build OK. Migración `IntegrarPedidos` creada, sin aplicar (no hay PG). OJO: `has-pending-model-changes` reporta diferencia snapshot/modelo → revisar en fase 5. Tests bloqueados por Pagos (p4b a medio escribir) |
| 4b Pagos MP/QR (nemotron) → `p4b` | 🔄 lanzado 09:57 (PID 8212) |
| 5a Migración EF limpia + tests integración (Testcontainers, skip sin Docker) + revisión seguridad SIN Pagos (codex) → `p5a` | 🪫 CORTADO 10:35: codex sin cuota (hasta 11/01/2027). Hecho: snapshot EF limpio ("No changes"), docs/build/migracion.sql, Integracion/EndpointAuthorizationTests.cs + PostgresIntegrationTests.cs (sin compilar/verificar). Falta: correr tests, revisión seguridad (docs/seguridad/ vacío), LOG.md. Retomar con otro agente/clave pasándole logs/agents/p5a.txt |
| 4b Pagos | ✅ build OK, 15/15 tests Pagos. Total sln 36/36. Commit b5b6878 pusheado a origin/main |
| 5b Resto de 5a (compilar Integracion, seguridad completa incl. Pagos, RESUMEN-FINAL.md) (nemotron #high) → `p5b` | 🔄 lanzado 10:40 (PID 15532). Otros opencode #high con padre timeout.exe son del otro proyecto |

## Git
- Remote `origin` = https://github.com/TomasGervasoni/enlatadoWebApp3deleg.git (repo vacío). Rama local `main`, todavía sin commits.
- Primer commit + `git push -u origin main` cuando terminen p4b y p4c (no commitear código a medio escribir). Antes: `git status` y revisar que no entren secretos (.env, certificados, logs/ ya están en .gitignore). Después, commit + push al cerrar cada fase.

## Al retomar tras /clear
12:2x: p5d ✅ 42/43. p5e corriendo (PID 24464). p5f encadenado (logs/agents/p5f.txt: fix ComprasModule ToDictionaryAsync, restaurar test RLS real, ciclos JSON en prod). Proceso: `*TAREA p5f*`. Después p5g encadenado (logs/agents/p5g.txt: auditoría ARCA vs docs oficiales → docs/build/ARCA-AUDITORIA.md). Si apagan la PC: relanzar el que falte (p5e → p5f → p5g), uno por vez. NOMBRES: se sigue con `p<fase><letra>`; al reportar, siempre aclarar "p5g (fase 5, tarea g)".
SI SE CERRÓ LA TERMINAL: si p5h.out no termina en resumen final y no hay proceso opencode con "p5h" corriendo, relanzar p5h (comando nemotron con p5h.txt) y después gemini (comando en scratch: ver LOG). Si gemini-verif.out no existe, correr gemini a mano.
ACTUAL (13/12): COMMIT a9275e9 pusheado (fase 5 completa, 50/50). Baseline re-sacada post-commit. Falta: reporte final al usuario. ANTES: guardia creada y probada. p5h ✅ (regla Python 21/21). gemini ✅ (con --skip-trust) confirma: build OK, 50/50, check_ef OK, ARCA sin pendientes. El csproj de tests apareció pisado 22:58 (sin Testcontainers/SkippableFact) → restaurado. Falta: OK del usuario para commit+push y reporte final.
(viejo 22:3x): p5g ✅ 50/50. p5h relanzado a mano (el waiter se encontraba a sí mismo en el -like, bug). Luego gemini → gemini-verif.out. ANTES: p5e ✅, p5f ✅ 43/43 (riesgo RLS sin FORCE documentado). Claude arregló ComprasModule con Enumerable.Contains (bug C#14 ReadOnlySpan). Cadena: p5g (ARCA) → p5h (regla Python + LOG) → gemini CLI verifica → logs/agents/gemini-verif.out. Leer ese archivo, después pedir OK de commit+push y reporte final. NO iterar con el usuario (memoria bucle-en-el-sistema). (viejo:) Usuario estudiando el bug ToDictionaryAsync (ComprasModule:80): después anotar el fix y hacer regla Python anti-repetición.
SI SE APAGÓ LA PC (viejo): p5d y p5e murieron. Revisar si LOG.md tiene "# Fase 5d"; si no, relanzar p5d (comando nemotron de arriba con p5d.txt; el código puede estar a medio editar, el prompt sirve igual). Al terminar p5d, lanzar p5e (p5e.txt). Uno por vez.
0-NUEVO: p5c ✅ (SkippableFact OK). Corriendo p5d (nemotron, PID 21140, logs/agents/p5d.txt): arreglar config MercadoPago en TestFactory → 43/43 con Docker. Encadenado: p5e (nemotron, logs/agents/p5e.txt) renombra AFIP→ARCA (sin tocar URLs/namespaces SOAP afip.gov.ar; migración RenombrarAfipAArca con RenameTable) — arranca solo al terminar p5d. Buscar proceso: CommandLine `*TAREA p5e*`. Después: leer docs/seguridad/revision.md, commit + push, reporte final.
0. (viejo) 11:15: p5b ✅ terminó (37/43; 6 tests Integracion FALLAN, no se saltean; RESUMEN-FINAL.md dice mal "6 saltados"). Corriendo p5c (nemotron #high, prompt logs/agents/p5c.txt): SkippableFact para saltear sin Docker. Buscar su proceso: opencode con CommandLine `*SkippableFact*`. DOCKER YA ESTÁ PRENDIDO → después de p5c: correr `dotnet test Ecommerce.sln`, y por cada test de integración que falle lanzar 1 nemotron (tarea chica, carpetas separadas). Después: leer docs/seguridad/revision.md (corto), commit + push, reporte final con cuadros.
1. Codex: cuota RESTABLECIDA por el usuario (12/12). Regla: nemotron hace todo; codex solo de ayuda si nemotron se traba seguido.
2. `tail -c 2500 logs/agents/p5b.out`; rearmar Monitor (progreso + bucles) si sigue corriendo. Reglas de supervisión en memoria supervision-agentes.
3. Cuando termine: verificar build/test, actualizar esta tabla y PROGRESO.md, commit + push, reporte final al usuario.

Correr como máximo 1 codex + 1 nemotron a la vez (evita choques de build en src/Api y 429).

## Al terminar todo
Reporte al usuario: qué se logró / qué no / qué no se pudo verificar. Después el usuario estudia todo el código con el flujo LEARNING (`scripts/learn_orchestrator.py`).

## Comando gemini de verificación final (correr cuando termine p5h)
`gemini -y --skip-trust -p "En este repo corré: dotnet build Ecommerce.sln, dotnet test Ecommerce.sln, python scripts/check_ef_contains.py. Respondé en español en máx 15 líneas: números de tests (ok/fallan/omitidos), errores exactos si hay, y si docs/build/ARCA-AUDITORIA.md tiene DIFERENCIAS sin corregir. No edites archivos." > logs/agents/gemini-verif.out 2>&1`
