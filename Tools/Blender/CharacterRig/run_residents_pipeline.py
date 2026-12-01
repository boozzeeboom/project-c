# -*- coding: utf-8 -*-
"""Риг + перенос на NPC для набора жителей 05_Residents_EarlyOct (T-CHAR-RES01).

Стадии 1-2 (rebake, decimate) выполняются существующими скриптами:
    rebake_residents_v1.ps1        -> Generated_Models_Rebaked/05_Residents_EarlyOct
    retopo_library.ps1 (--Tag residents --Suffix _RetopoNPC)
                                   -> Generated_Models_Retopo_NPC/05_Residents_EarlyOct
Здесь — только стадии 3-4, потому что у жителей нет готового 40k-рига:

    3. rig_character_v2.py   : <Имя>_Rebaked.fbx      -> <Имя>_Rigged_Humanoid.fbx
    4. transfer_npc_rig.py   : + <Имя>_RetopoNPC.fbx  -> <Имя>_Rigged_NPC_Humanoid.fbx

Использование:
    python Tools/Blender/CharacterRig/run_residents_pipeline.py
    python Tools/Blender/CharacterRig/run_residents_pipeline.py --only Child --force
    python Tools/Blender/CharacterRig/run_residents_pipeline.py --skip-rig
"""

import argparse
import json
import subprocess
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
SET = "05_Residents_EarlyOct"
REBAKED = ROOT / "Assets/Generated_Models_Rebaked" / SET
RETOPO = ROOT / "Assets/Generated_Models_Retopo_NPC" / SET
RIGGED = ROOT / "Assets/Generated_Models_Rigged" / SET
RIGGED_NPC = ROOT / "Assets/Generated_Models_Rigged_NPC" / SET
RIG_SCRIPT = ROOT / "Tools/Blender/CharacterRig/rig_character_v2.py"
TRANSFER_SCRIPT = ROOT / "Tools/Blender/CharacterRig/transfer_npc_rig.py"
RIG_REPORTS = ROOT / "Tools/Blender/CharacterRig/_reports/residents_rig"
TRANSFER_REPORTS = ROOT / "Tools/Blender/CharacterRig/_reports/residents_npc_transfer"
WORK = ROOT / "Tools/Blender/CharacterRig/_work/residents_pipeline"
LOG = WORK / "batch_log.json"
BLENDER = r"W:/SteamLibrary/steamapps/common/Blender/blender.exe"
TIMEOUT = 900


def report_ok(path):
    try:
        return json.loads(Path(path).read_text(encoding="utf-8")).get("status") == "OK"
    except Exception:
        return False


def models(only=""):
    found = []
    for d in sorted(p for p in REBAKED.iterdir() if p.is_dir()):
        if only and only.lower() not in d.name.lower():
            continue
        found.append({
            "name": d.name,
            "rebaked": d / f"{d.name}_Rebaked.fbx",
            "retopo": RETOPO / d.name / f"{d.name}_RetopoNPC.fbx",
            "rigged": RIGGED / d.name / f"{d.name}_Rigged_Humanoid.fbx",
            "rigged_npc": RIGGED_NPC / d.name / f"{d.name}_Rigged_NPC_Humanoid.fbx",
            "rig_report": RIG_REPORTS / d.name / "rig_report.json",
            "npc_report": TRANSFER_REPORTS / d.name / "transfer_report.json",
        })
    return found


def run_blender(script, args, log_path):
    log_path.parent.mkdir(parents=True, exist_ok=True)
    cmd = [BLENDER, "--factory-startup", "-b", "--python-exit-code", "1",
           "-P", str(script), "--"] + [str(a) for a in args]
    proc = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8",
                          errors="replace", timeout=TIMEOUT, cwd=str(ROOT))
    tail = "\n".join(((proc.stdout or "") + "\n" + (proc.stderr or "")).splitlines()[-25:])
    log_path.write_text(tail, encoding="utf-8")
    return proc.returncode, tail


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--only", default="")
    parser.add_argument("--force", action="store_true")
    parser.add_argument("--skip-rig", action="store_true")
    parser.add_argument("--skip-transfer", action="store_true")
    args = parser.parse_args()

    WORK.mkdir(parents=True, exist_ok=True)
    log = json.loads(LOG.read_text(encoding="utf-8")) if LOG.exists() else {"entries": []}

    for m in models(args.only):
        name = m["name"]
        entry = {"name": name, "rig": "skip", "transfer": "skip", "seconds": 0.0}
        started = time.time()

        if not m["rebaked"].exists():
            entry["rig"] = entry["transfer"] = "FAILED: нет " + m["rebaked"].name
            log["entries"].append(entry)
            print(name, entry["rig"], flush=True)
            continue

        # ---- 3. 40k rig
        if not args.skip_rig:
            done = (m["rigged"].exists() and report_ok(m["rig_report"]))
            if done and not args.force:
                entry["rig"] = "exists"
            else:
                rc, tail = run_blender(RIG_SCRIPT, [
                    "--input", m["rebaked"],
                    "--out", m["rigged"],
                    "--report", m["rig_report"],
                    "--renders", m["rig_report"].parent,
                    "--blend", WORK / name / "rig.blend",
                ], WORK / name / "rig.log")
                if rc == 0 and report_ok(m["rig_report"]):
                    entry["rig"] = "OK"
                else:
                    entry["rig"] = f"FAILED rc={rc}"
                    entry["rig_tail"] = tail
                    print(name, entry["rig"], flush=True)
                    log["entries"].append(entry)
                    continue

        # ---- 4. transfer to NPC mesh
        if not args.skip_transfer:
            if not m["retopo"].exists():
                entry["transfer"] = "FAILED: нет " + m["retopo"].name
            elif not (m["rigged"].exists() and report_ok(m["rig_report"])):
                entry["transfer"] = "FAILED: нет 40k-рига"
            elif m["rigged_npc"].exists() and report_ok(m["npc_report"]) and not args.force:
                entry["transfer"] = "exists"
            else:
                rc, tail = run_blender(TRANSFER_SCRIPT, [
                    "--input40k", m["rigged"],
                    "--inputnpc", m["retopo"],
                    "--out", m["rigged_npc"],
                    "--report", m["npc_report"],
                    "--renders", m["npc_report"].parent,
                    "--blend", WORK / name / "transfer.blend",
                    "--player-report", m["rig_report"],
                ], WORK / name / "transfer.log")
                if rc == 0 and report_ok(m["npc_report"]):
                    entry["transfer"] = "OK"
                else:
                    entry["transfer"] = f"FAILED rc={rc}"
                    entry["transfer_tail"] = tail

        entry["seconds"] = round(time.time() - started, 1)
        print(f"[{name}] rig={entry['rig']} transfer={entry['transfer']} {entry['seconds']}s", flush=True)
        log["entries"].append(entry)
        LOG.write_text(json.dumps(log, ensure_ascii=False, indent=2), encoding="utf-8")

    latest = {}
    for e in log["entries"]:
        latest[e["name"]] = e
    ok = sum(1 for e in latest.values() if e["transfer"] in ("OK", "exists"))
    print(f"done: {ok} of {len(latest)} NPC-ready")


if __name__ == "__main__":
    main()
