#!/usr/bin/env python3
"""
Elimina el apéndice del template que se agregó al final de cada agent.
"""

from pathlib import Path
import re

AGENTES_DIR = Path(r"C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore\.agentes")

AGENTES = [
    "orquestador", "arquitectura", "seguridad", "patrones", "requisitos", 
    "validacion", "ciclo-vida", "afip", "stitch", "despliegue", "ci-cd", "api",
    "learning_jefe", "learning_conceptos", "learning_checklist",
    "lang-csharp", "lang-sql", "lang-js", "lang-http", "lang-testing"
]

def clean_agent(agent_name: str):
    file_path = AGENTES_DIR / f"{agent_name}.md"
    content = file_path.read_text(encoding="utf-8")
    original = content
    
    # Buscar marcadores del apéndice del template
    markers = [
        "## EJEMPLO COMPLETO: Cómo queda en `.agentes/arquitectura.md`",
        "## COMANDO PARA APLICAR A TODOS LOS AGENTES (PowerShell)",
        "> **Nota**: El agente `orquestador.md` NO necesita estas secciones",
        "## FORMATO RESPUESTA\n```json\n{\n  \"agente\": \"",  # El ejemplo de formato respuesta al final
    ]
    
    cut_pos = len(content)
    for marker in markers:
        idx = content.find(marker)
        if idx != -1 and idx < cut_pos:
            cut_pos = idx
    
    if cut_pos < len(content):
        content = content[:cut_pos].rstrip() + "\n"
        file_path.write_text(content, encoding="utf-8")
        print(f"[TRIM] {agent_name}: Apéndice template eliminado")
        return True
    
    print(f"[SKIP] {agent_name}: Sin apéndice")
    return False

def fix_patrones_duplicado():
    """Fix específico para patrones.md que tiene MODELO Y ESFUERZO duplicado al final"""
    file_path = AGENTES_DIR / "patrones.md"
    content = file_path.read_text(encoding="utf-8")
    
    # Buscar la segunda ocurrencia de MODELO Y ESFUERZO que está al final
    matches = list(re.finditer(r'## MODELO Y ESFUERZO', content))
    if len(matches) >= 2:
        # Eliminar todo desde la segunda ocurrencia
        second_start = matches[1].start()
        content = content[:second_start].rstrip() + "\n"
        file_path.write_text(content, encoding="utf-8")
        print("[FIX] patrones: Duplicado MODELO Y ESFUERZO final eliminado")
        return True
    return False

def main():
    AGENTES_DIR = Path(r"C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore\.agentes")
    
    agentes = [
        "orquestador", "arquitectura", "seguridad", "patrones", "requisitos", 
        "validacion", "ciclo-vida", "afip", "stitch", "despliegue", "ci-cd", "api",
        "learning_jefe", "learning_conceptos", "learning_checklist",
        "lang-csharp", "lang-sql", "lang-js", "lang-http", "lang-testing"
    ]
    
    print("=== Eliminando apéndice de template ===\n")
    for agente in agentes:
        clean_agent(agente)
    
    # Fix específico para patrones
    fix_patrones_duplicado()
    
    print("\n=== Verificación final ===")
    for agente in agentes:
        file_path = AGENTES_DIR / f"{agent_name}.md"
        content = file_path.read_text(encoding="utf-8")
        
        has_placeholder = any(p in content for p in ['{{MODELO}}', '{{TEMP}}', '{{MAX_TOKENS}}', '{{ESFUERZO}}', '{{BUDGET}}', '{{TIMEOUT}}'])
        duplicates = len(re.findall(r'## MODELO Y ESFUERZO', content)) > 1
        has_appendix = "EJEMPLO COMPLETO" in content or "COMANDO PARA APLICAR" in content
        
        if has_placeholder:
            print(f"[FAIL] {agente}: Aún tiene placeholders")
        elif duplicates:
            print(f"[FAIL] {agente}: Duplicados MODELO Y ESFUERZO")
        elif has_appendix:
            print(f"[FAIL] {agente}: Tiene apéndice template")
        else:
            print(f"[OK] {agente}: Limpio")

if __name__ == "__main__":
    import re
    main()