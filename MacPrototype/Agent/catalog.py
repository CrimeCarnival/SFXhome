#!/usr/bin/env python3
"""Build a new read-only catalog snapshot for the Mac UI and local agents."""
from collections import Counter
from pathlib import Path
import argparse
import json
import os
import sqlite3
import time
import zipfile
from styles import classify, disc_notes, fold, PLAYABLE
from taxonomy import install_vocabulary

SCHEMA = """
PRAGMA user_version=2;
PRAGMA application_id=1397119025;
PRAGMA temp_store=MEMORY;
PRAGMA cache_size=-49152;
CREATE TABLE cards(id INTEGER PRIMARY KEY, path TEXT NOT NULL UNIQUE, name TEXT NOT NULL, kind TEXT NOT NULL,
                   source TEXT NOT NULL, playable INTEGER NOT NULL, cluster INTEGER NOT NULL,
                   caption TEXT NOT NULL, review INTEGER NOT NULL, phrase TEXT NOT NULL);
CREATE TABLE details(id INTEGER PRIMARY KEY, bytes INTEGER NOT NULL, modified REAL NOT NULL,
                     duration REAL, evidence TEXT NOT NULL, style TEXT NOT NULL, basis TEXT NOT NULL,
                     quality TEXT NOT NULL, eagle_tags TEXT NOT NULL, folders TEXT NOT NULL,
                     features TEXT NOT NULL, matching TEXT NOT NULL, attribution INTEGER NOT NULL);
CREATE TABLE tags(tag TEXT NOT NULL COLLATE NOCASE, asset INTEGER NOT NULL, PRIMARY KEY(tag,asset)) WITHOUT ROWID;
CREATE TABLE aliases(alias TEXT PRIMARY KEY,tag TEXT NOT NULL);
CREATE TABLE scoped_aliases(kind TEXT NOT NULL,alias TEXT NOT NULL,tag TEXT NOT NULL,PRIMARY KEY(kind,alias)) WITHOUT ROWID;
CREATE TABLE vocabulary(tag TEXT PRIMARY KEY,kind TEXT NOT NULL,section TEXT NOT NULL,position INTEGER NOT NULL,paths INTEGER NOT NULL);
CREATE TABLE display(tag TEXT NOT NULL COLLATE NOCASE,asset INTEGER NOT NULL,PRIMARY KEY(tag,asset)) WITHOUT ROWID;
CREATE TABLE info(key TEXT PRIMARY KEY,value TEXT);
"""

def pack(data): return json.dumps(data,ensure_ascii=False,separators=(",",":"))

def records(path):
    with path.open(encoding="utf-8") as f:
        if path.suffix==".json": yield from json.load(f)
        else:
            for line in f: yield json.loads(line)

