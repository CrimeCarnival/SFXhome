"""Deterministic local classification. Tags describe catalog evidence, not listening results."""
from collections import defaultdict
from pathlib import Path
import re
import unicodedata as ud
from effect_tags import base_terms, labels_for

PLAYABLE = set("wav wave mp3 aif aiff aifc flac m4a aac caf mov mp4 m4v".split())
MUSIC = {"BGM", "精品音乐库", "企业宣传片", "影视飓风"}
# First term is the display label. Latin words are matched on token boundaries.
MUSIC_TERMS = """
悬疑 悬念 破案 推理 阴谋 侦探 侦查 谜团 探案 诡计 suspense detective thriller
紧张 危险 对峙 倒计时 紧迫 危机 紧急 焦虑 不安 压迫感 tension tense panic danger intense anxiety
恐怖 恐惧 惊悚 吓人 鬼怪 毛骨悚然 恐慌 噩梦 horror scary nightmare fear creepy terror spooky
诡异 怪异 怪诞 灵异 阴森 惊魂 阴冷 eerie strange sinister
黑暗 反派 邪恶 暗黑 阴暗 暗夜 dark evil villain darkness
神秘 探秘 玄妙 迷幻 mysterious mystery mystical mystic
权谋 宅斗 宫斗 谋划 算计 阴谋 计谋 权术 谋略 策划 博弈
仙侠 仙境 仙界 修仙 仙人 仙侠剧 御剑
史诗 史诗感 磅礴 宏伟 雄壮 气势恢宏 epic heroic majestic
大气 震撼 激昂 壮丽 恢宏 壮阔 powerful grand
古风 古代 古典风 中国风 国风 朝堂 宫廷 仙侠 古装 武侠 修仙 江湖 chinese oriental
武侠 武林 江湖 功夫 武术 剑侠 kungfu wuxia
奇幻 仙侠 玄幻 仙境 西幻 魔幻 修仙 幻想 fantasy magical magic
科幻 星际 宇宙 太空 赛博 未来感 外星 科技感 sci-fi scifi futuristic cyberpunk spaceship
动作 动作片 动作音乐 打斗 搏斗 战斗 追击 action fight fighting combat battle
战争 战场 战斗 军事 抗战 军队 战争片 war battlefield military army
追逐 追赶 逃跑 逃亡 追捕 追击 chase pursuit
喜剧 幽默 搞笑 沙雕 喜感 诙谐 好玩 古怪 逗趣 滑稽 comedy comic funny humor whimsical
卡通 动画 漫画 动漫 cartoon anime boing
氛围 气氛 氛围感 空灵 氛围乐 氛围音 基调 ambient ambience ambiance atmosphere atmospheres atmospheric soundscape soundscapes pad pads texture textures
低沉 低鸣 低频 低音环绕 轰鸣 drone drones rumble subbass
转场 过渡 切换 划过 掠过 飞过 呼啸 嗖声 音效转场 whoosh whooshes swoosh swish sweep transition transitions passby flyby
上升 升起 升调 渐强 riser risers rise rises rising builds build buildup uplifter
下降 下坠 降调 降落 downer downlifter fall falling drop
预告片 预告 trailer trailers teaser
片头 开场 片头曲 序幕 序曲 暖场 intro opening opener logo
片尾 结尾 尾声 片尾曲 结束 outro ending credits
游戏 手游 电子游戏 game gaming games rpg arcade
电子 电子乐 电音 电子舞曲 electronic electro electronica edm techno trance dubstep synthwave
合成器 电子合成 合成音效 synth synths synthesizer synthesis synbs
钢琴 钢琴曲 电钢 piano pianoes pianos pianist
吉他 吉它 guitar guitars acousticguitar
弦乐 提琴 二胡 小提琴 大提琴 strings string violin violins cello viola
管弦 交响 管弦乐团 orchestral orchestra symphony symphonic
铜管 小号 长号 圆号 号角 brass horns horn trumpet trombone
木管 单簧管 双簧管 黑管 萨克斯 sax saxophone clarinet woodwind oboe
笛箫 笛子 竹笛 长笛 洞箫 排箫 flute flutes
民乐 古筝 琵琶 古琴 二胡 扬琴 葫芦丝 唢呐 笛子 竹笛 guzheng erhu
贝斯 低音提琴 bass basses bassline basslines
鼓组 鼓声 鼓点 鼓组 鼓乐 鼓槌 鼓音 爵士鼓 大鼓 战鼓 小鼓 军鼓 架子鼓 打鼓 击鼓 鼓手 鼓节奏 drums drum drumbeat snare kick kicks toms hihat hat hats cymbals loopsdrums
打击乐 打击乐器 锣鼓 钹 节奏声 节拍 鼓组 铃鼓 木鱼 percussion percussions perc shaker bongos conga congas tabla
说唱 嘻哈 嘻哈乐 hiphop hip-hop rap rnb
爵士 jazz jazzy
摇滚 摇滚乐 rock rockabilly punk
放克 funk funky
蓝调 布鲁斯 blues
舞曲 街舞 舞蹈 disco dance club house breakbeat breaks
世界音乐 民族 世界民谣 异域 异国 world ethnic tribal
循环 loop loops looping looped
单次采样 单发采样 单次音 one-shot oneshot singleshots singleshot single-shot one-shots
合唱 和声 合唱团 圣歌 choir choral chorus chant
人声 吟唱 演唱 独唱 呼喊 男声 女声 童声 歌声 vocal vocals voice voices choir singing singer dialogue
"""
BGM = """
年代 时代剧 民国 革命 年代剧
现代 都市 城市生活 modern
悲伤 悲情 悲痛 忧伤 伤感 悲剧 难过 凄美 哀伤 哀愁 悲哀 心碎 失落 眼泪 离别 别离 惆怅 心痛 哀悼 凄凉 悲壮 sad sadness sorrow grief tragic tragedy melancholic heartbreak
忧郁 抑郁 寂寞 孤单 孤独 低落 向下 失意 melancholy lonely loneliness
压抑 沉重 压迫 凝重 沉痛 深沉 suppressed somber
温暖 温柔 温馨 温情 温和 温暖 暖心 治愈 温存 暖阳 柔情 温暖感人 gentle warm tender healing cozy
治愈 疗愈 安抚 healing soothing
安静 宁静 舒缓 平静 平和 静谧 安详 宁和 松弛 安眠 慢板 悠然 放松 quiet calm peaceful soothing relaxing relaxation serene serenity tranquil soft chill
冥想 禅意 催眠 空灵 meditation zen meditative
抒情 柔情 伤怀 感性 温情 浪漫情怀 lyrical emotional ballad sentimental
浪漫 爱恋 爱情 言情 暧昧 相恋 撩拨 爱意 初恋 甜蜜 恋爱 浪漫主义 romance romantic love lovers wedding
唯美 美好 梦幻 优美 梦境 如梦 梦想 唯美篇 空灵 beautiful dreamy dream ethereal
快乐 明快 轻快 欢快 欢悦 高兴 喜悦 活泼 愉悦 开心 愉快 庆祝 欢庆 欢脱 轻松 有趣 乐趣 乐观 欢乐 happy fun joyful cheerful playful upbeat positive bright
轻快 明快 欢快 轻松 轻盈 俏皮 跳跃 upbeat playful bouncy
励志 鼓舞 昂扬 积极 充满希望 正向 向上 希望 正能量 振奋 inspiring inspirational uplifting motivational hopeful hope motivation
愤怒 怒火 气愤 激愤 angry anger aggressive rage
热血 动感 激情 激烈 激昂 燃向 energetic energy powerful driving
沉思 反省 回忆 反思 怀念 思考 追忆 怀旧 叙事 retrospective reflective reflection memories memories thoughtful introspective
戏剧 剧情 剧集 电视剧 电影 影视 原声带 原声大碟 故事性 轻戏剧 剧情片 cinematic drama dramatic dramedy film ost soundtrack underscore underscores
宣传片 企业宣传 广告 品牌 corporate commercial business advertising
纪录片 记录片 纪录片音乐 documentary documentaries
新闻 新闻背景音乐 财经通讯
儿童 童谣 少儿 宝宝 children kids nursery childhood
冒险 探险 adventure adventures
古典 巴洛克 莫扎特 肖邦 贝多芬 钢琴奏鸣 classical baroque mozart bach sonata
流行 流行乐 流行音乐 pop kpop jpop
民谣 乡村 folk country indie acoustic
雷鬼 reggae dub
金属乐 重金属 金属音乐 metal
极简 简洁 极简主义 minimalist minimal minimalism
节奏感 节奏 动感 律动 rhythm groove rhythmic beat beats
舒缓 缓慢 慢速 轻缓 slow largo adagio
纯音乐 伴奏 无人声 instrumental
短配乐 铺底 过场音乐 配乐片段 stinger sting underscore
"""
SFX = """
环境 环境声 环境音 背景声 环境噪声 现场声 场景音 环绕环境 底噪 实景 ambience ambient atmosphere atmos atmospheres amb environments environment background soundscape soundscapes
自然 野外 郊外 野生 户外 森林 树林 山谷 草原 山林 丛林 树叶 风雨 田野 nature natural forest jungle woods outdoor countryside
雨声 暴雨 大雨 雨水 雷雨 雨滴 下雨 小雨 细雨 雨天 阵雨 雨点 雨声 连绵雨 春雨 雨林 rain raining rainfall raindrop raindrops rainy
雷电 雷声 打雷 雷鸣 闪电 雷雨 雷暴 thunder lightning thunderstorm
风声 大风 吹风 风吹 强风 刮风 暴风 狂风 微风 阵风 风暴 呼啸的风 wind windy breeze hurricane storm gust
水声 水滴 滴水 流水 水流 水面 水中 沸水 泼水 淌水 水花 喝水 倒水 水泡 水下 水龙头 溪流 小溪 河流 瀑布 海浪 海洋 浪涛 湖水 泳池 游泳 水池 河水 water river stream waterfall splash splashes bubbles drip liquid underwater drops
海洋 海浪 海岸 海边 海滩 海面 浪涛 沙滩 ocean sea beach waves shore
火焰 燃烧 烧火 篝火 火苗 烈火 火焰声 火灾 着火 熔岩 fire flames fireplace crackle campfire
动物 野兽 嘶吼 吼叫 犬 猫 狗 狼 鸟 鸡 公鸡 鹅 蛙 蝉 乌鸦 虫 鹿 吠 动物 猪 鼠 象叫 犀牛 狮子 猴子 老虎 大象 马嘶 熊叫 鸣叫 兽类 昆虫 禽类 羊叫 牛叫 昆虫 啮齿 马匹 animal animals dog cat wolf birds lion tiger cow horse frog monkey wildlife bark
鸟鸣 鸟 乌鸦 禽类 鹦鹉 鸽子 鸣禽 猫头鹰 麻雀 鸡鸣 bird birds chirp seagull
虫鸣 蟋蟀 昆虫 蜜蜂 苍蝇 蚊子 蝉鸣 虫声 insect insects bees crickets cricket
马匹 马蹄 骑马 马车 战马 马嘶 奔马 骏马 horse horses gallop hooves
怪物 怪兽 怪声 恶魔 野兽 丧尸 龙吟 怪叫 兽吼 monster creatures creature zombie dragon growl
脚步 脚步声 足音 脚步音 走路 脚走 走动 踩踏 踏步 行走 行军 跑步 奔跑 走步 脚踩 footsteps footstep steps step walking walk marching running boots feet gravelsteps
拟音 拟声 动作拟音 日常动作 真实拟音 foley
衣料 衣服 布料 衣物 穿衣 衣袖 布匹 丝绸 布帛 衣着 布料摩擦 cloth clothing fabric clothes rustle
身体 人体 手掌 手指 身体动作 拍手 心跳 心脏 拍打 骨头 脖子 内脏 body heartbeat hands finger bones
呼吸 喘气 吸气 呼气 叹气 喘息 呼噜 打鼾 breaths breath breathing sigh gasp
人声 说话 喊叫 呻吟 叫声 尖叫 咳嗽 口哨 人类发声 吹口哨 语言 咆哮 婴儿哭 讲话 男人说 对白 交谈 speaking talk whisper speech scream cough human humans
笑声 大笑 偷笑 欢笑 笑声 笑话 狂笑 laugh laughs laughing laughter giggle
哭泣 哭声 哭闹 抽泣 哭喊 呜咽 号哭 cry crying sob
人群 喧闹 喧哗 人群声 行人 观众 集市 叫卖 鼓掌 掌声 欢呼 喝彩 起哄 嘈杂 叫嚷 crowd crowds applause cheering audience group walla
转场 划动 快速划过 飕声 whip swipes swooshes swishes
冲击 撞击 击打 敲击 碰撞 重击 打击声 砸落 重音 拳击 打击音效 重击音 冲撞 捶打 撞门 打击效果 impact impacts hit hits punch punches slam thud collision bang crash smash knock thump slap
破碎 碎裂 砸碎 粉碎 撕裂 断裂 爆裂 打碎 破裂 玻璃碎 break breaking shatter broken destruction debris
爆炸 爆破 爆鸣 引爆 爆发 炸弹 手榴弹 鞭炮 explosion explosions explode bomb grenade blast boom booms
枪炮 射击 枪声 枪械 手枪 开枪 枪响 机枪 步枪 冲锋枪 弹头 子弹 加农炮 大炮 炮弹 炮火 炮声 左轮 机炮 弹壳 gun guns gunshot gunshots rifle pistol machinegun cannon bullet bullets shotgun firearm gunfire
兵器 武器 兵器刀剑 刀剑 刀锋 刀声 刀刃 挥刀 抽刀 剑气 剑声 拔剑 利剑 匕首 长剑 弓箭 射箭 盾牌 盔甲 冷兵器 长矛 weapons weapon sword swords blade arrow arrows knife bow axe shield melee
法术 魔法 技能 施法 法力 魔幻 仙术 法宝 magic spell spells magical sorcery
光效 闪光 激光 光线 光束 闪耀 雷射 能量 光芒 laser lasers zap energy flash sparkle
机械 机器 机械声 机床 工业 车间 工厂 设备 马达 电钻 风扇 气动 冲压 切割机 机房 仪器 运转 起重机 machine machinery mechanical industrial machines gear motor motors tools drill mechanism
金属 金属 铁门 铁链 铁器 铁板 钢铁 铜器 链条 铁片 铠甲 metal metallic chain steel chains iron clang clank
木质 木板 木头 木门 木材 木桶 木地板 木棍 木制 木箱 wood wooden timber
玻璃 瓷器 杯子 玻璃杯 瓶子 glass bottle ceramic
纸张 翻书 报纸 撕纸 信封 文件纸 书页 纸片 纸袋 纸币 paper book pages
门窗 开门 关门 门锁 大门 车门 敲门 推门 铁门 木门 房门 踢门 撞门 门声 窗户 开窗 关窗 玻璃门 抽屉 锁门 开锁 钥匙 door doors window windows lock unlock keysdoor
居家 家庭 厨房 家务 房间 餐具 洗手间 浴室 厕所 卧室 卫生间 卫浴 客厅 家电 洗衣机 马桶 地板 碗碟 洗碗 做饭 日常生活 kitchen bathroom household home domestic cooking bedroom room
办公室 办公 计算机 打字 键盘 鼠标 打印机 电脑 复印机 会议室 keyboard typing office computer printer typewriter
电话 手机 电话铃 来电 拨号 铃音 通讯 对讲机 无线电 通话 接听 电台 phone telephone radio mobile cellphone dialing
提示音 通知 系统声音 提醒 提示声 按钮 按键 叮咚 短信 消息 界面音 信号音 蜂鸣 点击 菜单 ui button buttons beep beeps blip click pop notification interface alert ding ping
警报 警告 鸣笛 警笛 警示 救护车 警车 警戒 alarm alarms siren warning
钟铃 钟声 钟表 闹钟 铃声 铃铛 风铃 牛铃 钟楼 钟摆 时钟 倒计时 秒针 bell bells chime clock ticking timer
交通 交通工具 交通噪声 马路 公路 车辆 发动机 摩托 汽车 车流 过车 赛车 自行车 公交车 机动车 卡车 车站 火车 地铁 列车 电车 traffic transport vehicle vehicles cars
汽车 轿车 卡车 货车 机动车 赛车 越野车 的士 出租车 巴士 发动机 引擎 汽笛 刹车 怠速 轮胎 警车 car cars auto automobile engine truck bus racecar brake
摩托 摩托车 机车 motorcycle motorbike bike
轨道 地铁 火车 列车 电车 高铁 轻轨 铁路 铁轨 train trains subway metro rail railway tram
航空 飞机 飞行器 直升机 直升飞机 机场 机舱 航空器 战斗机 喷气机 起飞 降落 航班 飞行中 aircraft airplane helicopter jet plane flight airport
船舶 轮船 游艇 船只 汽艇 帆船 船舱 舰艇 快艇 码头 甲板 船桨 boat ship boats harbor sailing
城市 街道 市井 城镇 市区 街头 市场 路口 街景 都市 城市声 城市环境 公园 城市交通 city urban street town market park
医院 医疗 病房 诊所 医生 病人 hospital medical
校园 学校 教室 上课 下课 幼儿园 school classroom
运动 体育 足球 篮球 乒乓球 网球 举重 比赛 游泳 运动场 羽毛球 赛跑 sport sports soccer football
相机 拍照 快门 摄影机 照相机 镜头 shutter camera cameras
人物动作 人物状态 人物相关 死亡 倒地 人体动作 人类动作 人物动作 倒下 挣扎 转身 起身 跳跃 摔倒 受伤 跌落 death dying hurt jump jumping
人声 人的声音 男人各种音效 女人的声音 哭喊 叫喊 吼叫 喊声 呼唤 低语 婴儿 小孩 人声类 vocalization vocalizations yells yell grunt grunts yelling sighs
物件 物品音效 物品 生活音效 生活相关 杂物 器物 日用 摆放 硬币 道具 objects object props
字幕 字幕音效 字幕声 弹出 打字声 typography text
拟音 摩擦 拖拽 拖动 翻动 掉落 拍打 弹跳 擦拭 移动 滚动 滑动 拉动 挥动 扔掉 上膛 handling movement slide
乐器 音乐乐器 乐器音效 管乐 键盘乐 口琴 琴声 锣鼓 声乐 管风琴 乐器 orchestra brass piano bass strings harp woodwind percussion flute sax organ guitar trumpet violin instruments
节奏 鼓点 节奏感 节拍 律动 打击节奏 groove beats beat groove rhythm rhythmical breaks
打斗 战斗 格斗 功夫 近战 对打 武打 搏斗 挥拳 扇耳光 拳打 踢打 斗殴 砍杀 刺杀 martial combat punch kickfight melee swordfight
马蹄 马蹄声 蹄声 奔马 hoof hooves
车辆 车声 过车 行车 车内 刹车声 开车 停车 启动摩托 汽车 电车 飞车 列车 摩托
电子音 界面 系统声 电子音效 电子信号 系统提示 科技音 数码 数字音效 信号声 反馈音 交互音 电话按键 电波 button buttons beep beeps pixel interface
高频 耳鸣 刺耳 尖锐 高频音 啸叫 squeak squeal whine
低频 次低音 低音效 低音炮 咚声 低频冲击 sub bassdrop rumble subdrop
粒子 闪烁 闪耀 星光 粒子声 粉尘 粒子光 sparkle sparkles glitter
合成音效 特效音 特效动态 合成声 电子信号 科技 电流 设计音效 synthetic processed digital glitch signal
音乐采样 乐器 采样 循环乐段 乐句 音符 单音 采样库 钢琴曲 样本 samples sample loops loop instruments instrument melodic phrase phrases chord chords riff riffs keys string strings
"""
IGNORED = {'武侠&战争&法术','网络素材','猛犸日本样片日记音效包','基础音效包','胖胖座头鲸整合音效','古风音效库整合',
           '胖胖座头鲸整合','好莱坞音效','好莱坞音效库','音效','BGM','精品音乐库','真实拟音/合成音效','人类发声音效',
           'CC授权署名音乐作品库「需声明音乐信息」'}
