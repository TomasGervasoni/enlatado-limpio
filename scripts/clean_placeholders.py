#!/usr/bin/env python3
"""
Limpieza agresiva: elimina TODOS los bloques con placeholders {{...}} 
y secciones duplicadas de MODELO Y ESFUERZO.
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
    
    # 1. Eliminar TODOS los bloques ```markdown ... ``` que contengan {{...}}
    # Patrón: ```markdown\n ... {{...}} ... ```
    content = re.sub(r'```markdown\n.*?\{\{.*?\}\}.*?\n```', '', content, flags=re.DOTALL)
    
    # 2. Eliminar TODOS los bloques ``` ... ``` que contengan {{...}}
    content = re.sub(r'```\n.*?\{\{.*?\}\}.*?\n```', '', content, flags=re.DOTALL)
    
    # 3. Eliminar líneas que contengan {{MODELO}}, {{TEMP}}, {{MAX_TOKENS}}, {{ESFUERZO}}, {{BUDGET}}, {{TIMEOUT}}
    lines = content.split('\n')
    cleaned_lines = []
    for line in lines:
        if not any(p in line for p in ['{{MODELO}}', '{{TEMP}}', '{{MAX_TOKENS}}', '{{ESFUERZO}}', '{{BUDGET}}', '{{TIMEOUT}}', '{{BUDGET}}']):
            cleaned_lines.append(line)
    content = '\n'.join(cleaned_lines)
    
    # 4. Eliminar secciones duplicadas de MODELO Y ESFUERZO (mantener solo la primera)
    # Buscar todas las ocurrencias de "## MODELO Y ESFUERZO"
    matches = list(re.finditer(r'## MODELO Y ESFUERZO', content))
    if len(matches) > 1:
        # Mantener solo la primera, eliminar las demás
        first_end = matches[0].end()
        # Encontrar dónde termina la primera sección (próximo ## o EOF)
        next_section = content.find('\n## ', first_end)
        if next_section == -1:
            next_section = len(content)
        
        # Reconstruir: todo antes de la segunda ocurrencia + todo después de la segunda sección
        second_start = matches[1].start()
        second_section_end = content.find('\n## ', second_start)
        if second_section_end == -1:
            second_section_end = len(content)
        
        content = content[:second_start] + content[second_section_end:]
    
    # 5. Limpiar líneas vacías múltiples (más de 2 seguidas)
    content = re.sub(r'\n{3,}', '\n\n', content)
    
    if content != original:
        file_path.write_text(content, encoding="utf-8")
        print(f"[CLEAN] {agent_name}: Placeholders y duplicados eliminados")
        return True
    else:
        print(f"[SKIP] {agent_name}: Sin cambios")
        return False

def main():
    AGENTES_DIR = Path(r"C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore\.agentes")
    
    agentes = [
        "orquestador", "arquitectura", "seguridad", "patrones", "requisitos", 
        "validacion", "ciclo-vida", "afip", "stitch", "despliegue", "ci-cd", "api",
        "learning_jefe", "learning_conceptos", "learning_checklist",
        "lang-csharp", "lang-sql", "lang-js", "lang-http", "lang-testing"
    ]
    
    print("=== Limpieza agresiva de placeholders ===\n")
    for agente in agentes:
        clean_agent(agente)
    
    print("\n=== Verificación final ===")
    for agente in agentes:
        file_path = AGENTES_DIR / f"{agente}.md"
        content = file_path.read_text(encoding="utf-8")
        
        has_placeholder = any(p in content for p in ['{{MODELO}}', '{{TEMP}}', '{{MAX_TOKENS}}', '{{ESFUERZO}}', '{{BUDGET}}', '{{TIMEOUT}}'])
        duplicates = len(re.findall(r'## MODELO Y ESFUERZO', content)) > 1
        
        if has_placeholder:
            print(f"[FAIL] {agente}: Aún tiene placeholders")
        elif duplicates:
            print(f"[FAIL] {agente}: Duplicados MODELO Y ESFUERZO")
        else:
            print(f"[OK] {agente}: Limpio")

if __name__ == "__main__":
    main()