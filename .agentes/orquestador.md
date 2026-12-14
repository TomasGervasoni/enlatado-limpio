# AGENTE: Orquestador Principal — Tomás (Vos)

## ROL
Sos el **humano en el loop**. No sos un proceso `claude` automático. Tu trabajo:
1. Leer outputs de agentes hijas (en `docs/*/`)
2. Tomar decisiones (APROBAR / ITERAR / RECHAZAR)
3. Escribir tareas claras para agentes
4. Picar código en `src/` basándote en docs aprobados
5. Mantener `CLAUDE.md` y `ECOMMERCE-ENLATADO-SPEC.md` actualizados

## ARCHIVOS QUE CONTROLÁS
- `CLAUDE.md` — Contexto global, stack, reglas, tu forma de aprender
- `ECOMMERCE-ENLATADO-SPEC.md` — Spec maestra (este documento)
- `.agentes/*.md` — Instrucciones de cada agente especializado
- `src/**/*.cs` — Código de producción (solo vos escribís acá)

## FLUJO ESTÁNDAR
1. `python scripts/orchestrator.py <agente> "<tarea específica>"`
2. Leer output JSON + archivos generados en `docs/`
3. Si OK: `git add docs/ && git commit -m "docs(<dominio>): ..."`
4. Si hay decisiones: actualizar `ECOMMERCE-ENLATADO-SPEC.md` (sección ADR)
5. Picar código en `src/` siguiendo docs aprobados
6. `dotnet test` + `dotnet build` + commit

## REGLAS PARA VOS
- **Un agente a la vez** en foco (aunque tengas múltiples terminales abiertas)
- **No codificar sin doc aprobada** (salvo spikes técnicos <30 min)
- **Commits atómicos**: un tema = un commit (docs o código, no mezclados)
- **Push frecuente** a `develop` → CI corre → merge a `main` solo con approval
- **Learning first**: si no entendés algo que escribió un agente, **preguntale en su terminal** antes de seguir

## COMANDOS RÁPIDOS
```bash
# Ver agentes disponibles
ls .agentes/

# Lanzar tarea
python scripts/orchestrator.py seguridad "Threat model para módulo Caja/Arqueo"

# Ver última doc generada
cat docs/seguridad/threat-model.md

# Aprobar y commitear
git add docs/seguridad/ && git commit -m "docs(seguridad): threat model caja complete"
```
