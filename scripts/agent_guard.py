#!/usr/bin/env python3
"""Guardia de archivos para agentes (nemotron, codex, gemini).

Un agente solo puede cambiar los archivos que le habilitás con --allow.
Cualquier otro cambio se deshace solo:
  - archivo modificado o borrado -> se restaura desde la foto inicial
  - archivo nuevo                -> se mueve a logs/guard/<tarea>/cuarentena/

Uso (desde la raíz del repo):
  python scripts/agent_guard.py run --task p5i \
      --allow "src/Api/Features/Ventas/*" --allow "docs/build/LOG.md" \
      --cmd 'opencode run ... > logs/agents/p5i.out 2>&1'
  python scripts/agent_guard.py snapshot baseline   # foto del estado bueno
  python scripts/agent_guard.py check baseline      # ¿qué cambió desde la foto?
  python scripts/agent_guard.py check baseline --restore
  python scripts/agent_guard.py status              # guardias activas

Patrones: fnmatch con rutas tipo "src/Api/x.cs"; el * también cruza carpetas.
Archivos PROTEGIDOS (csproj, sln, .github, .gitignore, CLAUDE.md, ESTADO.md)
solo se habilitan con --allow-protected. Este script no se habilita nunca.
Solo se vigilan los archivos que ve git (se ignora bin/, obj/, logs/, etc.).
"""
import argparse
import fnmatch
import hashlib
import json
import shutil
import subprocess
import sys
import time
from datetime import datetime
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
GUARD = ROOT / "logs" / "guard"
ACTIVE = GUARD / "active.json"
NEVER = ["scripts/agent_guard.py"]
PROTECTED = ["*.csproj", "*.sln", ".github/*", ".gitignore", "CLAUDE.md",
             "docs/build/ESTADO.md", "Directory.*.props", "global.json"]


def now():
    return datetime.now().strftime("%Y-%m-%d %H:%M:%S")


def files():
    out = subprocess.run(["git", "ls-files", "-co", "--exclude-standard", "-z"],
                         cwd=ROOT, capture_output=True, check=True).stdout
    return sorted({p for p in out.decode("utf-8").split("\0") if p and (ROOT / p).is_file()})


def sha(p):
    return hashlib.sha256((ROOT / p).read_bytes()).hexdigest()


def match(p, pats):
    return any(fnmatch.fnmatchcase(p, x) for x in pats)


def permitted(p, allow, prot):
    if match(p, NEVER):
        return False
    if match(p, PROTECTED):
        return match(p, prot)
    return match(p, allow) or match(p, prot)


def refresh(man, snap, p):
    """Acepta el estado actual de p como bueno (lo copia a la foto)."""
    src, dst = ROOT / p, snap / "files" / p
    if src.is_file():
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(src, dst)
        st = src.stat()
        man[p] = {"h": sha(p), "m": st.st_mtime_ns, "s": st.st_size}
    else:
        man.pop(p, None)
        dst.unlink(missing_ok=True)


def take_snapshot(snap):
    if snap.exists():
        shutil.rmtree(snap)
    (snap / "files").mkdir(parents=True)
    man = {}
    for p in files():
        refresh(man, snap, p)
    save_manifest(snap, man)
    return man


def save_manifest(snap, man):
    (snap / "manifest.json").write_text(json.dumps(man), encoding="utf-8")


def load_manifest(snap):
    f = snap / "manifest.json"
    if not f.is_file():
        sys.exit(f"No existe la foto {snap}. Sacala con: snapshot <nombre>")
    return json.loads(f.read_text(encoding="utf-8"))


def changes(man):
    out = []
    for p, e in man.items():
        f = ROOT / p
        if not f.is_file():
            out.append(("borrado", p))
            continue
        st = f.stat()
        if st.st_mtime_ns == e["m"] and st.st_size == e["s"]:
            continue
        if sha(p) != e["h"]:
            out.append(("modificado", p))
        else:
            e["m"] = st.st_mtime_ns  # mismo contenido, solo cambió la fecha
    for p in set(files()) - man.keys():
        out.append(("nuevo", p))
    return out


