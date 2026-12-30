"""Sound-source tags for SFXhome. Source material and Eagle metadata are never modified."""
import re

# These are independent of the music dictionary. The first word is the stored SFX tag.
EXTRA = """
雨声 小雨点 雨打 雨棚 落雨 雨淋 雨夜 阵雨 雷阵雨 细雨毛毛 风雨 drizzle downpour
雷电 雷击 轰雷 雷阵雨 thunderclap
风声 风沙 风啸 台风 风雪 风雨 旋风 龙卷风 飓风 gusts gale tornado
水声 溅水 波浪 浪花 泉水 浪声 水浪 激流 河水 扑通 气泡 温泉 波涛 pond splash splashing sea ocean waves
滴水 水滴 雨滴 滴答 drips dripping droplet drip
河流 江河 河边 溪水 流水 小溪 河道 溪流 stream river brook
海浪 海浪 浪花 海涛 波涛 海潮 海水 waves surf
森林 树林 丛林 雨林 林间 林地 林中 woods jungle forest rainforest
树叶 落叶 叶子 树枝 foliage leaves leaf bushes
冰雪 雪地 踩雪 风雪 冰块 结冰 snow snowing glacier ice
火焰 大火 失火 火堆 火烧 火苗 火把 火炬 火炉 焚烧 火花 燃起 燃着 burn burns burning flame crackling firewood
犬吠 狗叫 狂吠 狗吠 汪汪 吠声 barking barks bark
犬类 小狗 大狗 猎犬 狼犬 狗狗 小犬 狗 犬吠 dog dogs puppy
猫叫 猫叫声 喵喵 meow meowing
猫类 小猫 猫咪 猫 cat cats kitten
飞鸟 雀鸟 老鹰 鸽子 鸟类 家禽 鸟 鸣禽 麻雀 ducks duck gulls eagle crow crows chirping chickens
虫鸣 蝉声 蝉鸣 蝉 纺织娘 蟋蟀 蚊虫 蟑螂 蜻蜓 苍蝇 insect bugs crickets locust cicada bee mosquito flybuzz
蛙鸣 青蛙 蛙叫 蛤蟆 frog frogs croak
家畜 牛叫 猪叫 羊叫 牲畜 cow cows sheep pig pigs goat bull
兽吼 虎啸 狮吼 兽叫 狼嚎 嘶吼 roar roaring growl howling
马匹 马叫 马声 马短动作 马群 马鸣 马鞍 马车 马嘶 战马 匹马 骑马 horse horses neigh whinny
马蹄 奔马 骏马 马跑 马走 马蹄声 马蹄 马匹奔跑 hoofbeats hoof hooves gallop galloping trot canter
脚步 脚丫 脚下 脚踩 走路声 脚步音 footsteps footfalls footfalls footstep walking running sneaker boot foot steps
步行 慢走 行走 走路 散步 走动 walking walks walk stroll
奔跑 跑步 奔跑 小跑 慢跑 追跑 跑动 飞奔 快跑 逃跑 急速脚步 running run runs jog jogging sprint
步行 快走 走过来 慢慢走 起身走
脚步 男性脚步 女性脚步 水泥地上走 水泥路上走
行军 齐步 正步 操练 marching march
高跟鞋 高跟 鞋跟 highheels heels stiletto
皮鞋 shoesleather loafers
运动鞋 球鞋 跑鞋 胶鞋 sneakers sneaker trainers
靴子 皮靴 长靴 短靴 军靴 靴 boots boot
赤脚 裸足 光脚 赤足 barefoot barefeet
拖鞋 凉鞋 slippers sandals
地毯 毛毯 毯子 rug carpet carpeted
硬地面 硬质地面 硬地 硬底 石地 地砖 坚硬地面 hardsurface pavement concrete tile tiles
石质 石头 岩石 石板 石块 石墙 石子 石地 砖石 水泥 混凝土 混泥土 石阶 瓷砖 stone stones concrete rockslide brick gravel
沙土 沙子 泥地 泥土 沙石 沙地 土地 沙砾 碎石 砂砾 沙滩 sand dirt gravel mud earth
草地 草坪 草丛 草皮 草上 草原 grass lawn
塑料 塑胶 塑膠 plastic plastics
皮革 皮衣 皮带 皮包 leather
陶瓷 陶器 瓷器 瓷碗 瓷杯 ceramic pottery porcelain
布料 布料 布帛 衣服 衣袖 丝绸 衣物 fabric cloth textile
跳跃 起跳 跳起 跳下 落地 跳动 跳水 jump jumping landing
跌倒 倒地 跌落 摔倒 滑倒 身体倒下 bodyfall
心跳 心脏 心跳声 heartbeat pulseheart
拍手 拍巴掌 击掌 拍手声 clap clapping handclaps
说话 说话声 交谈 讲话 低语 对白 对话 说话 人说 念白 台词 talking talk dialogue speaking speech speaking conversation chatter
耳语 低语 悄悄话 窃窃私语 whisper whispering whispers
喊叫 喊声 吼叫 叫喊 呼喊 喊叫 大喊 大叫 吆喝 怒吼 shout shouts yelling yell yells
尖叫 尖叫声 惊叫 scream screams screaming shriek
呻吟 呻吟声 哼声 哼哼 groan grunts grunt moan moaning
咳嗽 清嗓 咳声 咳嗽声 cough coughing coughs
喷嚏 打喷嚏 sneeze sneezing
口哨 吹口哨 口哨声 whistling
叹气 叹息 叹气声 sigh sighs sighing
喘息 喘气 气喘 呼哧 喘息声 panting gasp pant
男声 男人 男性 男子 男人声 男孩 男生 男友 humanmale male man men boy
女声 女人 女性 女子 女生 女孩 女人声 女童 姑娘 妇女 female woman women girl
童声 小孩 孩子 儿童 男童 女童 幼儿 小朋友 child kids children
婴儿 宝宝 婴童 婴孩 宝贝 baby babies infant
欢呼 欢呼声 欢叫 喝彩 cheer cheers cheering
掌声 鼓掌 拍掌 掌声 applause
叫卖 叫卖声 小贩 吆喝
广播报时 报时 叫号 播报 广播 通告 广播站 公告 提示语 报站 announcer announcement
人声 人物发声 各国人声 人声类 特殊人声 说话 嗓音 男女声 人群说话 男声 女声 童声 婴儿哭 叫喊 对白 对话 喊叫 呻吟 呼喊 呐喊 vocal vocals voice voices shout shouts
转场 过渡 过场 转场声 嗖声 划过 掠过 swoosh swooshes whoosh whooshes whooshing woosh swish swishes swipe swipes sweep sweeps transition transitions passby flyby swooshing
掠过 划过 飞过 嗖声 擦过 呼啸而过 掠过 飞驰而过 whoosh whooshes swoosh swish swooshes swishes swipes passby flyby
上升音 上升 渐强 升调 升起 蓄力 渐进 riser risers rising rise buildup builds build uplifter
下降音 下降 降调 下坠 坠落 下落 downer downlifter pitchdown
冲击 冲撞 撞击 碰撞 击中 落下 敲打 重击 打击 锤击 撞击声 冲击声 拍击 砸击 撞击类 碰撞声 impacts impacting hit strikes hits punch punches
破碎 破裂 撕裂 砸破 玻璃破碎 粉碎 破坏 摔碎 破碎声 shattering shatters crack cracks crash debris smash
爆炸 爆炸声 爆炸效果 爆破 爆炸音 手雷 炸裂 炸药 blasts detonation explosive explosions
枪炮 枪击 枪声 枪支 枪枝 枪响 开火 开枪 炮击 火炮 手炮 火枪 鸟枪 火绳枪 弹药 机关枪 火箭弹 火箭筒 gunshot gunshots gunfire gunpowder guns rifles pistols muskets musket arquebus cannonball cannonballs cannonballimpacts shotgun projectile ammo grenade
枪声 枪击 开枪 射击 枪响 步枪 机枪 手枪 冲锋枪 枪战 gunshot gunshots gunfire shotgun machinegun rifle pistol muskets musket arquebus gun
炮击 大炮 火炮 炮弹 炮声 炮火 加农炮 cannon cannons artillery cannonball cannonballs cannonballimpacts
子弹 弹壳 弹头 弹夹 弹匣 跳弹 子弹头 bullet bullets shell ricochet ammo
上膛 装弹 换弹 装填 装子弹 枪栓 reload reloading cocking
兵器 武器 冷兵器 刀剑 挥刀 挥剑 武士刀 剑刃 武器相关 戟 弓箭 刀锋 武器音效 swords katana blade blades knife knives arrows arrow shield spear yari naginata weapons weapon weap bayonet
刀剑 刀剑类 刀刃 挥剑 刀锋 抽刀 挥刀 短刀 飞刀 剑气 剑声 拔剑 收剑 刀声 匕首 利剑 长剑 武士刀 大刀 刀光 宝剑 sword swords katana knife blade blades saber hitsword
弓箭 射箭 弩箭 箭矢 弓弦 拉弓 飞箭 弓弩 arrow arrows crossbow bowshot
长枪 长矛 矛戟 薙刀 枪矛 斧头 戟 spear yari naginata polearm
棍棒 棍棒类 棍子 木棍 长棍 棒子 clubhit staffhit
挥动 挥刀 挥剑 挥舞 挥拳 挥击 挥棒 挥动武器 swing swings swinging whip
打斗 打架 拳打 踢打 武术 肉搏 近身搏斗 动作打斗 格斗 搏斗 近战 功夫 战斗 搏击 打斗声 fight fighting combat melee punches punch brawl
拳脚 拳打 踢打 踢腿 拳头 挥拳 踢脚 掌掴 耳光 扇耳光 拳击 肉搏 punch punches kickfight slap
战场 战争 战斗场景 战场环境 军队 行军 battlefield war military battle
法术 魔法 技能 施法 法力 法术 魔术魔音 魔音 仙术 魔力 能量魔法 spells spell magic magical
光效 闪光 光速 能量 粒子光 光芒 光束 闪耀 光线 闪烁 发光 laser lasers flash sparkle energy
卡通音 卡通 卡通音效 动画音效 搞怪 搞笑 夸张音效 滑稽 俏皮 漫画 cartoon cartoons funny comedy boing anime
科幻音 科幻 科技感 外星 赛博朋克 星际 太空 宇宙 未来科技 未来感 sci-fi scifi futuristic cyberpunk spaceship alien
游戏音效 游戏 网游 手游 游戏声 仙四音效 game games gaming rpg arcade
惊悚音效 恐怖 惊悚 阴森 恐惧 诡异 吓人 惊魂 灵异 鬼怪 噩梦 horror scary creepy eerie spooky
低鸣 低沉 轰鸣 环境底噪 嗡嗡声 嗡鸣 低吼 drone drones rumble humming hum
氛围音效 气氛音 氛围音 氛围声 基调音效 氛围脉冲 ambient ambience atmosphere atmospheres soundscape soundscapes texture textures atmo
片头音 片头 开场 片头音效 结尾音 标志音 片尾 标识音 logo intro outro ident opener
预告音效 预告片 影视预告片 trailer trailers cinematic
故障音 故障 杂讯 干扰 电流声 信号干扰 glitch glitches static
合成音效 科技音 特效音 动画必备音效 特效动态 电子音效 synthfx fx sfxdesign synthetic
提示音 功能音 声音提示 系统提示 提示音效 音效提示 报错 收款 微信提示 微信音效 消息音 滴声 信息提示 反馈音 点击声 interface notification notifications beeps beep ringtone ui alert
按钮 点击 按键 鼠标点击 按钮声 button buttons click clicks clicking
铃声 电话铃 手机铃 响铃 来电铃 铃音 ringtone ringtonephone ringing
门窗 开门声 关门声 大门关 车门 铁门 闸门 木门 窗帘 推拉门 房门 车窗 开锁 敲门 door doors windows window lock unlock latch
开门 开窗 开门声 开锁 推门 拉门 开启门
关门 关窗 关门声 摔门 砰门 锁门
敲门 叩门 敲门声 doorbell doorknock
锁具 门锁 锁门 开锁 上锁 钥匙 插钥匙 lock keysdoor unlock latch
摩擦 刮擦 摩擦声 刮蹭 擦拭 刮动 划动 擦过 scrape scraping friction rub rubbing scratch
敲击 击打 敲打 轻敲 敲门 捶打 打击声 叩击 knock knocks knocking taps tapping hammer
滚动 滚落 翻滚 滚动声 rolling roll
拖动 拖拽 拖拉 拉动 推动 滑动 滑行 dragging drag slide slides
掉落 落下 落地 掉下 摔落 投掷 扔下 丢下 fall falling drop dropping
开关 开启 关闭 开关声 打开 关上 开合 启动 关停 switch switches open opening close closing
厨房 烹饪 炒菜 切菜 洗碗 碗筷 烧水 水壶 煮饭 餐具 煎炸 碗碟 锅盖 kitchen cooking dishes
进食 吞咽 咀嚼 吃饭 喝水 吃东西 喝酒 喝饮料 吞口水 eating chewing swallowing drink drinking
键盘 敲键盘 打字 电脑键盘 鼠标 键盘声 打字机 typing typewriter mouseclick
办公室 电脑键盘 复印 打字 打印 键盘机器 计算机房 computer computerroom printer
电器 电视 冰箱 洗衣机 吹风机 电风扇 风扇 空调 吸尘器 家电 微波炉 television fridge vacuum appliance
发动机 引擎 发动机 马达 怠速 油门 engine engines revving
刹车 制动 刹车声 刹车 brake brakes braking skid
自行车 单车 脚踏车 自行车 bicycle bicycles cycling
轨道 火车 地铁 有轨电车 高铁 铁路 铁轨 轻轨 电车 列车 火车站 地铁站 metro train trains tram subway locomotive railway
城市 街道 市井 城镇 公园 车市 街头 马路 街巷 城市生活 市集 市场 城市街道 街景 city cities town urban street streets market
环境 背景环境 环境氛围 自然背景 室外背景 现场 背景音 底噪 背景噪声 城市环境 roomtone ambience atmospheres atmo
室内环境 室内 大厅 走廊 过道 房间内 roomtone indoors indoor interior hallway
室外环境 室外 户外 野外 郊外 outdoors outdoor exterior
乐器 乐器音效 民乐 音乐乐器 演奏 乐器 管弦乐 音乐采样 instruments instrument orchestra
鼓声 鼓组 鼓点 军鼓 战鼓 大鼓 小鼓 打鼓 击鼓 架子鼓 鼓槌 爵士鼓 鼓音 手鼓 鼓声 鼓节奏 drum drums snare kicks hihat toms djembe drumbeat drumloop drumloops
打击采样 锣鼓 锣声 铜锣 铙钹 木鱼 打击乐 节奏声 打击节奏 击打乐 铃鼓 竹板 镲声 鼓点 percussion perc percussions cymbals tabla bongos shaker
合成器采样 合成器 电子合成 电子琴 电子乐 synth synths synthline synthesizer synthbass synthesizer synbs pads pad
贝斯采样 贝斯 贝司 电贝斯 低音提琴 bass basses bassline basslines snthbass elecbass
吉他采样 吉他 吉它 古典吉他 guitar guitars acousticguitar
键盘采样 钢琴 电子琴 琴键 钢琴曲 piano pianos rhodes pianokey
弦乐采样 弦乐 小提琴 大提琴 提琴 二胡 strings violin violins cello viola harp
铜管采样 铜管 小号 大号 圆号 长号 铜管乐器 trumpet trombone brass
木管采样 木管 黑管 萨克斯 萨克司 双簧管 单簧管 长笛 笛子 竹笛 口琴 排箫 笛箫 洞箫 sax saxophone clarinet woodwind flute flutes oboe
民乐采样 古筝 古琴 琵琶 二胡 民乐 唢呐 竹笛 扬琴 guzheng erhu
节奏 节奏感 节拍 鼓点 节奏声 律动 鼓节奏 节拍器 beat beats grooves rhythmic groove rhythm rhythmical
循环采样 循环 循环乐段 loop loops looping looped drumloop drumloops
单音采样 音符 单次采样 单发采样 单音 one-shot oneshot singleshots singleshot single-shot one-shots
乐句 乐段 旋律片段 乐句采样 乐曲片段 riff riffs phrase phrases arpeggio melodic melodics chord chords
衣料 甩袖 袖子 衣物 布匹 布料 穿衣服 衣服摩擦 衣服沙沙
茶具 茶杯 茶瓶 茶壶 倒茶 茶盏 喝热茶
折扇 扇子 扇扇 打开折扇 纸扇
人物动作 跪下 坐下 站起 拍肩 起身 站立 受伤
进食 喝茶 喝热茶
信号提示 系统音效 提示语音 开机声 关机声 音效提示
提示音 操作系统 系统提示音 提示 信息提示 开机 关机 错误提示 报错 更新通知
烟花鞭炮 鞭炮 爆竹 礼炮 烟花 鞭炮声 fireworks firecracker
斧头 斧子 斧砍 axe axes hatchet
号角 海螺号 集结号 吹号 conch bugle
金属 利刃 铁质 铁链 钢板 钢管 钢材 金属声 刀剑相撞 兵刃相接 铁盆 铠甲
玻璃 玻璃打碎 碎玻璃 玻璃碎片 玻璃破碎
敲击 拍桌 拍门 轻击 杯响 敲打声
运动 跑步比赛 羽球 足球场 体育馆
警报 救火车 消防车 警鸣 报警 firetruck sirens
车辆 消防车 救火车 警车 汽车声
喇叭声 汽车喇叭 鸣笛 喇叭声 汽笛 honk honking
断裂 断裂 折断 拧断 骨折 断开 snap snapping
上升音 膨胀音 swells swell
合成器采样 合成器音色 synthlead arps leads sweeppad
乐句 琶音 分解和弦 琴音 arpeggios ostinato ostinatos
鼓声 低驾钹 低架钹 高帽 踩镲 底鼓 大鼓声 snaredrum kickdrum
节奏 鼓循环 节拍音 beatstuff
单音采样 单点 单次击打 单个音
怪物 野兽低吼 半兽人 妖怪 妖精 兽人 魔兽 丧尸 魔物
惊悚音效 草丛怪声 惊吓 惊恐
悬念音效 悬念元素 紧张音效 悬疑音效 紧张声 紧急音效
门窗 门把手 门闩 纱门 门铃 开窗声 开门声
开门 打开门 拉开门 推开门 开门声 打开车门
关门 关上门 关门声 关上车门
室外环境 夏天 夜晚 夜间 夜色 冬夜 countryfield
物件 首饰 珠子 起轿 落轿 铜钱 硬币 钱袋
猫类 小猫叫 猫咪叫
犬类 犬吠声 汪汪声 小狗叫
鸟鸣 猫头鹰 喜鹊 老鹰 啄木鸟 乌鸦叫 鸟叫
虫鸣 昆虫声 蝉叫 蛊虫
门窗 门响 房门声
男声 男受伤 男激励 男哭 男笑 男叫 男喘 男喊
女声 女受伤 女激励 女哭 女笑 女叫 女喘 女喊 喘息女
喘息 喘息女 男喘 女喘
哭泣 男哭 女哭
笑声 男笑 女笑
门铃 门铃声 按门铃 doorbell
尖叫 惨叫 惊吓尖叫 撕心裂肺的叫声
鸟鸣 母鸡 公鸡 小鸡 鸡叫 hen rooster chicken
兽吼 兽叫 龙吼 狼吼 吼叫声 roar growling
摔落 摔东西 落下摔碎
玻璃 摔碎玻璃 玻璃杯摔碎
破碎 摔碎玻璃 玻璃杯摔碎 打破玻璃
雨声 雨声环境
人声 喘息男 暧昧声
喘息 喘息男
男声 喘息男
弦乐采样 铉乐
"""