BROAD = {'古风','现代','年代','氛围','动作','战争','合成音效','音乐采样','戏剧','单次采样','世界音乐','环境','拟音','循环','短配乐','低沉'}
def fold(s):
    return ud.normalize("NFC",s).casefold()

def terms(text):
    text = re.sub(r"([a-z])([A-Z])",r"\1 \2",text)
    return re.sub(r"[_0-9./]+"," ",fold(text))

class Rules:
    def __init__(self, table):
        self.tags = defaultdict(list)
        for line in table.strip().splitlines():
            if not line.strip():
                continue
            tag,*keys = line.split()
            for key in [tag]+keys:
                if tag not in self.tags[key]: self.tags[key].append(tag)
        # Separate vocabularies avoid false positives such as 'rain' in 'train'.
        words = sorted(self.tags, key=len, reverse=True)
        en = "|".join(re.escape(k) for k in words if k.isascii())
        zh = "|".join(re.escape(k) for k in words if not k.isascii())
        self.regex = re.compile(r"(?<![a-z])(?:"+en+r")(?![a-z])|"+zh)
        self.cache = {}

    def apply(self, text):
        if text in self.cache: return self.cache[text]
        out = []
        for m in self.regex.finditer(terms(text)):
            for tag in self.tags[m[0]]:
                if tag not in out: out.append(tag)
        if len(self.cache)<180000: self.cache[text] = tuple(out)
        return tuple(out)

