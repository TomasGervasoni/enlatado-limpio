#!/usr/bin/env python3
"""
AGENT WRITE — Wrapper seguro para escritura de archivos por agentes
===================================================================
Este script es la ÚNICA forma en que los agentes deben escribir archivos.
Invoca a agent_guard.py que valida permisos antes de escribir.

Uso desde el orquestador:
    python scripts/agent_write.py <agente> <archivo_destino> -- <contenido>
    python scripts/agent_write.py <agente> <archivo_destino> < archivo.txt
    echo "contenido" | python scripts/agent_write.py <agente> <archivo_destino>

El agente NUNCA debe hacer `open().write()` directo ni `cat > archivo`.
SIEMPRE debe pasar por este wrapper.
"""

import json
import subprocess
import sys
from pathlib import Path

def main():
    if len(sys.argv) < 3:
        print(json.dumps({
            "error": "Uso: python agent_write.py <agente> <archivo_destino> [-- <contenido>]",
            "nota": "Si no pasas -- <contenido>, se lee de stdin",
            "ejemplos": [
                "python agent_write.py arquitectura docs/arquitectura/adr-001.md -- \"# ADR...\"",
                "cat mi_doc.md | python agent_write.py seguridad docs/seguridad/threat-model.md",
                "echo 'hola' | python agent_write.py stitch docs/stitch/prompt.md"
            ]
        }, indent=2, ensure_ascii=False), file=sys.stderr)
        sys.exit(2)

    agent = sys.argv[1]
    target_file = sys.argv[2]

    # Determinar contenido
    if len(sys.argv) >= 5 and sys.argv[3] == "--":
        # Contenido pasado como argumento (todo lo después de --)
        content = " ".join(sys.argv[4:])
    else:
        # Leer de stdin
        content = sys.stdin.read()

    if not content:
        print(json.dumps({
            "allowed": False,
            "agent": agent,
            "path": target_file,
            "reason": "Contenido vacío (stdin vacío o argumento faltante)"
        }, ensure_ascii=False), file=sys.stderr)
        sys.exit(1)

    # Invocar al guard
    guard_script = Path(__file__).parent / "agent_guard.py"
    result = subprocess.run(
        [sys.executable, str(guard_script), agent, target_file, content],
        capture_output=True,
        text=True,
        timeout=30
    )

    # Reenviar stdout/stderr y exit code
    if result.stdout:
        print(result.stdout, end="")
    if result.stderr:
        print(result.stderr, file=sys.stderr, end="")

    sys.exit(result.returncode)


if __name__ == "__main__":
    main()