# Suppress collection words and ambiguous fragments. Metadata remains available by text search.
SKIP = {
    "雨林","叫声","吼叫","呼啸","金属乐","羊","鼠","虫","象叫","嘶吼","牛叫","羊叫","地板","鸡","鹿",
    "猫头鹰","猫","犬","猪","狼","熊叫","啮齿","蛙","鸣叫","野兽","动物","人声","人物相关","男人各种音效","女人各种音效",
    "人类动作","人物状态","人的声音","人类发声","人声类","真实拟音","移动","人物动作","运动","公共","单发","轨道","合成声","采样",
    "钥匙","杯子","瓶子","瓷器","bottle","ceramic","设备","仪器","发电","引擎","发动机","engine","horn","喇叭","fire","fireplace",
    "人类","器物","划动","滴答","keys","string","book","books","铁","滴","低音效","keyboard","按键","马达","马车","皮带","煤气","办公室","塑胶","能量","自然",
    "游戏","卡通","风扇","生活相关","人类发声音效","爆发","group","rumble","steam","flight","light","single","natural","shots","shot",
    "rock","pop","breaks","kick","hits","bass","rustle","boy","man","girl","men","female","male","quiet","background","close","short","fall",
    "drops","dropshot","alarmclock","noise","opening","park","engine","drill","doorshot","club","sport","team","system","影像","数字","系统声","信号声","bark","camera","镜头",
    "狗","脚走","人物","破裂","打开","关上","关闭","击打效果","汽笛","喇叭声","电台","接听","电车","马蹄","跑步","blip","低音炮"
}
# SKIP applies only to the older general terms. More precise terms above take precedence.
IGNORE = {
    "基础音效包","好莱坞音效","好莱坞音效库","音效","音效库","最全音效包02","常用音效","更多选择","音效大全箱","其他","其它",
    "古风音效库整合","古风.古装音效","古风打斗","武侠&战争&法术","武器打斗战争音效","战斗，战争相关的音效","战争相关的音效",
    "人物相关","【人物状态】音效","真实拟音/合成音效","动物昆虫音效","胖胖座头鲸整合音效","胖胖座头鲸整合","Bluezone音效库","转场+字幕音效",
    "击打乐 耳鸣声 炫速声 转场声","轨道音合集","好莱坞音效素材全集","网络素材","打斗声（包括法术）","海浪森林沼泽",
    "鸟乌鸦鸽子海鸥","枪、手榴弹、脚步","爆炸 爆裂 击打 碰撞等","敲击破碎摩擦","生命","人类发声音效","电子机器设备","生活相关",
    "D_可商用音频库","音乐乐器","运动","特效","音频","猛犸日本样片日记音效包","音乐","现代战争","古风","影视飓风","基础","声音",
    "SE资源-男子の時間（１食目）","战斗或运动状态的呼喊","战斗或运动状态","打斗","刀剑类","刀剑","武器相关","常用音效","激励",
    "动物音效","响声","枪、手榴弹、脚步","动物昆虫","号角 鼓 旗帜","动作打斗","野兽 妖精等","合成","片头片尾"
}
EXACT = {
    "动物":"动物","动物昆虫音效":"动物","鸟乌鸦鸽子海鸥":"鸟鸣","狗":"犬类","猫":"猫类","马":"马匹","牛":"家畜","羊":"家畜",
    "虫":"虫鸣","鸟":"鸟鸣","水":"水声","雨":"雨声","风":"风声","车":"汽车","汽车":"汽车","火":"火焰","炮":"炮击","枪":"枪炮","剑":"刀剑",
    "刀":"刀剑","箭":"弓箭","刀剑类":"刀剑","炮声":"炮击","弩":"弓箭","喇叭":"喇叭声","激励":"激励声","锣":"打击采样","衣服":"衣料",
    "女":"女声","男":"男声","婴儿":"婴儿","人":"人声","男人各种音效":"男声","女人各种音效":"女声","人类发声音效":"人声",
    "人物状态":"人物动作","人物相关":"人物动作","人物":"人物动作","人声":"人声","动作":"人物动作","身体":"身体","R_人":"人声",
    "音乐乐器":"乐器","打斗声（包括法术）":"打斗","古风打斗":"打斗","武器打斗战争音效":"战场","武侠&战争&法术":"战场",
    "击打乐 耳鸣声 炫速声 转场声":"合成音效","敲击破碎摩擦":"拟音","脚步":"脚步","键盘":"键盘","大自然音效":"自然","环境音效":"环境",
    "战争相关的音效":"战场","战斗，战争相关的音效":"战场","现代战争":"战场","鼓":"鼓声","club":"棍棒","街道":"城市","运动":"运动",
    "轨道音合集":"编号素材","转场+字幕音效":"转场","电话":"电话","音效Sound Effects":"拟音","物品音效":"物件","电子机器设备":"机械",
    "钮扣":"纽扣","衣服布料":"衣料","动作拟音":"拟音","单发":"单音采样","单次":"单音采样","开场":"片头音","环境":"环境","音效提示":"提示音",
    "武器相关":"兵器","打斗":"打斗","战斗或运动状态的呼喊":"喊叫","野兽 妖精等":"怪物","爆竹&鞭炮&礼炮":"烟花鞭炮",
    "番茄花园XP全部128个音效":"提示音","微信352全部音效":"提示音","Lfo & Noise":"合成器采样","救火车声":"车辆",
    "低环":"循环采样","Keys":"键盘采样","Kick":"鼓声","Leads":"合成器采样","《搭景》":"拟音",
    "鼓声（连续）":"鼓声","1.铉乐":"乐器","激励":"激励声","刀剑挥舞":"挥动","房屋":"居家","木地面":"木质",
}
VOLUME_TAGS = {"交通环境":"交通","自然环境":"自然","户外环境":"室外环境","枪炮爆破":"枪炮","动作音效":"拟音","人物":"人物动作",
               "场景拟音":"拟音","人物拟音":"拟音","综合拟音":"拟音","生活拟音":"拟音","碰撞":"冲击","工业机械":"机械",
               "通讯":"电话","夸张音效":"卡通音","科幻":"科幻音","卡通":"卡通音","动作拟音":"拟音"}
