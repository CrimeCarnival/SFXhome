"""Deterministic type and sound-source examples. Does not need the NAS."""
from pathlib import Path
import sys

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"Agent"))
from styles import classify
from taxonomy import vocabulary

root=Path("/fixtures")
all_tags=vocabulary()
def test(path,must,avoid="",kind="SFX",eagle=None,review=False):
    record={"path":str(root/path)}
    if eagle:
        record.update(eagle="SFX.library",folders=[eagle],labels=eagle.split("/"))
    k,tags,basis,quality,_=classify(record,root,{})
    assert k==kind and set(must.split())<=set(tags) and set(avoid.split()).isdisjoint(tags),(path,k,tags)
    assert all(all_tags[t][0]==kind for t in tags)
    if review: assert quality=="待复核",(path,quality)

test("音效/轨道音合集/3/YX058-轨道48.wma","编号素材","轨道 交通",review=True)
test("音效/列车/Train passing.wav","轨道 交通","雨声")
test("音效/雨林/蝉鸣.wav","虫鸣","雨声")
test("音效/Footsteps, Wood Female Sneakers.wav","脚步 运动鞋 木质 女性脚步","女声 人声")
test("音效/Footsteps, Combat Boots.wav","脚步 靴子","打斗")
test("音效/emp_lib_horse_footstepgravel_08.wav","马蹄 马匹 沙土","脚步")
test("音效/哭声.wav","哭泣 人声","笑声",eagle="基础音效包/人类发声音效/笑声")
test("音效/CAT12.wav","猫类 动物","鸟鸣 虫鸣",eagle="基础音效包/动物昆虫音效/鸟乌鸦鸽子海鸥")
test("音效/Fire Truck Pull Up Siren.wav","警报 车辆","轨道 火焰",eagle="基础音效包/交通工具音效/救火车")
test("音效/打雷下雨声1.wav","雷电 雨声","爆炸",eagle="基础音效包/常用音效/爆破")
test("音效/剑声/长剑挥动.wav","刀剑 兵器 挥动","古风 摇滚")
test("音效/木门/关门.wav","木质 门窗 关门","开门")
test("音效/鼓声/Bass Drum.wav","鼓声","贝斯采样")
test("音效/短配乐/电吉他loop11.wav","吉他采样 循环采样","吉他 摇滚")
test("BGM/古风/悬疑.wav","古风 悬疑",kind="BGM")
test("音效/T1.wav","宣传片 纪录片 纯音乐",kind="BGM",eagle="基础音效包/宣传片配乐/记录片纯音乐")
test("音效/T1.wav","冲击",eagle="基础音效包/宣传片配乐/预告片音乐工具包/02 - Hits")
print("PASS music and effects fixtures")
