#!/usr/bin/env python3
"""Read-only probable duplicate grouping. Never moves or mutates any asset."""
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from hashlib import sha256
import argparse
import json
import os
import time

def fingerprint(entry):
    path,n = entry["path"],entry["bytes"]
    if n<=0: return ["none","empty"]
    try:
        fd = os.open(path,os.O_RDONLY|os.O_NOFOLLOW|os.O_NONBLOCK)
        try:
            s = os.fstat(fd)
            if s.st_size != n or abs(s.st_mtime-entry["modified"])>0.01: return ["none","changed"]
            if n<=16384:
                blocks = [os.pread(fd,n,0)]
                method = "full"
                if len(blocks[0])!=n: return ["none","incomplete"]
            else:
                # Several interior offsets distinguish similar intros, trailing silence and equal-length effects.
                offsets = [0,(n-2048)*23//100,(n-2048)*53//100,(n-2048)*79//100,n-2048]
                blocks = [os.pread(fd,2048,offset) for offset in offsets]
                if any(len(b)!=2048 for b in blocks): return ["none","incomplete"]
                if len(set(b"".join(blocks[1:-1]))) < 4: return ["none","low-information"]
                method = "sample"
            return [method,sha256(b"".join(blocks)).hexdigest()]
        finally:
            os.close(fd)
    except OSError as error:
        return ["none",str(error.errno)]

def main():
    p = argparse.ArgumentParser()
    p.add_argument("out",type=Path)
    p.add_argument("inventory",type=Path,nargs="+")
    p.add_argument("--previous",type=Path)
    p.add_argument("--workers",type=int,default=7)
    args = p.parse_args()
    rows = {}
    for inv in args.inventory:
        with inv.open() as f:
            for row in (json.load(f) if inv.suffix==".json" else (json.loads(line) for line in f)):
                rows[row["path"]]=row
    sizes = Counter(r["bytes"] for r in rows.values())
    known = set()
    if args.previous:
        with args.previous.open() as f:
            known={json.loads(line)[0] for line in f}
    candidates = [r for r in rows.values() if sizes[r["bytes"]]>1 and r["path"] not in known]
    print("candidates",len(candidates),flush=True)
    counts = Counter()
    start = time.monotonic()
    with args.out.open("x") as out, ThreadPoolExecutor(max_workers=max(1,min(10,args.workers))) as pool:
        for i in range(0,len(candidates),500):
            batch = candidates[i:i+500]
            for item,sig in zip(batch,pool.map(fingerprint,batch)):
                counts[sig[0]]+=1
                out.write(json.dumps([item["path"],sig],ensure_ascii=False)+"\n")
            out.flush()
            if i%5000==0: print(i+len(batch),counts,round(time.monotonic()-start,1),flush=True)
    print("done",counts,round(time.monotonic()-start,1),flush=True)
if __name__=="__main__": main()