PARENTS = {
  "脚步":"步行 行军 高跟鞋 赤脚 运动鞋 皮鞋 靴子 拖鞋 男性脚步 女性脚步",
  "拟音":"脚步 衣料 身体 跌倒 跳跃 布料 进食 摩擦 拖动 掉落 滚动",
  "人声":"说话 耳语 喊叫 尖叫 呻吟 咳嗽 喷嚏 口哨 笑声 哭泣 叹气 喘息 男声 女声 童声 婴儿 广播报时 欢呼 叫卖",
  "身体":"心跳 拍手 呼吸 喘息",
  "人群":"欢呼 掌声 叫卖",
  "水声":"河流 滴水 海浪",
  "自然":"森林 树叶 冰雪 海浪 风声 雨声 雷电 河流",
  "环境":"室内环境 室外环境 城市 自然 森林 海洋",
  "犬类":"犬吠", "猫类":"猫叫","马匹":"马蹄",
  "动物":"飞鸟 鸟鸣 虫鸣 马匹 猫类 犬类 家畜 蛙鸣 兽吼",
  "门窗":"开门 关门 敲门 锁具 门铃",
  "枪炮":"子弹 枪声 炮击 上膛",
  "兵器":"弓箭 刀剑 棍棒 长枪 斧头",
  "打斗":"拳脚",
  "交通":"轨道 车辆 摩托 汽车 船舶 自行车 航空",
  "转场":"掠过 上升音 下降音",
  "提示音":"按钮 信号提示",
  "乐器":"鼓声 打击采样 铜管采样 木管采样 键盘采样 合成器采样 吉他采样 贝斯采样 弦乐采样 民乐采样",
  "音乐采样":"乐器 单音采样 乐句",
}
BROAD_FX = set("环境 自然 动物 拟音 物件 身体 人物动作 交通 车辆 人声 战场 合成音效 游戏音效 乐器 音乐采样 编号素材 音效待听 场景拟音".split())
MATERIAL = set("金属 木质 纸张 玻璃 石质 陶瓷 塑料 皮革 地毯 沙土 草地 硬地面 布料 冰雪".split())
SPECIFIC = set("高跟鞋 运动鞋 靴子 皮鞋 拖鞋 赤脚 马蹄 雨声 雷电 风声 脚步 刀剑 弓箭 枪声 炮击 鸟鸣 犬吠 猫叫 虫鸣".split())