def undo(kind, p, snap, qdir):
    if kind == "nuevo":
        dst = qdir / p
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.move(str(ROOT / p), str(dst))
    else:
        (ROOT / p).parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(snap / "files" / p, ROOT / p)


def load_active():
    try:
        return json.loads(ACTIVE.read_text(encoding="utf-8"))
    except Exception:
        return {}


def save_active(a):
    GUARD.mkdir(parents=True, exist_ok=True)
    ACTIVE.write_text(json.dumps(a, indent=1, ensure_ascii=False), encoding="utf-8")


def sweep(task, man, snap, allow, prot, qdir, log):
    others = [v for k, v in load_active().items() if k != task]
    n = 0
    for kind, p in changes(man):
        if permitted(p, allow, prot) or any(permitted(p, o["allow"], o["prot"]) for o in others):
            refresh(man, snap, p)  # cambio legítimo (propio o de otra guardia activa)
            continue
        undo(kind, p, snap, qdir)
        n += 1
        msg = f"{now()} VIOLACION {task}: {kind} {p} -> " + ("cuarentena" if kind == "nuevo" else "restaurado")
        print(msg, flush=True)
        log.write(msg + "\n")
        log.flush()
    return n


def cmd_run(a):
    allow, prot = a.allow or [], a.allow_protected or []
    if not allow and not prot:
        sys.exit("Falta al menos un --allow")
    tdir = GUARD / a.task
    snap = tdir / "snap"
    qdir = tdir / ("cuarentena-" + datetime.now().strftime("%Y%m%d-%H%M%S"))
    act = load_active()
    act[a.task] = {"allow": allow, "prot": prot, "inicio": now()}
    save_active(act)
    GUARD.mkdir(parents=True, exist_ok=True)
    viol, code = 0, 1
    with open(GUARD / f"{a.task}.log", "a", encoding="utf-8") as log:
        log.write(f"{now()} INICIO {a.task} allow={allow} prot={prot}\n")
        try:
            man = take_snapshot(snap)
            proc = subprocess.Popen(["sh", "-c", a.cmd], cwd=ROOT)
            while True:
                done = proc.poll() is not None
                viol += sweep(a.task, man, snap, allow, prot, qdir, log)
                if done:
                    break
                time.sleep(a.every)
            code = proc.returncode
        finally:
            act = load_active()
            act.pop(a.task, None)
            save_active(act)
            msg = f"{now()} FIN {a.task}: exit={code} violaciones={viol}"
            print("GUARDIA " + msg, flush=True)
            log.write(msg + "\n")
    sys.exit(3 if viol and code == 0 else code)


def cmd_snapshot(a):
    man = take_snapshot(GUARD / a.name / "snap")
    print(f"Foto '{a.name}': {len(man)} archivos")


def cmd_check(a):
    snap = GUARD / a.name / "snap"
    man = load_manifest(snap)
    ch = changes(man)
    qdir = GUARD / a.name / ("cuarentena-" + datetime.now().strftime("%Y%m%d-%H%M%S"))
    for kind, p in ch:
        print(f"{kind:10} {p}")
        if a.restore:
            undo(kind, p, snap, qdir)
    print(f"{len(ch)} cambios desde la foto '{a.name}'" + (" (restaurados)" if a.restore and ch else ""))
    sys.exit(1 if ch and not a.restore else 0)


def cmd_status(_):
    act = load_active()
    print(json.dumps(act, indent=1, ensure_ascii=False) if act else "Sin guardias activas")


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="op", required=True)
    r = sub.add_parser("run")
    r.add_argument("--task", required=True)
    r.add_argument("--allow", action="append")
    r.add_argument("--allow-protected", action="append")
    r.add_argument("--cmd", required=True)
    r.add_argument("--every", type=float, default=3.0, help="segundos entre revisiones")
    r.set_defaults(f=cmd_run)
    s = sub.add_parser("snapshot")
    s.add_argument("name")
    s.set_defaults(f=cmd_snapshot)
    c = sub.add_parser("check")
    c.add_argument("name")
    c.add_argument("--restore", action="store_true")
    c.set_defaults(f=cmd_check)
    st = sub.add_parser("status")
    st.set_defaults(f=cmd_status)
    a = ap.parse_args()
    a.f(a)


if __name__ == "__main__":
    main()