RULES = {"BGM":Rules(MUSIC_TERMS+BGM), "SFX":Rules(base_terms(SFX))}

def disc_notes(root):
    """Use explicit catalog numbers. A disc summary alone cannot identify a track."""
    p = root/"好莱坞音效"/"目录.txt"
    if not p.is_file() or p.is_symlink(): return {}
    blocks = defaultdict(list)
    disc = 0
    for line in p.read_text(encoding="utf-8-sig").splitlines():
        mark = re.match(r"^(?:disc|dics|D)[－ -]?(\d{1,3})\b",line,re.I)
        if mark: disc = int(mark[1])
        elif line.strip() and 1 <= disc <= 74: blocks[disc].append(line.strip())
    out = defaultdict(list)
    for d, lines in blocks.items():
        if d in (6,7,8,9,10,11,13,14,15):
            for m in re.finditer(r"(?<!\d)(\d{1,2})(?:-(\d{1,2}))?([^\d]+)","".join(lines)):
                a,b = int(m[1]),int(m[2] or m[1])
                for track in range(a,b+1):
                    out[(d,track)].append(m[3].strip(" ，,。"))
        elif d <= 50 and d not in (30,31,34):
            for line in lines:
                m = re.match(r"^(\d{1,2})(?:-\s*\d+|\s+)\s*(.*)",line)
                if m and m[2] and m[2] not in ("演示","示范"):
                    out[(d,int(m[1]))].append(m[2])
    return {key:" / ".join(dict.fromkeys(notes))[:145] for key,notes in out.items()}