def base_terms(text):
    """Keep the dedicated SFX table, excluding polysemous music/collection words."""
    lines = []
    for line in text.splitlines():
        if not line.strip(): continue
        tag,*words = line.split()
        words = [w for w in words if w not in SKIP]
        if tag=="衣料": words = ["穿衣","衣袖","衣着","clothing","clothes"]
        if tag=="玻璃": words = ["玻璃杯","玻璃门","玻璃窗","glass"]
        if tag=="音乐采样": words = ["采样库","音乐采样","samples","sample"]
        if tag=="人声": words = [w for w in words if w not in ("human","humans","语言","人类","尖叫")]
        if tag=="转场": words = ["飕声","swipes","swooshes","swishes"]
        lines.append(" ".join([tag]+words))
    return "\n".join(lines)+"\n"+EXTRA

def labels_for(rules,title,filename,folders,labels,evidence,coarse,disc):
    result, basis = [], []
    fallback = []
    def add(words,why):
        new = [t for t in words if t not in result]
        if new:
            result.extend(dict.fromkeys(new))
            if why not in basis: basis.append(why)

    if evidence: add(rules.apply(evidence),"曲目表")
    for name in dict.fromkeys([title,filename]):
        text = re.sub(r"(?:yx\d+[-_ ]*)?轨道\s*\d+"," ",name,flags=re.I)
        text = re.sub(r"叮咚社|免费音效下载|下载站|爱给网"," ",text)
        text = re.sub(r"(?i)(footstep|impact|swing|hit)(woodweapon|wood|glass|grass|metal|stone|sword|musket|dirt|water|gravel|mud|snow|sand|concrete)",r"\1 \2",text)
        text = re.sub(r"(?i)combat[ _-]+boots?", "boots",text)
        text = re.sub(r"(?i)bass[ _-]+drum", "drum",text)
        if text!=name and "轨道" in name: fallback.append(("编号素材","文件名"))
        add(rules.apply(text),"文件名")

    clues = set(result)
    for why,items in (("目录",reversed(folders)),("Eagle标签",labels)):
        for key in dict.fromkeys(items):
            word = key.strip()
            if not word or word.endswith(".info"): continue
            if word in IGNORE:
                if word in EXACT: fallback.append((EXACT[word],why))
                continue
            if word not in EXACT and re.search(r"[/+&，、；]|(?:^|\s)and\s",word,re.I):
                continue
            if len(word)>38 and "音效" in word:
                word = word.split("】")[0] if word.startswith("【") else ""
            if not word: continue
            if word=="club" and not any(k in " ".join(folders) for k in ("战","武器","打斗","棍棒")): continue
            values = [EXACT[word]] if word in EXACT else list(rules.apply(word))
            if not values: continue
            for a,b in (("笑声","哭泣"),("开门","关门"),("男声","女声"),("鸟鸣","猫类")):
                if a in clues and b not in clues: values = [t for t in values if t!=b]
                if b in clues and a not in clues: values = [t for t in values if t!=a]
            if clues.intersection(("雨声","雷电","风声")) and "爆炸" not in clues:
                values = [t for t in values if t!="爆炸"]
            if clues.intersection(("斧头","弓箭","棍棒","长枪","枪炮","枪声","炮击")):
                values = [t for t in values if t not in ("刀剑","打斗","拳脚")]
            if len(values)>4 and len(word)>8: continue
            if set(result)-BROAD_FX and all(t in BROAD_FX for t in values):
                # A high-level folder is not evidence of another action or sound source.
                fallback.extend((t,why) for t in values)
            else: add(values,why)
    if coarse:
        add([VOLUME_TAGS.get(coarse,coarse)],"盘面分类")
    if not result and fallback: add([fallback[0][0]],fallback[0][1])
    if set(result).issubset({"挥动","兵器","金属","冲击","打斗","拟音","刀剑"}) and any(t=="刀剑" for t,_ in fallback):
        add(["刀剑"],next(why for t,why in fallback if t=="刀剑"))
    if not result and disc and 83<=disc<=126: add(["采样素材"],"盘面分类")
    if not result and evidence: add(["场景拟音"],"曲目表")

    def remove(*tags):
        result[:] = [x for x in result if x not in tags]
    def append(tag):
        if tag not in result: result.append(tag)
    combined = " ".join([title,filename,evidence])
    if re.search(r"\bfire\b",re.sub(r"[_0-9]+"," ",combined),re.I) and not set(result).intersection(("枪炮","枪声","子弹","兵器","炮击","号角","汽车","车辆","警报")):
        append("火焰")
    if "救火车" in combined or any("救火车" in item for item in folders+labels):
        if not re.search(r"火车站|railway|\btrain\b",combined,re.I): remove("轨道")
        append("车辆")
    if "飞机" in combined and not re.search("汽车|轿车|卡车",combined): remove("汽车")
    if disc>=83 and re.search(r"(?i)\bswing\b",combined.replace("_"," ")): remove("挥动")
    if "马匹" in result and set(result).intersection(("脚步","步行","奔跑","马蹄")):
        append("马蹄")
        remove("脚步","步行","奔跑")
    if set(result).intersection(("脚步","步行","高跟鞋","运动鞋","靴子","皮鞋","赤脚","拖鞋")):
        if "女声" in result: append("女性脚步")
        if "男声" in result: append("男性脚步")
        if not clues.intersection(("说话","喊叫","尖叫","笑声","哭泣","耳语")):
            remove("女声","男声","人声","童声","婴儿")
    if "怪物" in result and "喊叫" in result and not re.search("人声|男人|女人",combined):
        remove("喊叫","人声")
    if "鼠标" in combined: remove("动物")
    if "猫头鹰" in combined: remove("猫类","猫叫")
    if "门铃" in result: remove("敲门")
    if "动物" in result and "怪物" in result and "动物" not in combined: remove("动物")
    if "玻璃" in result and "陶瓷" in result and "玻璃" not in combined: remove("玻璃")
    if "蚊" in combined or "昆虫" in combined: remove("飞鸟")
    if "飞鸟" in result:
        remove("飞鸟")
        append("鸟鸣")
    if "布料" in result:
        remove("布料")
        append("衣料")
    if "摔落" in result:
        remove("摔落")
        append("掉落")
    if "拟音" in result and "人物动作" in result: remove("人物动作")
    if ("音乐采样" in result or "乐器" in result or (disc and disc>=83)):
        if re.search(r"(?i)\b(?:horn|horns)\b",combined): append("铜管采样")
        if re.search(r"(?i)(?:one|single)[ _-]?shots?",' '.join(folders)): append("单音采样")
        if re.search(r"(?i)\b(?:keyboards?|keys|pianos?)\b",combined.replace("_"," ")):
            append("键盘采样")
            remove("键盘","办公室")
    if "单音采样" in result: remove("循环采样")
    if re.search("动物|猫|狗|马匹|犬|虫鸣|鸟鸣|飞鸟"," ".join(result)) and not re.search("人声|男人|女性|男声|女声|小孩",combined):
        remove("人声","男声","女声")
    if "编号素材" in result and len(result)>1: remove("编号素材")
    if not result: result.append("音效待听")
    for _ in range(2):
        for parent,children in PARENTS.items():
            if any(x in result for x in children.split()): append(parent)
    if "脚步" in result:
        rank = ["脚步","步行","奔跑","行军","靴子","赤脚","皮鞋","运动鞋","高跟鞋","拖鞋"]
        result.sort(key=lambda s:rank.index(s) if s in rank else len(rank) if s in MATERIAL else len(rank)+1)
    else:
        result.sort(key=lambda s:0 if s in SPECIFIC else 2 if s in BROAD_FX else 1)
    tentative = bool(coarse or not basis or result[0] in ("音效待听","编号素材","场景拟音","采样素材")
                     or (not set(result)-BROAD_FX and "文件名" not in basis and "曲目表" not in basis))
    quality = "待复核" if tentative else ("多项线索" if len(basis)>1 else basis[0])
    return result,basis,quality
