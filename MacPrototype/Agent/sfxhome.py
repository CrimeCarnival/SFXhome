#!/usr/bin/env python3
"""Local agent interface. Uses Python's standard library and opens SQLite strictly read-only."""
import argparse
import json
import os
from pathlib import Path
import sqlite3
import sys
import unicodedata

HOME = Path.home()/"Library/Application Support/SFXhome-Mac"
DEFAULT = HOME/("Catalog-v2.sqlite3" if (HOME/"Catalog-v2.sqlite3").is_file() else "Catalog-v1.sqlite3")

def fold(text): return unicodedata.normalize("NFC",text).casefold()

def summary(db):
    stats = dict(db.execute("SELECT key,value FROM info"))
    stats["counts"] = dict(db.execute("SELECT count(*) AS paths,count(distinct cluster) AS groups,"
                                     "sum(review) AS review,sum(playable) AS supported FROM cards").fetchone())
    stats["by_source"] = [dict(r) for r in db.execute("SELECT source,kind,count(*) AS paths FROM cards GROUP BY source,kind")]
    stats["measured"] = db.execute("SELECT count(*) FROM details WHERE instr(basis,'声音测量')>0").fetchone()[0]
    stats["tag_count"] = db.execute("SELECT count(DISTINCT tag) FROM tags").fetchone()[0]
    if stats.get("schema")=="2":
        stats["vocabularies"] = [dict(r) for r in db.execute("""
            SELECT kind,count(DISTINCT section) AS sections,count(*) AS labels
            FROM vocabulary GROUP BY kind ORDER BY kind""")]
    return stats

def run(args):
    url = args.db.expanduser().resolve().as_uri()+"?mode=ro&immutable=1"
    db = sqlite3.connect(url,uri=True)
    db.row_factory = sqlite3.Row
    version = db.execute("PRAGMA user_version").fetchone()[0]
    if db.execute("PRAGMA application_id").fetchone()[0]!=1397119025 or version not in (1,2):
        raise ValueError("无法识别此标签库版本")
    if args.stats: return summary(db)
    if args.list_tags:
        if version==2:
            rows = db.execute("SELECT kind,section,tag,paths FROM vocabulary WHERE (? IS NULL OR kind=?) ORDER BY position",
                              (args.kind,args.kind))
            return {"tags":[dict(r) for r in rows],"filters":["Eagle","待复核"]}
        if args.kind:
            return {"tags":[dict(r) for r in db.execute("""SELECT tag,count(*) AS paths FROM tags
                        JOIN cards ON cards.id=asset WHERE kind=? GROUP BY tag ORDER BY paths DESC,tag""",(args.kind,))]}
        return {"tags":[dict(r) for r in db.execute("SELECT tag,count(*) AS paths FROM tags GROUP BY tag ORDER BY paths DESC,tag")]}
    tags = []
    explicit = [s.lstrip("#").upper() for text in args.tag for s in text.split() if s.lstrip("#").upper() in ("BGM","SFX")]
    kind = args.kind or (explicit[0] if explicit else None)
    for text in args.tag:
        for value in text.split():
            key = value.lstrip("#")
            alias = None
            if kind and version==2:
                alias = db.execute("SELECT tag FROM scoped_aliases WHERE kind=? AND alias=?",(kind,fold(key))).fetchone()
            if not alias:
                alias = db.execute("SELECT tag FROM aliases WHERE alias=?",(fold(key),)).fetchone()
            if key and (alias[0] if alias else key) not in tags: tags.append(alias[0] if alias else key)
    where,params = ["1"],[]
    if args.kind:
        where.append("kind=?")
        params.append(args.kind)
    if args.source:
        if args.source=="eagle": where.append("source!='普通文件夹'")
        else:
            where.append("source=?")
            params.append({"ordinary":"普通文件夹","eagle-bgm":"音效.library","eagle-sfx":"SFX.library"}[args.source])
    if args.playable: where.append("playable=1")
    if args.review: where.append("review=1")
    if args.no_review: where.append("review=0")
    for tag in tags:
        where.append("id IN (SELECT asset FROM tags WHERE tag=?)")
        params.append(tag)
    for word in fold(args.query).split():
        where.append("instr(phrase,?)>0")
        params.append(word)
    if args.min_seconds is not None:
        where.append("id IN (SELECT id FROM details WHERE duration>=?)")
        params.append(args.min_seconds)
    sql = "SELECT min(id) AS chosen FROM cards WHERE "+" AND ".join(where)
    sql += " GROUP BY "+("id" if args.all_copies else "cluster")
    # A group representative must itself match every filter. Never apply one file's tags to a different file.
    sql = "WITH matches AS ("+sql+"), shortlist AS (SELECT id FROM cards JOIN matches ON id=chosen ORDER BY review,playable DESC,id LIMIT ? OFFSET ?) SELECT c.*,d.* FROM shortlist s JOIN cards c ON c.id=s.id JOIN details d ON c.id=d.id ORDER BY c.review,c.playable DESC,c.id"
    results=[]
    sections = dict(db.execute("SELECT tag,section FROM vocabulary")) if version==2 else {}
    for row in db.execute(sql,params+[args.limit,args.offset]):
        copies = []
        for file in db.execute("SELECT id,path,source,kind FROM cards WHERE cluster=? ORDER BY id",(row["cluster"],)):
            item = {"path":file["path"],"source":file["source"],"kind":file["kind"]}
            if args.check:
                try:
                    stamp = os.stat(file["path"],follow_symlinks=False)
                    detail = db.execute("SELECT bytes,modified FROM details WHERE id=?",(file["id"],)).fetchone()
                    item["status"] = "available" if stamp.st_size==detail[0] and abs(stamp.st_mtime-detail[1])<0.01 else "changed"
                except OSError: item["status"]="unavailable"
            copies.append(item)
        result={"path":row["path"],"kind":row["kind"],"source":row["source"],"tags":json.loads(row["style"]),
                "basis":json.loads(row["basis"]),"review":bool(row["review"]),"description":row["evidence"],
                "seconds":row["duration"],"bytes":row["bytes"],"mac_format":bool(row["playable"]),
                "original_tags":json.loads(row["eagle_tags"]),"folders":json.loads(row["folders"]),
                "measurement":json.loads(row["features"]),"credit_hint":bool(row["attribution"]),
                "copy_count":len(copies),"group":row["cluster"],"match":row["matching"] if len(copies)>1 else None}
        if version==2:
            result["tag_groups"] = {}
            for tag in result["tags"]:
                result["tag_groups"].setdefault(sections[tag],[]).append(tag)
            result["quality"] = row["quality"]
        if args.check:
            result["status"]=next(x["status"] for x in copies if x["path"]==row["path"])
        if args.copies or len(copies)>1: result["copies"]=copies
        results.append(result)
    return {"query_tags":tags,"deduplicated":not args.all_copies,"checked":args.check,
            "notice":"标签是检索线索。sample 表示抽样相似。使用前核对原件及授权。时长为空表示未知。",
            "offset":args.offset,"returned":len(results),"results":results}

