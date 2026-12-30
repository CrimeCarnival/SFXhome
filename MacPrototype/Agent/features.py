#!/usr/bin/env python3
"""Measure a short local excerpt when descriptive classification is weak. No PCM or audio is saved."""
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from collections import Counter
import argparse
import json
import os
import subprocess
import time
import zipfile
import numpy as np
from styles import classify, disc_notes, BROAD

RATE = 12000
WINDOW = np.hanning(512).astype(np.float32)

def measure(path):
    if os.path.islink(path) or not os.path.isfile(path):
        return {"status":"unavailable"}
    try:
        proc = subprocess.run(["ffmpeg","-nostdin","-nostats","-v","error","-protocol_whitelist","file,pipe",
            "-threads","1","-i",path,"-map","0:a:0","-t","16","-vn","-sn","-dn","-threads","1",
            "-ac","1","-ar",str(RATE),"-f","f32le","pipe:1"],stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,timeout=20)
    except subprocess.TimeoutExpired:
        return {"status":"timeout"}
    x = np.frombuffer(proc.stdout,dtype="<f4")
    if proc.returncode or len(x)<100 or not np.all(np.isfinite(x)):
        return {"status":"archive" if zipfile.is_zipfile(path) else "unreadable"}
    if np.max(np.abs(x)) < 0.0001: return {"status":"quiet"}
    if len(x)<512: x=np.pad(x,(0,512-len(x)))
    frames = np.lib.stride_tricks.sliding_window_view(x,512)[::240]
    energy = np.sqrt(np.mean(frames**2,axis=1))
    db = 20*np.log10(energy+1e-8)
    keep = db>max(float(db.max())-38,-78)
    if not keep.any(): return {"status":"quiet"}
    power = np.abs(np.fft.rfft(frames*WINDOW,axis=1))
    power[:,0]=0
    total = power[keep].sum(axis=0)
    centroid = float((total*np.fft.rfftfreq(512,1/RATE)).sum()/max(total.sum(),1e-9))
    spread = float(np.ptp(np.percentile(db[keep],[10,90])))
    tags = ["低频偏重" if centroid<680 else "音色明亮" if centroid>2100 else "中频为主"]
    if len(db)>4:
        if spread>18: tags.append("强弱分明")
        elif spread<7: tags.append("响度平稳")
        if len(x)<0.7*RATE: tags.append("短促")
        elif len(x)<3*RATE: tags.append("短音")
        elif len(x)>12*RATE: tags.append("长音")
    # Periodicity of positive spectral changes. Do not present pulse as a definitive tempo.
    if len(db)>350:
        flux = np.maximum(np.diff(np.log1p(power),axis=0),0).sum(axis=1)
        flux -= np.mean(flux)
        corr = np.correlate(flux,flux,mode="full")[len(flux)-1:]
        peak = np.max(corr[16:52]) / max(float(corr[0]),1e-8)
        if peak>0.35: tags.append("节拍明显")
        elif peak<0.12: tags.append("自由节奏")
    return {"status":"ok","tags":tags,"seconds":round(len(proc.stdout)/4/RATE,3),
            "centroid_hz":round(centroid),"dynamic_db":round(spread,1)}

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("root",type=Path)
    parser.add_argument("inventory",type=Path)
    parser.add_argument("output",type=Path)
    parser.add_argument("--workers",type=int,default=4)
    args = parser.parse_args()
    start = time.monotonic()
    notes = disc_notes(args.root)
    with args.inventory.open() as source:
        rows = json.load(source) if args.inventory.suffix==".json" else [json.loads(x) for x in source]
    chosen = []
    for row in rows:
        k,t,_,q,_ = classify(row,args.root,notes)
        if q=="待复核" or (k=="BGM" and not set(t)-BROAD):
            chosen.append(row["path"])
    print("Measuring",len(chosen),flush=True)
    counts = Counter()
    with args.output.open("x") as f, ThreadPoolExecutor(max_workers=min(6,max(1,args.workers))) as pool:
        for i in range(0,len(chosen),200):
            batch = chosen[i:i+200]
            for path,result in zip(batch,pool.map(measure,batch)):
                f.write(json.dumps([path,result],ensure_ascii=False)+"\n")
                counts[result["status"]]+=1
            f.flush()
            if i%1000==0: print(i+len(batch),counts,round(time.monotonic()-start,1),flush=True)
    print("done",counts,round(time.monotonic()-start,1),flush=True)

if __name__=="__main__": main()
