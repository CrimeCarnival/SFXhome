"""Keep music and sound effects in separate, ordered vocabularies for the app and CLI."""
from styles import RULES, fold

GROUPS = {
    "BGM": """
情绪 快乐 轻快 温暖 治愈 安静 抒情 浪漫 唯美 励志 热血 愤怒 悲伤 忧郁 压抑 沉思
氛围与张力 悬疑 紧张 恐怖 诡异 黑暗 神秘 史诗 大气 低沉 氛围 舒缓 冥想
题材与时代 古风 仙侠 武侠 权谋 年代 现代 奇幻 科幻 儿童 冒险 喜剧 战争 动作 追逐 戏剧 卡通 游戏
曲风 古典 流行 民谣 摇滚 爵士 电子 舞曲 说唱 世界音乐 蓝调 放克 雷鬼 金属乐 极简 多曲风合集
乐器与人声 钢琴 吉他 弦乐 管弦 铜管 木管 笛箫 民乐 贝斯 鼓组 打击乐 合成器 合唱 人声配乐 纯音乐
剪辑用途 宣传片 纪录片 新闻 预告片 片头 片尾 转场配乐 短配乐 循环 单次采样 节奏感 上升 下降
待辨认 配乐待听
""",
    "SFX": """
自然与天气 自然 雨声 雷电 风声 冰雪 森林 树叶 水声 滴水 河流 海洋 海浪 火焰
环境与场所 环境 室内环境 室外环境 城市 居家 办公室 校园 医院 厨房 运动
动物 鸟鸣 虫鸣 蛙鸣 马匹 马蹄 犬类 犬吠 猫类 猫叫 家畜 兽吼 动物
脚步与鞋型 脚步 步行 奔跑 行军 皮鞋 靴子 运动鞋 高跟鞋 拖鞋 赤脚 男性脚步 女性脚步
材质与地面 木质 金属 玻璃 陶瓷 纸张 塑料 皮革 石质 硬地面 地毯 沙土 草地
人声与人群 人声 男声 女声 童声 婴儿 说话 耳语 喊叫 尖叫 笑声 哭泣 呻吟 咳嗽 喷嚏 口哨 叹气 呼吸 喘息 人群 叫卖 欢呼 掌声 广播报时 激励声
人物与拟音 拟音 人物动作 衣料 身体 心跳 拍手 进食 跳跃 跌倒 摩擦 敲击 挥动 滚动 拖动 掉落 开关 场景拟音
物件与机械 物件 门窗 开门 关门 敲门 锁具 门铃 钟铃 纽扣 茶具 折扇 机械 电器 键盘 电话 铃声 相机
交通工具 交通 车辆 汽车 发动机 刹车 喇叭声 摩托 自行车 轨道 航空 船舶
打斗与武器 打斗 拳脚 兵器 刀剑 弓箭 长枪 棍棒 斧头 号角 枪炮 枪声 子弹 上膛 炮击 战场 爆炸
转场与冲击 转场 掠过 上升音 下降音 冲击 破碎 断裂 烟花鞭炮 字幕 片头音 预告音效
设计音效 合成音效 氛围音效 卡通音 游戏音效 科幻音 惊悚音效 悬念音效 怪物 法术 光效 粒子 低鸣 低频 高频
界面与信号 提示音 按钮 电子音 故障音 警报 信号提示
乐器与采样 音乐采样 乐器 鼓声 打击采样 吉他采样 贝斯采样 键盘采样 弦乐采样 木管采样 铜管采样 合成器采样 民乐采样 乐句 节奏 循环采样 单音采样 采样素材
待辨认 编号素材 音效待听
"""
}
FILTERS = ("BGM","SFX","Eagle","待复核")

def vocabulary():
    rows = {}
    for kind,text in GROUPS.items():
        for line in text.strip().splitlines():
            section,*tags = line.split()
            for tag in tags:
                if tag in rows or tag in FILTERS: raise ValueError("duplicate label "+tag)
                rows[tag] = (kind,section,len(rows))
    return rows

def install_vocabulary(db):
    groups = vocabulary()
    counts = {}
    for tag,kind,n in db.execute("SELECT tag,kind,count(*) FROM tags JOIN cards ON cards.id=asset GROUP BY tag,kind"):
        if tag in FILTERS: continue
        if tag not in groups or groups[tag][0]!=kind:
            raise ValueError("unregistered or misplaced label "+kind+" "+tag)
        counts[tag]=n
    db.executemany("INSERT INTO vocabulary VALUES(?,?,?,?,?)",
                   [(tag,*groups[tag],n) for tag,n in counts.items()])
    # A canonical name always wins in an unscoped search. A scoped synonym may
    # refer to a different instrument sample, e.g. #SFX #piano vs #BGM #piano.
    general = {fold(t):t for t in [*groups,*FILTERS]}
    for kind,rules in RULES.items():
        scoped = {}
        for term,candidates in rules.tags.items():
            for tag in candidates:
                if kind=="BGM": tag={"转场":"转场配乐","人声":"人声配乐"}.get(tag,tag)
                if tag in groups and groups[tag][0]==kind:
                    scoped.setdefault(fold(term),tag)
                    break
        if kind=="SFX":
            scoped.update({"脚步声":"脚步","木头":"木质","木地板":"木质","木板":"木质","狗":"犬类","猫":"猫类",
                           "马":"马匹","猫头鹰":"鸟鸣","列车":"轨道","train":"轨道","rain":"雨声",
                           "footsteps":"脚步","whoosh":"转场","剑":"刀剑","车":"汽车","玻璃":"玻璃",
                           "雷声":"雷电","皮鞋":"皮鞋","piano":"键盘采样","guitar":"吉他采样","drums":"鼓声",
                           "bass":"贝斯采样","门":"门窗","游戏":"游戏音效","钢琴":"键盘采样","airplane":"航空"})
        scoped.update({fold(t):t for t,(k,_,_) in groups.items() if k==kind})
        for term,tag in scoped.items(): general.setdefault(term,tag)
        db.executemany("INSERT INTO scoped_aliases VALUES(?,?,?)",[(kind,w,t) for w,t in scoped.items()])
    general.update({"whoosh":"转场","whooshes":"转场","swoosh":"转场","footsteps":"脚步","transition":"转场"})
    db.executemany("INSERT INTO aliases VALUES(?,?)",general.items())
