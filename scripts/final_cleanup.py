#!/usr/bin/env python3
"""
Limpieza final manual para los archivos que aún tienen problemas.
"""

from pathlib import Path
import re

AGENTES_DIR = Path(r"C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore\.agentes")

# Contenido estándar que debe tener cada agent al final
STANDARD_ENDINGS = {
    "patrones": """## FORMATO RESPUESTA COMPLETO
```json
{
  "agente": "patrones",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["docs/patrones/result-pattern.md", "docs/patrones/strategy-pago.md"],
  "contenido_archivos": {
    "docs/patrones/result-pattern.md": "# Contenido completo del archivo 1...",
    "docs/patrones/strategy-pago.md": "# Contenido completo del archivo 2..."
  },
  "decisiones_tomadas": ["Result<T> en toda capa Application", "MediatR para domain events (in-process)"],
  "riesgos_identificados": ["RISK-PAT-001: MediatR añade dependencia; custom mediator simple es opción"],
  "preguntas_para_usuario": ["¿Usamos MediatR o custom IEventBus simple?"],
  "proxima_accion_recomendada": "Documentar Specification pattern para filtros POS complejos",
  "pendientes": [],
  "retrospectiva": {
    "aprendizajes": ["..."],
    "mejoras_para_proxima": ["..."],
    "metricas": { "tokens_usados_estimados": 0, "tiempo_real_minutos": 0, "archivos_generados": 0, "lineas_codigo_documentacion": 0, "decisiones_tomadas": 0, "riesgos_identificados": 0, "preguntas_al_usuario": 0 },
    "blockers": ["..."],
    "sugerencias_orquestador": ["..."]
  }
}
```""",
    
    "despliegue": """## FORMATO RESPUESTA COMPLETO
```json
{
  "agente": "despliegue",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["docs/despliegue/aws-setup.md", "docs/despliegue/caddy-config.md"],
  "contenido_archivos": {
    "docs/despliegue/aws-setup.md": "# Contenido completo del archivo 1...",
    "docs/despliegue/caddy-config.md": "# Contenido completo del archivo 2..."
  },
  "decisiones_tomadas": ["ADR-DEP-001: Caddy en vez de ALB", "ADR-DEP-002: RDS Single-AZ free tier"],
  "riesgos_identificados": ["RISK-DEP-001: EC2 t3.micro CPU credits agotados bajo carga", "RISK-DEP-002: RDS 20GB se llena en 6 meses"],
  "preguntas_para_usuario": ["¿Compramos dominio propio o usamos subdominio Vercel?", "¿Backup cross-region o mismo region?"],
  "proxima_accion_recomendada": "Escribir ec2-userdata.sh probado en VM local",
  "pendientes": [],
  "retrospectiva": {
    "aprendizajes": ["..."],
    "mejoras_para_proxima": ["..."],
    "metricas": { "tokens_usados_estimados": 0, "tiempo_real_minutos": 0, "archivos_generados": 0, "lineas_codigo_documentacion": 0, "decisiones_tomadas": 0, "riesgos_identificados": 0, "preguntas_al_usuario": 0 },
    "blockers": ["..."],
    "sugerencias_orquestador": ["..."]
  }
}
```""",
    
    "ci-cd": """## FORMATO RESPUESTA COMPLETO
```json
{
  "agente": "ci-cd",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["docs/ci-cd/pipeline-overview.md", "docs/ci-cd/secrets-management.md"],
  "contenido_archivos": {
    "docs/ci-cd/pipeline-overview.md": "# Contenido completo del archivo 1...",
    "docs/ci-cd/secrets-management.md": "# Contenido completo del archivo 2..."
  },
  "decisiones_tomadas": ["ADR-CICD-001: GHCR para imágenes", "ADR-CICD-002: Trivy + CodeQL gratis"],
  "riesgos_identificados": ["RISK-CICD-001: Secrets en logs si falla build", "RISK-CICD-002: Deploy manual bottleneck"],
  "preguntas_para_usuario": ["¿Self-hosted runner en EC2 para ahorrar minutos?", "¿Semantic versioning automático o tags manuales?"],
  "proxima_accion_recomendada": "Configurar Dependabot + auto-merge para patch/minor",
  "pendientes": [],
  "retrospectiva": {
    "aprendizajes": ["..."],
    "mejoras_para_proxima": ["..."],
    "metricas": { "tokens_usados_estimados": 0, "tiempo_real_minutos": 0, "archivos_generados": 0, "lineas_codigo_documentacion": 0, "decisiones_tomadas": 0, "riesgos_identificados": 0, "preguntas_al_usuario": 0 },
    "blockers": ["..."],
    "sugerencias_orquestador": ["..."]
  }
}
```""",
    
    "api": """## FORMATO RESPUESTA COMPLETO
```json
{
  "agente": "api",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["spec/openapi.yaml", "docs/api/changelog.md"],
  "contenido_archivos": {
    "spec/openapi.yaml": "# Contenido completo del archivo 1...",
    "docs/api/changelog.md": "# Contenido completo del archivo 2..."
  },
  "decisiones_tomadas": ["ADR-API-001: Versioning por URL path /v1/", "ADR-API-002: ProblemDetails RFC 9457"],
  "riesgos_identificados": ["RISK-API-001: Breaking change sin versionar rompe clientes"],
  "preguntas_para_usuario": ["¿Deprecamos endpoints viejos o mantenemos ambos?"],
  "proxima_accion_recomendada": "Agregar webhooks MercadoPago/Toque a openapi.yaml",
  "pendientes": [],
  "retrospectiva": {
    "aprendizajes": ["..."],
    "mejoras_para_proxima": ["..."],
    "metricas": { "tokens_usados_estimados": 0, "tiempo_real_minutos": 0, "archivos_generados": 0, "lineas_codigo_documentacion": 0, "decisiones_tomadas": 0, "riesgos_identificados": 0, "preguntas_al_usuario": 0 },
    "blockers": ["..."],
    "sugerencias_orquestador": ["..."]
  }
}
```""",
}

