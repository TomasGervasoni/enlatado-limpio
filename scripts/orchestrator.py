#!/usr/bin/env python3
"""
ORQUESTADOR PRINCIPAL — Tomás (Vos)
====================================
Lanza agentes especializados via `opencode run -p` y valida sus outputs.
Los agentes NO escriben archivos directamente: devuelven JSON con
`archivos_modificados` y el orquestador usa `agent_write.py` para
persistirlos de forma segura (con validación de permisos).
"""

import json
import subprocess
import sys
from pathlib import Path
from datetime import datetime

AGENTES_DIR = Path(".agentes")
DOCS_DIR = Path("docs")
SCRIPTS_DIR = Path("scripts")

def run_agent(agent_name: str, task: str) -> dict:
    """Lanza claude -p con el system prompt del agente y captura output JSON."""
    agent_file = AGENTES_DIR / f"{agent_name}.md"
    if not agent_file.exists():
        return {"error": f"Agente {agent_name} no encontrado en {agent_file}"}

    system_prompt = agent_file.read_text(encoding="utf-8")

    full_prompt = f"""{system_prompt}

## TAREA ACTUAL
{task}

## CONTEXTO ADICIONAL
- Fecha: {datetime.now().isoformat()}
- Directorio trabajo: {Path.cwd()}
- Spec principal: ECOMMERCE-ENLATADO-SPEC.md (leer completo)
- REGLAS DE ESCRITURA: 
  * NO uses open(), write(), cat, echo, tee para crear archivos
  * En su lugar, devuelve JSON con "archivos_modificados" y "contenido_archivos"
  * El orquestador persistirá usando scripts/agent_write.py (valida permisos)
"""

    cmd = [
        "opencode", "run", full_prompt
    ]

    print(f"[LAUNCH] [{datetime.now().strftime('%H:%M:%S')}] Lanzando agente: {agent_name}")
    print(f"   Tarea: {task[:80]}{'...' if len(task) > 80 else ''}")

    try:
        result = subprocess.run(cmd, capture_output=True, text=True, encoding='utf-8', timeout=300)
    except subprocess.TimeoutExpired:
        return {"error": f"Timeout: agente {agent_name} tardó >5 min"}

    if result.returncode != 0:
        return {
            "error": f"opencode falló (exit {result.returncode})",
            "stderr": result.stderr[-500:] if result.stderr else ""
        }

    # Parsear output JSON del agente
    # Intentar parsear directo primero
    try:
        agent_output = json.loads(result.stdout)
    except json.JSONDecodeError:
        # Buscar JSON en el texto (último bloque JSON válido)
        agent_output = extract_json_from_text(result.stdout)
        if agent_output is None:
            agent_output = {
                "raw_output": result.stdout,
                "stderr": result.stderr,
                "warning": "Output no es JSON válido - revisar manualmente"
            }

    return agent_output


def extract_json_from_text(text: str) -> dict | None:
    """Extrae el último objeto JSON válido de un texto."""
    import re
    # Buscar bloques que parezcan JSON con archivos_modificados
    json_pattern = r'\{[^{}]*"archivos_modificados"[^{}]*\}'
    # Más robusto: buscar desde { hasta } balanceado
    brace_count = 0
    start_idx = -1
    candidates = []
    
    for i, ch in enumerate(text):
        if ch == '{':
            if brace_count == 0:
                start_idx = i
            brace_count += 1
        elif ch == '}':
            if brace_count > 0:
                brace_count -= 1
                if brace_count == 0 and start_idx != -1:
                    candidate = text[start_idx:i+1]
                    try:
                        parsed = json.loads(candidate)
                        if "archivos_modificados" in parsed:
                            candidates.append(parsed)
                    except json.JSONDecodeError:
                        pass
                    start_idx = -1
    
    if candidates:
        return candidates[-1]  # Último JSON válido con archivos_modificados
    return None