def build(dest,root,inventory,signatures,analysis):
    root = root.absolute()
    started = time.monotonic()
    notes = disc_notes(root)
    fingerprints = {p:value for file in signatures for p,value in records(file)}
    features = {p:value for file in analysis for p,value in records(file)}
    bypath = {}
    for file in inventory:
        for item in records(file):
            path = item["path"]
            if not Path(path).is_relative_to(root) or ".." in Path(path).parts: raise ValueError("outside library")
            if path in bypath: raise ValueError("repeated inventory path")
            bypath[path] = item
    if not bypath: raise ValueError("empty inventory")
    dest.touch(mode=0o600,exist_ok=False)
    con = sqlite3.connect(dest)
    con.executescript(SCHEMA)
    groups = {}
    counts = Counter()
    kinds = Counter()
    # Lower ids win a tie. Prefer independent original media over an Eagle package copy.
    order = sorted(bypath, key=lambda path: ("eagle" in bypath[path],path))
    tagrows = []
    with con:
        for i,path in enumerate(order,1):
            row = bypath[path]
            filename = Path(path)
            kind,tags,basis,quality,desc = classify(row,root,notes)
            src = row.get("eagle","普通文件夹")
            labels,folders = row.get("labels",[]),row.get("folders",[])
            extra = features.get(path,{})
            if extra.get("status")=="ok":
                basis.append("声音测量")
            elif extra:
                status = extra["status"]
                if status=="unreadable" and zipfile.is_zipfile(path):
                    status=extra["status"]="archive"
                quality="待复核"
            tags = list(dict.fromkeys(tags))
            if not tags: raise ValueError("missing style")
            review = int(quality=="待复核")
            searchable = [kind,*tags]
            if review: searchable.append("待复核")
            if "eagle" in row: searchable.append("Eagle")
            playable = int(filename.suffix[1:].lower() in PLAYABLE and extra.get("status") not in
                           ("unavailable","archive","unreadable","timeout"))
            method,sig = fingerprints.get(path,("none",""))
            cluster = i
            if method in ("sample","full"):
                cluster = groups.setdefault((row["bytes"],method,sig),i)
            caption = " · ".join([kind]+tags[:4])+(" · 待复核" if review else "")
            # Do not infer permission from a folder name. Preserve explicit credit hints.
            phrase = fold(" ".join([path,row.get("title",""),desc,*tags,*folders,*labels,*extra.get("tags",[])]))
            credit = int(any(word in phrase for word in ["需声明音乐信息","署名音乐","cc by","cc-by"]))
            con.execute("INSERT INTO cards VALUES(?,?,?,?,?,?,?,?,?,?)",
                        (i,path,fold(filename.name),kind,src,playable,cluster,caption,review,phrase))
            con.execute("INSERT INTO details VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)",
                        (i,row["bytes"],row["modified"],row.get("duration"),desc,pack(tags),pack(basis),quality,
                         pack(labels),pack(folders),pack(extra),method,credit))
            tagrows.extend((tag,i) for tag in set(searchable))
            if len(tagrows)>8000:
                con.executemany("INSERT INTO tags VALUES(?,?)",tagrows)
                tagrows.clear()
            counts[(src,kind,review)]+=1
            kinds[kind]+=1
        con.executemany("INSERT INTO tags VALUES(?,?)",tagrows)
        con.execute("CREATE INDEX copies ON cards(cluster,id)")
        con.execute("CREATE INDEX kinds ON cards(kind,cluster,id)")
        # A partial fingerprint is not enough to reclassify a file using a different copy.
        mixed = con.execute("""SELECT id,review FROM cards WHERE cluster IN
                    (SELECT cluster FROM cards GROUP BY cluster HAVING min(kind)<>max(kind))""").fetchall()
        for asset,review in mixed:
            con.execute("UPDATE details SET quality='副本类型不一致' WHERE id=?",(asset,))
            if not review:
                con.execute("UPDATE cards SET review=1,caption=caption||' · 待复核' WHERE id=?",(asset,))
                con.execute("INSERT INTO tags VALUES('待复核',?)",(asset,))
        install_vocabulary(con)
        # Common, unscoped filters can page through precomputed representatives in index order.
        con.execute("""INSERT INTO display SELECT tag,min(asset) FROM tags JOIN cards ON cards.id=asset
                       WHERE playable=1 GROUP BY tag,cluster""")
        con.executemany("INSERT INTO info VALUES(?,?)",[("created",str(time.time())),("root",str(root)),("schema","2")])
    print("rows",len(order),"kinds",kinds,"mixed group paths",len(mixed),flush=True)
    print("groups, samples, review",con.execute("SELECT COUNT(DISTINCT cluster),SUM(playable),SUM(review) FROM cards").fetchone())
    print("styles",con.execute("SELECT COUNT(DISTINCT tag),COUNT(*) FROM tags").fetchone())
    print("seconds",round(time.monotonic()-started,1))
    if con.execute("PRAGMA integrity_check").fetchone()[0]!="ok": raise IOError("invalid catalog")
    if con.execute("SELECT COUNT(*) FROM cards WHERE id NOT IN(SELECT asset FROM tags)").fetchone()[0]:
        raise ValueError("missing tags")
    con.close()

if __name__=="__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("output",type=Path)
    parser.add_argument("root",type=Path)
    parser.add_argument("inventory",type=Path,nargs="+")
    parser.add_argument("--fingerprints",type=Path,nargs="+",default=[])
    parser.add_argument("--features",type=Path,nargs="+",default=[])
    args = parser.parse_args()
    os.umask(0o077)
    build(args.output,args.root,args.inventory,args.fingerprints,args.features)