def main():
    p = argparse.ArgumentParser(description="SFXhome 本地选材，只读 JSON 查询")
    p.add_argument("--db",type=Path,default=DEFAULT)
    p.add_argument("--kind",type=str.upper,choices=["BGM","SFX"])
    p.add_argument("--tag",action="append",default=[],help="可重复。多标签取交集，支持中英文别名。")
    p.add_argument("--query","-q",default="",help="在文件名、目录、曲目说明及标签中组合搜索")
    p.add_argument("--source",choices=["ordinary","eagle","eagle-bgm","eagle-sfx"])
    p.add_argument("--stats",action="store_true")
    p.add_argument("--list-tags",action="store_true",help="配合 --kind BGM 或 --kind SFX 分组列出可用标签和路径数")
    p.add_argument("--limit",type=int,default=8)
    p.add_argument("--offset",type=int,default=0)
    p.add_argument("--min-seconds",type=float,help="仅匹配有已知时长的条目")
    p.add_argument("--playable",action="store_true",help="限 Mac 已支持的扩展名")
    p.add_argument("--all-copies",action="store_true",help="不折叠疑似重复项")
    p.add_argument("--copies",action="store_true",help="总是返回副本列表")
    p.add_argument("--check",action="store_true",help="访问原路径核验在线状态、大小及修改时间")
    group=p.add_mutually_exclusive_group()
    group.add_argument("--review",action="store_true")
    group.add_argument("--no-review",action="store_true")
    args=p.parse_args()
    if not 1<=args.limit<=200 or args.offset<0: p.error("limit 应在 1 到 200 之间，offset 应为非负数")
    try: print(json.dumps(run(args),ensure_ascii=False))
    except (sqlite3.Error,OSError,ValueError) as exc:
        print(json.dumps({"error":str(exc)},ensure_ascii=False),file=sys.stderr)
        sys.exit(1)

if __name__=="__main__": main()