# Broad classifications only for catalog volumes, not individual sound claims.
VOLUME = {
 1:"室内环境",2:"自然环境",3:"交通环境",4:"户外环境",5:"水声",6:"航空",7:"车辆",8:"机械",9:"工业机械",
 10:"汽车",11:"打斗",12:"动物",13:"科幻",14:"科幻",15:"科幻",16:"脚步",17:"脚步",18:"动作拟音",
 19:"航空",20:"居家",21:"居家",22:"工业机械",23:"工业机械",24:"船舶",25:"枪炮",26:"交通",27:"乐器",
 28:"办公室",29:"环境",30:"合成音效",31:"合成音效",32:"动作音效",33:"交通",34:"卡通",35:"人声",
 36:"人物",37:"人物拟音",38:"人声",39:"运动",40:"运动",41:"运动",42:"运动",43:"汽车",44:"物件",
 45:"场景拟音",46:"场景拟音",47:"场景拟音",48:"合成音效",49:"电子音",50:"汽车",51:"动物",52:"动物",
 53:"自然环境",54:"水声",55:"水声",56:"交通",57:"交通",58:"交通",59:"枪炮爆破",60:"冲击",61:"碰撞",
 62:"物件",63:"人声",64:"人群",65:"生活拟音",66:"通讯",67:"门窗",68:"电子音",69:"机械",70:"自然环境",
 71:"综合拟音",72:"物件",73:"综合拟音",74:"夸张音效"
}

