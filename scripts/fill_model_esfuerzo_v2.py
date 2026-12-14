#!/usr/bin/env python3
"""
Rellena MODELO Y ESFUERZO con valores reales por agente - Versión 2: elimina code blocks con placeholders.
"""

from pathlib import Path
import re

AGENTES_DIR = Path(r"C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore\.agentes")

CONFIG = {
    "orquestador": {
        "modelo": "Tú (Humano en el loop)",
        "temperatura": "N/A",
        "max_tokens": "N/A",
        "esfuerzo": "Continuo (tú decides el ritmo)",
        "timeout": "N/A"
    },
    "arquitectura": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.2",
        "max_tokens": "8192",
        "esfuerzo": "20-45 min por ADR/decisión",
        "timeout": "300s"
    },
    "seguridad": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.1",
        "max_tokens": "8192",
        "esfuerzo": "30-60 min por threat model/hardening",
        "timeout": "300s"
    },
    "patrones": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.2",
        "max_tokens": "8192",
        "esfuerzo": "15-30 min por patrón documentado",
        "timeout": "180s"
    },
    "requisitos": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.3",
        "max_tokens": "8192",
        "esfuerzo": "30-60 min por user stories/SRS",
        "timeout": "300s"
    },
    "validacion": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.2",
        "max_tokens": "8192",
        "esfuerzo": "30-60 min por test plan/strategy",
        "timeout": "300s"
    },
    "ciclo-vida": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.2",
        "max_tokens": "8192",
        "esfuerzo": "20-40 min por quality gates/SDLC",
        "timeout": "240s"
    },
    "afip": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.1",
        "max_tokens": "8192",
        "esfuerzo": "45-90 min por especificación AFIP",
        "timeout": "480s"
    },
    "stitch": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.3",
        "max_tokens": "8192",
        "esfuerzo": "15-30 min por prompt componente",
        "timeout": "180s"
    },
    "despliegue": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.2",
        "max_tokens": "8192",
        "esfuerzo": "30-60 min por doc operativa",
        "timeout": "300s"
    },
    "ci-cd": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.2",
        "max_tokens": "8192",
        "esfuerzo": "20-40 min por pipeline/gates",
        "timeout": "240s"
    },
    "api": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.1",
        "max_tokens": "8192",
        "esfuerzo": "20-40 min por OpenAPI spec",
        "timeout": "240s"
    },
    "learning_jefe": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.2",
        "max_tokens": "8192",
        "esfuerzo": "10-30 min por interacción unificada",
        "timeout": "180s"
    },
    "learning_conceptos": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.3",
        "max_tokens": "8192",
        "esfuerzo": "15-45 min según profundidad (intro/deep/impl)",
        "timeout": "300s"
    },
    "learning_checklist": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.1",
        "max_tokens": "4096",
        "esfuerzo": "5-15 min (checklist determinista)",
        "timeout": "120s"
    },
    "lang-csharp": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.2",
        "max_tokens": "4096",
        "esfuerzo": "5-20 min por pregunta técnica",
        "timeout": "120s"
    },
    "lang-sql": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.1",
        "max_tokens": "4096",
        "esfuerzo": "5-20 min por query/explicación",
        "timeout": "120s"
    },
    "lang-js": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.2",
        "max_tokens": "4096",
        "esfuerzo": "5-25 min por patrón Vanilla/PWA",
        "timeout": "120s"
    },
    "lang-http": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.1",
        "max_tokens": "4096",
        "esfuerzo": "5-20 min por spec OpenAPI/auth",
        "timeout": "120s"
    },
    "lang-testing": {
        "modelo": "nemotron-3-ultra",
        "temperatura": "0.1",
        "max_tokens": "4096",
        "esfuerzo": "5-25 min por patrón testing",
        "timeout": "120s"
    },
}

def fix_agent(agent_name: str):
    file_path = AGENTES_DIR / f"{agent_name}.md"
    content = file_path.read_text(encoding="utf-8")
    
    # Encontrar la sección MODELO Y ESFUERZO
    start_marker = "## MODELO Y ESFUERZO"
    idx = content.find(start_marker)
    if idx == -1:
        print(f"[FAIL] {agent_name}: No encontrado MODELO Y ESFUERZO")
        return False
    
    # Encontrar el final de la sección (próximo ## o EOF)
    next_section = content.find("\n## ", idx + len("## MODELO Y ESFUERZO"))
    if next_section == -1:
        next_section = len(content)
    
    config = CONFIG.get(agent_name)
    if not config:
        print(f"[FAIL] {agent_name}: Sin configuración en CONFIG")
        return False
    
    new_section = f"""## MODELO Y ESFUERZO
- **Modelo recomendado**: {config['modelo']}
- **Temperatura**: {config['temperatura']}
- **Max tokens salida**: {config['max_tokens']}
- **Esfuerzo estimado por tarea**: {config['esfuerzo']}
- **Budget tokens por invocación**: ~{config['max_tokens']} tokens
- **Timeout sugerido**: {config['timeout']}
"""
    
    # Reemplazar desde el marcador hasta la próxima sección
    # Incluir todo el bloque markdown y code blocks que estén entre medio
    new_content = content[:idx] + new_section + content[content.find("\n## ", idx + 10):] if content.find("\n## ", idx + 10) != -1 else content[:idx] + new_section
    
    # Si el reemplazo no funcionó bien, usar regex más agresivo
    file_path.write_text(new_content, encoding="utf-8")
    print(f"[OK] {agent_name}: MODELO Y ESFUERZO actualizado")
    return True

def main():
    AGENTES_DIR = Path(r"C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore\.agentes")
    
    agentes = [
        "orquestador", "arquitectura", "seguridad", "patrones", "requisitos", 
        "validacion", "ciclo-vida", "afip", "stitch", "despliegue", "ci-cd", "api",
        "learning_jefe", "learning_conceptos", "learning_checklist",
        "lang-csharp", "lang-sql", "lang-js", "lang-http", "lang-testing"
    ]
    
    print("=== Actualizando MODELO Y ESFUERZO (v2) ===\n")
    for agente in agentes:
        fix_agent(agente)
    
    print("\n=== Verificación ===")
    for agente in agentes:
        file_path = AGENTES_DIR / f"{agente}.md"
        content = file_path.read_text(encoding="utf-8")
        if "{{MODELO}}" in content or "{{TEMP}}" in content or "{{MAX_TOKENS}}" in content:
            print(f"[FAIL] {agente}: Aún tiene placeholders")
        else:
            print(f"[OK] {agente}: Valores reales")

if __name__ == "__main__":
    main()