#!/usr/bin/env python3
"""
Limpieza final simple: elimina apéndice template y placeholders.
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
    
    # 1. Cortar en marcadores de apéndice template
    cut_markers = [
        "# SECCIONES OBLIGATORIAS PARA TODOS LOS AGENTES",
        "## EJEMPLO COMPLETO",
        "## COMANDO PARA APLICAR A TODOS LOS AGENTES",
        "> **Nota**: El agente `orquestador.md` NO necesita",
    ]
    
    cut_pos = len(content)
    for marker in ["# SECCIONES OBLIGATORIAS", "## EJEMPLO COMPLETO", "## COMANDO PARA APLICAR", "> **Nota**: El agente"]:
        idx = content.find(marker)
        if idx != -1 and idx < cut_pos:
            cut_pos = idx
    
    content = content[:cut_pos].rstrip() + "\n"
    
    # 2. Eliminar placeholders en code blocks
    content = re.sub(r'```markdown\n.*?\{\{.*?\}\}.*?\n```', '', content, flags=re.DOTALL)
    content = re.sub(r'```\n.*?\{\{.*?\}\}.*?\n```', '', content, flags=re.DOTALL)
    
    # 3. Eliminar líneas con placeholders
    lines = content.split('\n')
    cleaned = [l for l in lines if not any(p in l for p in ['{{MODELO}}', '{{TEMP}}', '{{MAX_TOKENS}}', '{{ESFUERZO}}', '{{BUDGET}}', '{{TIMEOUT}}'])]
    content = '\n'.join(cleaned)
    
    # 4. Eliminar duplicados de MODELO Y ESFUERZO (mantener solo el primero)
    matches = list(re.finditer(r'## MODELO Y ESFUERZO', content))
    if len(matches) > 1:
        second_start = matches[1].start()
        second_end = content.find('\n## ', second_start)
        if second_end == -1:
            second_end = len(content)
        content = content[:second_start] + content[second_end:]
    
    # 5. Limpiar líneas vacías múltiples
    content = re.sub(r'\n{3,}', '\n\n', content)
    
    # 6. Asegurar que termina con newline
    content = content.rstrip() + "\n"
    
    if content != original:
        file_path = Path(r"C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore\.agentes") / f"{agent_name}.md"
        file_path.write_text(content, encoding="utf-8")
        print(f"[CLEAN] {agent_name}")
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
    
    print("=== Limpieza final ===\n")
    for agente in agentes:
        file_path = AGENTES_DIR / f"{agente}.md"
        content = file_path.read_text(encoding="utf-8")
        original = content
        
        # Aplicar limpieza
        # 1. Cortar en marcadores de apéndice template
        cut_markers = [
            "# SECCIONES OBLIGATORIAS PARA TODOS LOS AGENTES",
            "## EJEMPLO COMPLETO",
            "## COMANDO PARA APLICAR A TODOS LOS AGENTES",
            "> **Nota**: El agente `orquestador.md` NO necesita",
        ]
        
        cut_pos = len(content)
        for marker in ["# SECCIONES OBLIGATORIAS", "## EJEMPLO COMPLETO", "## COMANDO PARA APLICAR", "> **Nota**: El agente"]:
            idx = content.find(marker)
            if idx != -1 and idx < cut_pos:
                cut_pos = idx
        
        content = content[:cut_pos].rstrip() + "\n"
        
        # 2. Eliminar placeholders en code blocks
        content = re.sub(r'```markdown\n.*?\{\{.*?\}\}.*?\n```', '', content, flags=re.DOTALL)
        content = re.sub(r'```\n.*?\{\{.*?\}\}.*?\n```', '', content, flags=re.DOTALL)
        
        # 3. Eliminar líneas con placeholders
        lines = content.split('\n')
        cleaned = [l for l in lines if not any(p in l for p in ['{{MODELO}}', '{{TEMP}}', '{{MAX_TOKENS}}', '{{ESFUERZO}}', '{{BUDGET}}', '{{TIMEOUT}}'])]
        content = '\n'.join(cleaned)
        
        # 4. Eliminar duplicados de MODELO Y ESFUERZO
        matches = list(re.finditer(r'## MODELO Y ESFUERZO', content))
        if len(matches) > 1:
            second_start = matches[1].start()
            second_end = content.find('\n## ', second_start)
            if second_end == -1:
                second_end = len(content)
            content = content[:second_start] + content[second_end:]
        
        # 5. Limpiar líneas vacías múltiples
        content = re.sub(r'\n{3,}', '\n\n', content)
        
        # 6. Asegurar que termina con newline
        content = content.rstrip() + "\n"
        
        file_path = Path(r"C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore\.agentes") / f"{agente}.md"
        file_path.write_text(content, encoding="utf-8")
        print(f"[CLEAN] {agente}")
    
    print("\n=== Verificación final ===")
    for agente in ["orquestador","arquitectura","seguridad","patrones","requisitos","validacion","ciclo-vida","afip","stitch","despliegue","ci-cd","api",
              "learning_jefe","learning_conceptos","learning_checklist","lang-csharp","lang-sql","lang-js","lang-http","lang-testing"]:
        file_path = Path(r"C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore\.agentes") / f"{agente}.md"
        content = file_path.read_text(encoding="utf-8")
        
        has_ph = any(p in content for p in ['{{MODELO}}','{{TEMP}}','{{MAX_TOKENS}}','{{ESFUERZO}}','{{BUDGET}}','{{TIMEOUT}}'])
        dupes = len(re.findall(r'## MODELO Y ESFUERZO', content)) > 1
        has_app = "EJEMPLO COMPLETO" in content or "COMANDO PARA APLICAR" in content or "SECCIONES OBLIGATORIAS" in content
        
        if has_ph:
            print(f"FAIL {agente}: placeholders")
        elif len(re.findall(r'## MODELO Y ESFUERZO', content)) > 1:
            print(f"FAIL {agente}: duplicados")
        elif "EJEMPLO COMPLETO" in content or "COMANDO PARA APLICAR" in content or "SECCIONES OBLIGATORIAS" in content:
            print(f"FAIL {agente}: apendice")
        else:
            print(f"OK {agente}: Limpio")

if __name__ == "__main__":
    import re
    main()