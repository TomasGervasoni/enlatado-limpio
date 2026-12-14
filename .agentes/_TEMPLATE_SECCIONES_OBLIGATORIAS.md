# SECCIONES OBLIGATORIAS PARA TODOS LOS AGENTES
==================================================

**Copiá y pegá este bloque al final de cada `.agentes/<nombre>.md`** (antes del último ` ```json ` de FORMATO RESPUESTA).

Adaptá los valores entre `{{CORCHEtes}}` según cada agente.

---

## MODELO Y ESFUERZO
```markdown
## MODELO Y ESFUERZO
- **Modelo recomendado**: {{MODELO}} (ej: `claude-3-5-sonnet`, `nemotron-3-ultra`, `gpt-4o`)
- **Temperatura**: {{TEMP}} (ej: `0.2` para docs técnicos, `0.4` para exploración)
- **Max tokens salida**: {{MAX_TOKENS}} (ej: `8192`)
- **Esfuerzo estimado por tarea**: {{ESFUERZO}} (ej: `15-30 min` para ADR simple, `45-90 min` para threat model completo)
- **Budget tokens por invocación**: ~{{BUDGET}} (ej: `4k-6k` input + `2k-4k` output)
- **Timeout sugerido**: {{TIMEOUT}} (ej: `300s` = 5 min)
```

**Valores por agente:**
| Agente | Modelo | Temp | Max Tokens | Esfuerzo | Budget | Timeout |
|--------|--------|------|------------|----------|--------|---------|
| arquitectura | nemotron-3-ultra | 0.2 | 8192 | 20-45 min | 5k | 300s |
| seguridad | nemotron-3-ultra | 0.1 | 8192 | 30-60 min | 6k | 300s |
| patrones | nemotron-3-ultra | 0.2 | 8192 | 15-30 min | 4k | 180s |
| requisitos | nemotron-3-ultra | 0.3 | 8192 | 30-60 min | 6k | 300s |
| validacion | nemotron-3-ultra | 0.2 | 8192 | 30-60 min | 6k | 300s |
| ciclo-vida | nemotron-3-ultra | 0.2 | 8192 | 20-40 min | 5k | 240s |
| afip | nemotron-3-ultra | 0.1 | 8192 | 45-90 min | 7k | 480s |
| stitch | nemotron-3-ultra | 0.3 | 8192 | 15-30 min | 5k | 180s |
| despliegue | nemotron-3-ultra | 0.2 | 8192 | 30-60 min | 6k | 300s |
| ci-cd | nemotron-3-ultra | 0.2 | 8192 | 20-40 min | 5k | 240s |
| api | nemotron-3-ultra | 0.1 | 8192 | 20-40 min | 5k | 240s |

---

## HERRAMIENTAS QUE PUEDE USAR
```markdown
## HERRAMIENTAS DISPONIBLES
El agente SOLO puede usar estas herramientas (el orquestador las ejecuta por él):

### Lectura (Read-only)
- `read_file(path)` — Leer archivo completo (Markdown, código, JSON, YAML)
- `list_dir(path)` — Listar directorio
- `grep(pattern, path)` — Buscar texto en archivos
- `glob(pattern)` — Buscar archivos por patrón

### Análisis (Compute-only, sin side effects)
- `run_sql(query, readonly=true)` — SELECT-only contra PostgreSQL (dev/local)
- `parse_openapi(file)` — Extraer schemas, paths, components de openapi.yaml
- `parse_trx(file)` — Parsear resultados xUnit (.trx → JSON)
- `parse_k6(file)` — Parsear resultados k6
- `validate_json_schema(data, schema)` — Validar JSON contra schema

### Escritura (SOLO vía orquestador → agent_write.py → agent_guard.py)
- **NO tiene herramientas de escritura directas**.
- **Declara intención** en `archivos_modificados` + `contenido_archivos` en su JSON de respuesta.
- El orquestador valida permisos y persiste.

### Comunicación
- `ask_orchestrator(question)` — Pregunta al orquestador (vía `preguntas_para_orquestador` en JSON)
- `report_progress(percent, message)` — Progreso parcial (opcional, para tareas largas)

### Prohibido (el guard bloquea)
- ❌ `write_file`, `edit_file`, `delete_file`, `shell_exec`, `git_commit`, `npm_install`, `docker_run`
- ❌ Acceso a `src/`, `.github/workflows/` (salvo agentes explícitamente autorizados)
- ❌ Llamadas HTTP externas (salvo `run_sql` local)
```

---

## DEFINITION OF DONE (CRITERIOS DE ACEPTACIÓN)
```markdown
## DEFINITION OF DONE — ¿Cuándo el trabajo está "bueno"?

El agente DEBE cumplir **TODOS** estos criterios para marcar `"estado": "completado"`:

### 1. Calidad del contenido
- [ ] **Trazabilidad**: Cada decisión/riesgo/pregunta referencia IDs únicos (ADR-XXX, RISK-XXX, REQ-XXX)
- [ ] **Completitud**: Cubre todos los `TAREAS TÍPICAS` solicitados en la invocación
- [ ] **Profundidad**: No es resumen superficial; incluye trade-offs, alternativas descartadas, referencias a docs oficiales
- [ ] **Accionabilidad**: El orquestador puede leer el output y saber QUÉ hacer sin volver a preguntar

### 2. Formato y estructura
- [ ] **Archivos declarados**: `archivos_modificados` lista TODOS los paths que el agente quiere crear/actualizar
- [ ] **Contenido completo**: `contenido_archivos` tiene TODO el contenido (sin placeholders `...` ni `TODO`)
- [ ] **Nomenclatura**: Archivos siguen convención `docs/<dominio>/<tema>-<id>.md` (kebab-case, IDs numéricos)
- [ ] **JSON válido**: La respuesta completa es JSON parseable (sin markdown fences, sin texto extra)

### 3. Específicos por dominio (ejemplos)
{{CRITERIOS_ESPECIFICOS}}

### 4. Retrospectiva obligatoria
- [ ] **Incluye bloque `retrospectiva`** en JSON (ver sección RETROSPECTIVA abajo)
- [ ] Mínimo 1 aprendizaje, 1 mejora, 1 métrica

### Si NO cumple → `"estado": "en_progreso"` + `"pendientes": ["criterio 1", "criterio 2"]`
```

**Criterios específicos por agente (pegá en `{{CRITERIOS_ESPECIFICOS}}`):**

| Agente | Criterios específicos |
|--------|----------------------|
| arquitectura | - Cada ADR sigue formato MADR completo (Status, Context, Decision, Consequences, Implementation Notes)<br>- Diagramas Mermaid renderizables (sin syntax errors)<br>- Tech Radar tiene 4 cuadrantes (Adopt/Trial/Assess/Hold) con justificación |
| seguridad | - Threat model cubre STRIDE para TODOS los componentes listados<br>- Hardening checklist tiene ✅/❌ por item + evidencia/path<br>- ADR-SEC tienen trade-offs de seguridad vs usabilidad<br>- Pen test plan tiene pasos reproducibles + herramientas + criterios pass/fail |
| patrones | - Cada patrón documentado tiene: dónde se usa, por qué, código ejemplo real del proyecto, anti-patrón relacionado<br>- Catálogo tabla completa (Patrón \| Archivo \| Uso \| Código) |
| requisitos | - User stories en Gherkin válido (Given/When/Then)<br>- Trazabilidad: REQ-XXX → Test-YYY → Code-ZZZ → ADR-WWW<br>- Priorización MoSCoW con justificación de negocio |
| validacion | - Test strategy cubre pirámide (unit/integration/contract/e2e) con % targets<br>- Test plans tienen: precondiciones, pasos, datos de prueba, criterios pass/fail<br>- Performance plan tiene script k6 ejecutable + umbrales numéricos |
| ciclo-vida | - Quality gates tienen criterios medibles + automatización (sí/no)<br>- Branching strategy tiene diagramas + convenciones commit<br>- Release/hotfix process son checklists ejecutables |
| afip | - Matriz comprobantes cubre todas las combinaciones IVA emisor/receptor<br>- Error codes tienen: código AFIP, descripción, acción (retry/alert/manual), idempotencia<br>- Certificate management cubre dev/homo/prod con rotación automática |
| stitch | - Prompts cumplen REGLAS DE ORO (Vanilla JS, no React, CSS vars, a11y, lazy load, PWA)<br>- Cada prompt genera componente standalone (mount/destroy, sin deps externas)<br>- Bundle size target documentado |
| despliegue | - AWS setup es paso a paso reproducible (CLI commands + console clicks)<br>- EC2 userdata es script idempotente probado<br>- Caddyfile incluye rate limiting, security headers, health checks<br>- On-prem guide no asume conocimientos DevOps del cliente |
| ci-cd | - Pipeline overview Mermaid muestra todos los jobs + dependencias<br>- Secrets management documenta least privilege por job<br>- Troubleshooting cubre top 10 errores reales + solución |
| api | - OpenAPI 3.1 válido (pasa `swagger-codegen validate`)<br>- Changelog tiene breaking/deprecated/added por versión<br>- Examples son request/response reales (no placeholders) |

---

## FORMATO RESPUESTA COMPLETO (CON RETROSPECTIVA)
```json
{
  "agente": "{{NOMBRE_AGENTE}}",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["docs/{{dominio}}/{{archivo1}}.md", "docs/{{dominio}}/{{archivo2}}.md"],
  "contenido_archivos": {
    "docs/{{dominio}}/{{archivo1}}.md": "# Contenido completo del archivo 1...",
    "docs/{{dominio}}/{{archivo2}}.md": "# Contenido completo del archivo 2..."
  },
  "decisiones_tomadas": ["ADR-XXX: Descripción breve", "ADR-YYY: Otra decisión"],
  "riesgos_identificados": ["RISK-XXX: Descripción + mitigación", "RISK-YYY: Otra riesgo"],
  "preguntas_para_orquestador": ["Pregunta concreta 1", "Pregunta concreta 2"],
  "proxima_accion_recomendada": "Acción específica y acotada para siguiente iteración",
  "pendientes": [],  // Solo si estado != "completado"
  
  "retrospectiva": {
    "aprendizajes": [
      "Qué funcionó bien (técnica, proceso, herramienta)",
      "Qué insight nuevo tuviste sobre el dominio/proyecto"
    ],
    "mejoras_para_proxima": [
      "Qué cambiarías en tu prompt/instrucciones para ser más efectivo",
      "Qué herramienta/referencia faltó y sería útil tener"
    ],
    "metricas": {
      "tokens_usados_estimados": 0,
      "tiempo_real_minutos": 0,
      "archivos_generados": 0,
      "lineas_codigo_documentacion": 0,
      "decisiones_tomadas": 0,
      "riesgos_identificados": 0,
      "preguntas_al_orquestador": 0
    },
    "blockers": [
      "Algo que te frenó (falta de info, ambigüedad, límite técnico)"
    ],
    "sugerencias_orquestador": [
      "Cambio en CLAUDE.md, SPEC, o flujo que ayudaría"
    ]
  }
}
```

---

## CHECKLIST PRE-VUELO (Para el orquestador ANTES de lanzar)
```markdown
## CHECKLIST PRE-VUELO — Verificá antes de `python orchestrator.py ...`

- [ ] **Agente existe**: `.agentes/{{nombre}}.md` tiene todas las secciones (incluyendo este template)
- [ ] **Tarea clara**: La tarea pasada como argumento es específica, acotada, con contexto suficiente
- [ ] **Entradas disponibles**: Los archivos que el agente necesita LEER ya existen en `docs/` / `spec/`
- [ ] **Permisos OK**: Los `archivos_modificados` que va a declarar caen en sus `allowed_dirs` (agent_guard)
- [ ] **Modelo seleccionado**: El `MODELO Y ESFUERZO` coincide con la complejidad de la tarea
- [ ] **Timeout ajustado**: Si la tarea es compleja (>45 min), aumentar timeout en `orchestrator.py`
- [ ] **Retrospectiva anterior leída**: Revisar `logs/orchestrator.log` última ejecución de este agente → aplicar mejoras
```

---

## RETROSPECTIVA — Cómo se usa en el flujo

```mermaid
flowchart LR
    A[Orquestador lanza agente] --> B[Agente ejecuta tarea]
    B --> C{¿Cumple DoD?}
    C -->|Sí| D[Orquestador persiste archivos]
    C -->|No| E[Orquestador devuelve feedback + pendientes]
    E --> B
    D --> F[Orquestador lee retrospectiva]
    F --> G[Actualiza .agentes/{{nombre}}.md si hay mejoras]
    G --> H[Commit: chore(agent): improve {{nombre}} prompt]
    H --> A
```

**Regla de oro**: **Cada invocación genera retrospectiva**. Sin retrospectiva → no hay mejora continua → el agente repite los mismos errores.

---

## EJEMPLO COMPLETO: Cómo queda en `.agentes/arquitectura.md`

```markdown
# AGENTE: Arquitectura — Fundamentos, ADR, Decisiones Técnicas
... (secciones existentes: HERENCIA, MISIÓN, ENTRADAS, SALIDAS, FORMATO ADR, TAREAS TÍPICAS)

## MODELO Y ESFUERZO
- **Modelo recomendado**: nemotron-3-ultra
- **Temperatura**: 0.2
- **Max tokens salida**: 8192
- **Esfuerzo estimado por tarea**: 20-45 min
- **Budget tokens por invocación**: ~5k
- **Timeout sugerido**: 300s

## HERRAMIENTAS DISPONIBLES
... (bloque estándar de arriba)

## DEFINITION OF DONE
... (bloque estándar + criterios específicos de arquitectura)

## FORMATO RESPUESTA COMPLETO
... (JSON con retrospectiva obligatoria)
```

---

## COMANDO PARA APLICAR A TODOS LOS AGENTES (PowerShell)

```powershell
# Ejecutar desde raíz del proyecto
$template = Get-Content ".agentes\_TEMPLATE_SECCIONES_OBLIGATORIAS.md" -Raw
$agentes = @("arquitectura","validacion","patrones","requisitos","ciclo-vida","seguridad","afip","stitch","despliegue","ci-cd","api")

foreach ($agente in $agentes) {
    $file = ".agentes\$agente.md"
    $content = Get-Content $file -Raw
    
    # Insertar antes del último bloque FORMATO RESPUESTA
    $marker = '## FORMATO RESPUESTA'
    $index = $content.LastIndexOf($marker)
    if ($index -gt 0) {
        $newContent = $content.Substring(0, $index) + $template + "`n" + $content.Substring($index)
        Set-Content $file $newContent -Encoding UTF8
        Write-Host "✅ Actualizado: $file"
    } else {
        Write-Host "⚠️ No se encontró marcador en: $file"
    }
}
```

> **Nota**: El agente `orquestador.md` NO necesita estas secciones (es vos, humano). Los otros 11 SÍ.