def persist_agent_files(agent_name: str, agent_output: dict) -> dict:
    """
    Persiste los archivos que el agente declaró en su output.
    Usa agent_write.py que valida permisos.
    Retorna resumen de qué se escribió y qué falló.
    """
    if "archivos_modificados" not in agent_output:
        return {"persisted": [], "failed": [], "note": "Agente no declaró archivos_modificados"}

    declared = agent_output["archivos_modificados"]
    contents = agent_output.get("contenido_archivos", {})

    if not isinstance(declared, list):
        return {"persisted": [], "failed": [], "error": "archivos_modificados debe ser lista"}

    if not isinstance(contents, dict):
        return {"persisted": [], "failed": [], "error": "contenido_archivos debe ser dict {path: content}"}

    persisted = []
    failed = []

    for filepath in declared:
        if filepath not in contents:
            failed.append({"file": filepath, "reason": "No hay contenido en contenido_archivos"})
            continue

        content = contents[filepath]
        if not isinstance(content, str):
            failed.append({"file": filepath, "reason": "Contenido no es string"})
            continue

        # Llamar a agent_write.py
        write_script = SCRIPTS_DIR / "agent_write.py"
        result = subprocess.run(
            [sys.executable, str(write_script), agent_name, filepath, "--", content],
            capture_output=True,
            text=True,
            timeout=10
        )

        if result.returncode == 0:
            try:
                guard_result = json.loads(result.stdout.strip())
                persisted.append(guard_result)
                print(f"   [OK] {filepath} ({guard_result.get('bytes_written', 0)} bytes)")
            except json.JSONDecodeError:
                persisted.append({"file": filepath, "note": "Escrito pero guard output no parseable"})
        else:
            try:
                guard_result = json.loads(result.stderr.strip())
                failed.append(guard_result)
                print(f"   [FAIL] {filepath}: {guard_result.get('reason', 'Error desconocido')}")
            except json.JSONDecodeError:
                failed.append({"file": filepath, "reason": result.stderr[-200:] or "Error escribiendo"})

    return {"persisted": persisted, "failed": failed}


def main():
    if len(sys.argv) < 3:
        print("Uso: python orchestrator.py <agente> '<tarea>'")
        print("\nAgentes disponibles:")
        for f in sorted(AGENTES_DIR.glob("*.md")):
            print(f"  - {f.stem}")
        print("\nEjemplos:")
        print('  python orchestrator.py arquitectura "Crea ADR-001 Minimal APIs vs Controllers"')
        print('  python orchestrator.py seguridad "Threat model STRIDE para Auth + POS"')
        print('  python orchestrator.py stitch "Prompt para POSKeyboard componente Vanilla JS"')
        print('  python orchestrator.py afip "Matriz comprobantes por responsabilidad IVA"')
        sys.exit(1)

    agent = sys.argv[1]
    task = " ".join(sys.argv[2:])

    print(f"\n{'='*60}")
    print(f"ORQUESTADOR -> Agente: {agent}")
    print(f"{'='*60}")

    # 1. Ejecutar agente
    agent_output = run_agent(agent, task)

    if "error" in agent_output:
        print(f"[ERROR] Error ejecutando agente: {agent_output['error']}")
        sys.exit(1)

    # 2. Mostrar respuesta del agente
    print(f"\n[RESPUESTA] Respuesta del agente ({agent}):")
    print(json.dumps(agent_output, indent=2, ensure_ascii=False)[:2000])

    # 3. Persistir archivos si los declaró
    if "archivos_modificados" in agent_output and agent_output["archivos_modificados"]:
        print(f"\n[PERSIST] Persistiendo {len(agent_output['archivos_modificados'])} archivo(s)...")
        persist_result = persist_agent_files(agent, agent_output)

        print(f"\n[RESUMEN] Resumen persistencia:")
        print(f"   [OK] Exitosos: {len(persist_result['persisted'])}")
        print(f"   [FAIL] Fallidos: {len(persist_result['failed'])}")

        if persist_result['failed']:
            print(f"\n[WARN] Archivos que NO se pudieron escribir (revisa permisos):")
            for f in persist_result['failed']:
                print(f"   - {f.get('file', f.get('path', '?'))}: {f.get('reason', '?')}")

    # 4. Guardar log de la ejecución
    log_entry = {
        "timestamp": datetime.now().isoformat(),
        "agent": agent,
        "task": task,
        "agent_output_keys": list(agent_output.keys()),
        "persisted_count": len(persist_result.get('persisted', [])) if 'persist_result' in locals() else 0,
        "failed_count": len(persist_result.get('failed', [])) if 'persist_result' in locals() else 0
    }

    log_file = Path("logs/orchestrator.log")
    log_file.parent.mkdir(exist_ok=True)
    with log_file.open("a", encoding="utf-8") as f:
        f.write(json.dumps(log_entry, ensure_ascii=False) + "\n")

    print(f"\n[OK] Completado. Log guardado en {log_file}")
    print(f"{'='*60}\n")


if __name__ == "__main__":
    main()