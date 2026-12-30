#!/usr/bin/env python3
"""Gather Eagle's own labels and verified media paths in a new private, local inventory."""
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import json
import os
import re
import subprocess
import sys
import time

EXT = set("wav wave bwf aif aiff aifc mp3 flac m4a aac caf mp4 m4v mov ogg oga opus wma ape wv ac3 m4b au snd aiffl alac amr mp2 mka mpc dsf dff tta".split())


def load(path):
    with os.fdopen(os.open(path, os.O_RDONLY | os.O_NOFOLLOW), "rb") as f:
        return json.load(f)


def tree(children, result, parent=()):
    for node in children:
        parts = parent + (node["name"],)
        result[node["id"]] = parts
        tree(node.get("children", []), result, parts)


def inspect(task):
    lib, folders, item = task
    home = lib / "images" / (item + ".info")
    try:
        if home.is_symlink():
            return [], "link"
        with os.scandir(home) as items:
            entries = [f for f in items if not f.name.startswith(".") and f.is_file(follow_symlinks=False)]
        matches = [f for f in entries if f.name.rpartition(".")[2].lower() in EXT]
        if not matches:
            return [], "no media"
        data = {}
        if any(f.name == "metadata.json" for f in entries):
            data = load(home / "metadata.json")
            if data.get("isDeleted") or data.get("isTrashed"):
                return [], "trash"
        labels = [t for t in data.get("tags", []) if isinstance(t,str)]
        groups = ["/".join(folders[k]) for k in data.get("folders", []) if k in folders]
        rows = []
        for f in matches:
            stat = f.stat(follow_symlinks=False)
            rows.append(dict(path=f.path, bytes=stat.st_size, modified=stat.st_mtime, eagle=lib.name, item=item,
                             folders=groups, labels=labels, duration=data.get("duration"), title=data.get("name") or f.name))
        return rows, "metadata" if data else "filename"
    except FileNotFoundError:
        return [], "not found"
    except (ValueError, KeyError, TypeError, OSError) as exc:
        return [], type(exc).__name__


def main(work):
    lib_ids = load(work/"libraries.json")
    tasks = []
    for path, names in lib_ids.items():
        lib = Path(path)
        assert lib.suffix == ".library" and not lib.is_symlink() and not (lib/"images").is_symlink()
        folders = {}
        tree(load(lib/"metadata.json")["folders"], folders)
        stamps = load(lib/"mtime.json")
        total = stamps.pop("all", None)
        if "--only-listed" in sys.argv:
            ids = set(names)
        else:
            # SMB can return a truncated bulk listing. Cross-check with a second directory walk.
            listing = subprocess.check_output(["/bin/ls", "-1f", str(lib/"images")]).decode().splitlines()
            ids = set(names) | set(stamps) | {n[:-5] for n in listing if n.endswith(".info")}
            if isinstance(total, int) and len(ids) < total:
                raise RuntimeError("Eagle directory incomplete. Retry before building a new catalog.")
        print(lib.name, "visible", len(names), "mtime", len(stamps), "declared", total, "checking", len(ids), flush=True)
        for item in sorted(ids, key=lambda k:(k not in stamps,k)):
            if not re.fullmatch(r"[A-Za-z0-9_-]+",item):
                raise ValueError("Invalid Eagle id")
            tasks.append((lib, folders, item))
    counts = Counter()
    start = time.monotonic()
    with (work/"eagle.jsonl").open("x", encoding="utf-8") as out, (work/"skipped.jsonl").open("x") as skipped:
        with ThreadPoolExecutor(max_workers=8) as pool:
            for i in range(0,len(tasks),500):
                chunk = tasks[i:i+500]
                for (lib,_,item),(rows,state) in zip(chunk,pool.map(inspect,chunk)):
                    counts[(lib.name,state)] += 1
                    for row in rows:
                        out.write(json.dumps(row,ensure_ascii=False,separators=(",",":")) + "\n")
                    if not rows:
                        skipped.write(json.dumps([lib.name,item,state],ensure_ascii=False)+"\n")
                out.flush()
                if i % 5000 == 0:
                    print(i+len(chunk), round(time.monotonic()-start,2), counts, flush=True)
    print("done", counts, round(time.monotonic()-start,2), flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]))
