"""Read-only large library snapshot checks. Takes the catalog location and optionally the local CLI."""
from pathlib import Path
import subprocess
import json
import sqlite3
import sys

catalog = Path(sys.argv[1]).absolute()
tool = Path(sys.argv[2]) if len(sys.argv)>2 else Path(__file__).parents[1]/"Agent/sfxhome.py"
db = sqlite3.connect(catalog.as_uri()+"?mode=ro&immutable=1",uri=True)
def run(*args):
    return json.loads(subprocess.check_output([sys.executable,"-B",str(tool),"--db",str(catalog),*args]))
def count(sql):
    return db.execute(sql).fetchone()[0]

stats = run("--stats")
print(stats)
assert stats["counts"]["paths"]==count("SELECT count(*) FROM details")==count("SELECT count(*) FROM cards")
assert stats["counts"]["groups"]<stats["counts"]["paths"]
assert count("SELECT COUNT(*) FROM details WHERE style='[]'")==0
assert count("SELECT COUNT(*) FROM cards c WHERE NOT EXISTS(SELECT 1 FROM tags t WHERE asset=c.id AND tag=c.kind)")==0
assert count("SELECT COUNT(*) FROM cards c WHERE NOT EXISTS(SELECT 1 FROM cards a WHERE a.id=c.cluster)")==0
assert count("SELECT COUNT(*) FROM cards c JOIN details d ON c.id=d.id JOIN details x ON c.cluster=x.id WHERE d.bytes<>x.bytes")==0
assert count("SELECT COUNT(*) FROM display JOIN cards ON asset=id WHERE playable<>1")==0
assert len(run("--list-tags")["tags"])>=80
for kind,words in [("BGM",["古风","悬疑"]),("SFX",["转场"]),("SFX",["footsteps","木质"]),("SFX",["雨声"])]:
    flags = ["--kind",kind,"--playable","--limit","20","--tag"," ".join(words)]
    r=run(*flags)
    assert r["results"] and all(entry["mac_format"] and entry["kind"]==kind and set(r["query_tags"])<=set(entry["tags"]) for entry in r["results"])
    assert len({e["group"] for e in r["results"]})==len(r["results"])
    again=run(*flags,"--offset","20")
    assert not {e["group"] for e in r["results"]}.intersection(e["group"] for e in again["results"])
    print("PASS",kind,words,r["returned"],"unique results; next page",again["returned"])
for src in ["ordinary","eagle-sfx","eagle-bgm"]:
    r=run("--source",src,"--limit","5")
    assert r["results"] and all((e["source"]=="普通文件夹")== (src=="ordinary") for e in r["results"])
assert run("--tag","noSuchStyle998")["returned"]==0
assert run("--query","' OR 1=1")["returned"]==0
assert not run("--all-copies","--limit","1")["deduplicated"]
print("PASS tag coverage, copy groups, all sources, filters, pagination and literal text")
if stats["schema"]=="2":
    labels = {}
    for kind in ("BGM","SFX"):
        vocab=run("--list-tags","--kind",kind)["tags"]
        assert all(r["kind"]==kind and r["paths"] and r["section"] for r in vocab)
        labels[kind]={r["tag"] for r in vocab}
    assert labels["BGM"].isdisjoint(labels["SFX"])
    assert {"古风","爵士","钢琴","人声配乐"}<=labels["BGM"]
    assert {"脚步","木质","转场","刀剑","人声","键盘采样"}<=labels["SFX"]
    assert not count("""SELECT count(*) FROM tags t JOIN cards c ON t.asset=c.id LEFT JOIN vocabulary v ON t.tag=v.tag
        WHERE t.tag NOT IN ('BGM','SFX','Eagle','待复核') AND (v.kind IS NULL OR c.kind<>v.kind)""")
    assert not count("""SELECT count(*) FROM cards WHERE review=0 AND cluster IN
       (SELECT cluster FROM cards GROUP BY cluster HAVING min(kind)<>max(kind))""")
    for kind,tag,expected in [("BGM","piano","钢琴"),("SFX","piano","键盘采样"),("BGM","转场","转场配乐"),
                              ("SFX","whoosh","转场"),("SFX","footsteps","脚步")]:
        reply=run("--kind",kind,"--tag",tag)
        assert reply["returned"] and reply["query_tags"]==[expected]
        for r in reply["results"]:
            assert r["kind"]==kind and expected in r["tags"] and set(r["tags"])<=labels[kind]
            assert set(sum(r["tag_groups"].values(),[]))==set(r["tags"])
    for k,t in (("BGM","脚步"),("SFX","古风"),("SFX","爵士"),("SFX","摇滚")):
        assert run("--kind",k,"--tag",t)["returned"]==0
    assert run("--tag","#piano #SFX")["query_tags"]==["键盘采样","SFX"]
    for kind,sty in db.execute("SELECT kind,style FROM cards JOIN details USING(id)"):
        values = json.loads(sty)
        assert values and set(values)<=labels[kind] and len(set(values))==len(values)
    print("PASS 2 vocabularies, typed aliases, all paths and ambiguous groups")