def classify(row, root, notes):
    file = Path(row["path"])
    if "eagle" in row:
        group = "BGM" if row["eagle"]=="音效.library" else "音效"
        folders = [s for path in row["folders"] for s in path.split("/")]
    else:
        parts = file.relative_to(root).parts
        group,folders = parts[0],list(parts[:-1])
    title = row.get("title") or file.stem
    labels = row.get("labels",[])
    kind = "BGM" if group in MUSIC or "短配乐" in folders else "SFX"
    if "BGM" in labels or ((row.get("duration") or 0)>=30 and
       any("配乐" in tag or "BGM" in tag for tag in labels)):
        kind = "BGM"
    # Treat complete cues separately from one-shots in a score construction kit.
    if "宣传片配乐" in folders:
        kind = "SFX" if any(t in folders for t in ("02 - Hits","03 - Pads","04 - Swells")) else "BGM"
    if re.search(r"背景音乐|抒情配乐|恐怖片配乐|主菜单bgm",title,re.I) and not re.search(r"铃声|音效|金币|哀嚎",title):
        kind = "BGM"
    if "《搭景》" in folders or ("短配乐" in folders and re.search(
        r"loop|单点|short hits|单音|单击",title,re.I)) or re.search(r"水泥[地路]上.*走|^喘息[男女]$|^心跳加速音|[男女]人暧昧声",title):
        kind = "SFX"
    if "悬疑剧情配乐" in folders and "BGM" not in labels and any(
            s in folders for s in ("紧张音效","心跳","紧急")):
        kind = "SFX"
    if group=="影视飓风" and re.search("音效|sfx",title,re.I): kind="SFX"
    evidence = ""
    basis = []
    coarse = ""
    match = re.search(r"/好莱坞音效库/(\d{3})[^/]*/track\s*0*(\d+)\.wav$",row["path"],re.I)
    if match:
        d = int(match[1])
        evidence = notes.get((d,int(match[2])),"")
        if not evidence: coarse = VOLUME.get(d,"")
    if kind=="SFX":
        disc = re.search(r"/好莱坞音效库/(\d{3})",row["path"])
        tags,basis,quality = labels_for(RULES[kind],title,file.stem,folders,labels,evidence,coarse,
                                        int(disc[1]) if disc else 0)
        return kind,tags,basis,quality,evidence
    tags = []
    def take(values):
        for tag in values:
            if tag not in tags: tags.append(tag)
    for text in (title, file.stem):
        matches = RULES[kind].apply(text)
        if matches:
            if "文件名" not in basis: basis.append("文件名")
            take(matches)
    for label, words in (("Eagle标签",labels),("目录",reversed(folders))):
        for word in words:
            if word in IGNORED: continue
            if word=="摇滚／爵士／放克":
                if not any(t in tags for t in ("摇滚","爵士","放克")): take(["多曲风合集"])
                continue
            matches = RULES[kind].apply(word)
            if matches:
                if label not in basis: basis.append(label)
                take(matches)
    if not tags:
        take(["配乐待听"])
    tags = list(dict.fromkeys({"转场":"转场配乐","人声":"人声配乐"}.get(t,t) for t in tags))
    if coarse or not basis or tags[0].endswith("待听") or tags == ["场景拟音"] or "多曲风合集" in tags:
        quality = "待复核"
    elif "曲目表" in basis or "Eagle标签" in basis or len(basis)>1:
        quality = "多项线索" if len(basis)>1 else basis[0]
    else: quality = basis[0]
    return kind,tags,basis,quality,evidence