def fix_file(agent_name: str, proper_ending: str):
    file_path = AGENTES_DIR / f"{agent_name}.md"
    content = file_path.read_text(encoding="utf-8")
    
    # Encontrar donde termina el contenido real (antes de cualquier apéndice)
    # Buscar marcadores de template appendix
    cut_markers = [
        "# SECCIONES OBLIGATORIAS PARA TODOS LOS AGENTES",
        "## EJEMPLO COMPLETO",
        "## COMANDO PARA APLICAR A TODOS LOS AGENTES",
        "> **Nota**: El agente `orquestador.md` NO necesita",
    ]
    
    cut_pos = len(content)
    for marker in ["# SECCIONES OBLIGATORIAS", "## EJEMPLO COMPLETO", "## COMANDO PARA APLICAR", "> **Nota**: El agente"]:
        idx = content.find(marker)
        if idx != -1 and idx < len(content):
            content = content[:content.rfind("\n", 0, idx)].rstrip() + "\n"
            break
    
    # Asegurar que termina con el ending correcto
    if agent_name in PROPER_ENDINGS:
        content = content.rstrip() + "\n\n" + PROPER_ENDINGS[agent_name] + "\n"
    
    file_path.write_text(content, encoding="utf-8")
    print(f"[FIXED] {agent_name}")

def main():
    AGENTES_DIR = Path(r"C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore\.agentes")
    
    # Fix específicos
    fix_file("patrones", PROPER_ENDINGS["patrones"])
    fix_file("despliegue", PROPER_ENDINGS["despliegue"])
    fix_file("ci-cd", PROPER_ENDINGS["ci-cd"])
    fix_file("api", PROPER_ENDINGS["api"])
    fix_file("afip", None)  # Solo limpiar placeholders
    
    # Verificar todos
    print("\n=== Verificación final ===")
    for agente in ["orquestador","arquitectura","seguridad","patrones","requisitos","validacion","ciclo-vida","afip","stitch","despliegue","ci-cd","api",
              "learning_jefe","learning_conceptos","learning_checklist","lang-csharp","lang-sql","lang-js","lang-http","lang-testing"]:
        file_path = AGENTES_DIR / f"{agente}.md"
        content = file_path.read_text(encoding="utf-8")
        
        has_ph = any(p in content for p in ['{{MODELO}}','{{TEMP}}','{{MAX_TOKENS}}','{{ESFUERZO}}','{{BUDGET}}','{{TIMEOUT}}'])
        dupes = len(re.findall(r'## MODELO Y ESFUERZO', content)) > 1
        has_app = "EJEMPLO COMPLETO" in content or "COMANDO PARA APLICAR" in content or "SECCIONES OBLIGATORIAS" in content
        
        if has_ph:
            print(f"FAIL {a}: placeholders")
        elif len(re.findall(r'## MODELO Y ESFUERZO', content)) > 1:
            print(f"FAIL {agente}: duplicados")
        elif "EJEMPLO COMPLETO" in content or "COMANDO PARA APLICAR" in content or "SECCIONES OBLIGATORIAS" in content:
            print(f"FAIL {agente}: apendice")
        else:
            print(f"OK {agente}: Limpio")

if __name__ == "__main__":
    main()