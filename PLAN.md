# Milira: Expand Volunteers 开发计划

> 状态：规划定稿，未开工 · 目标版本 RimWorld 1.7 · 本文档为唯一开发依据，改动需同步更新

## 0. 项目概述

| 项 | 值 |
|---|---|
| 模组名 | Milira: Expand Volunteers（米莉拉拓展：义勇军） |
| packageId | `lzzd.MiliraExpandVolunteers`（可改） |
| 目标版本 | RimWorld 1.7（本机 1.7.9826，可直接构建测试） |
| 硬依赖 | `Ancot.MiliraRace`（Milira Race 本体，workshop 3256974620） |
| 可选依赖 | 无（次生核心采用方案 A 自建，不依赖民主之翼） |
| 命名空间 | `MiliraVolunteers`；Def 前缀 `Volun_` |

**定位**：建立在 Milira Race 之上的剧情+玩法扩展模组。讲述卡利多政变后天羽教会的起源真相，玩家营救被追杀的两名义勇军成员、建立义勇军指挥部，通过剧情推进解锁流放米莉拉招募与废品米莉安科技线。

**技术参考**（均已逆向研究，结论存档于会话记录）：
- BertEvent（3737987544）：`WorldComponent` + `Dictionary<string,Pawn>` + `LookMode.Reference` + `PassToWorld(KeepForever)` + `ForcefullyKeptPawns` + 周期重申的抗 GC 模式
- Ratkin ZHP（3452928337）：NPC 身份锁定（GeneratePawn Prefix/Postfix）、临时地图卸载救援（DeSpawn + PassToWorld）、WorldPawn 复用（`AllPawnsAlive` 按 kindDef+faction 匹配）、落图前必须 `RemovePawn`
- Ratkin Underground+（3613814532，1.7 源码可用）：建筑 ThingComp Gizmo → `Dialog` 窗口 → `GameComponent` 状态的电台 UI 模式；godMode 调试 Gizmo
- 原版 1.7 机制：`WorldPawnGC` 每 15000 tick 扫描；`FactionLeader`/`ForceKept`/`Colonist` 等为 critical 白名单；`ForcefullyKeptPawns` 随档保存

---

## 1. 世界观设定

### 1.1 时间线

| 阶段 | 事件 |
|---|---|
| ① 分歧时代 | 卡利多战后分裂：**温和派**（亲善共赢）vs **守旧派**（米莉拉至上），支持者数量相当 |
| ② 温和派执政 | 与温和人类交流，输出**非关键**技术（守旧派制衡）；派出 17 名**米莉拉修女**作为中介 → 这批人类成立**天羽教会**（本体 `Milira_AngelismChurch`，Spacer 科技由来），教义将米莉拉奉为神明；**米莉安技术自教会成立之初便被教义列为禁忌**（神之造物，凡人不可僭越） |
| ③ 假旗行动 | 守旧派联合激进派人类**伪装成天羽教会**，短时间突袭全部修女，协助修女的人类知情者一同遇害；参与者借"护教平乱"之功在教会内部上位 |
| ④ 大清洗 | 守旧派借民意夺权：温和派被处决/关押/流放；卡利多对地面所有派系宣战。教会将米莉安的进攻解释为**"神罚"**——当权的勾结派借神罚叙事巩固权力、掩盖真相、清理知情者家庭 |
| ⑤ 义勇军成立 | 饱受米莉拉袭击的各地群众为建立防线**自发组成义勇军**——不隶属任何势力的自卫组织（游戏内以独立友好派系 `Volun_Faction` 呈现）；薇拉与奥托先后加入 |
| ⑥ 模组当下 | 薇拉与奥托被米莉拉追杀 → 玩家介入 |

命名：温和派→**修会派**；守旧派→**肃正派**（可改）。

### 1.2 关键 NPC（占位名，用户待改）

#### 薇拉·灰雀（Vera Grayfinch）——女枪手
- 义勇军成员、头号枪手，**25 岁**（非创建者——义勇军由群众自发组成，她是后来加入者）
- 父母当年协助米莉拉修女、知晓内情，**在假旗行动中一同遇害**；失去父母庇护后，天羽教会高层（当权派）轻易地迫害她剩余的家人
- 她带着父母遗留的**密信残页**（守旧派与教会勾结派往来证据）加入义勇军——投奔足以**保护家人**的力量，也为有朝一日公开真相
- **痛恨的是米莉拉**：她自幼被教导米莉拉是神，发现"神罚"实为米莉拉守旧派的屠戮后信仰崩塌，恨意由此而来；对教会普通信众并无仇恨，对教会当权派保持警惕
- 寡言，枪不离身
- **背景故事**（BackstoryDef，童年+成年）：
  - 童年·唱诗班的灰雀：双亲死于官方口径的"神罚前夜"，她进了孤儿院最偏的厢房——高层早就知道她家知晓什么，只是一直不动声色地排挤：家人被调去边远教区，她在唱诗班里永远站最后一排。栅栏外是卫队靶场，她把弹弓玩成艺术，"灰雀"得名。加成：射击+4 驯兽+2 种植+2 社交-1
  - 成年·义勇军的断后者：十三岁够到卫队门坎，排挤也跟了进来——功劳被抹、晋升无门、最险的岗永远有她。直到整理双亲遗物翻出那半页密信残页，她才明白这份"关照"的来历。她带着残页翻出教会围墙，把十字徽章留在岗哨上。义勇军不问她从哪来：三次断后、七次掩护撤离，"灰雀"的名字比她本人先传遍防线。加成：射击+8 近战+4 医艺+5 建造+1 社交-1
- **基础技能值**：射击3 近战2 医艺2 社交1 建造1 制作1 研究1 艺术1 烹饪2 种植2 采矿1 驯兽1
- **初始技能（公式推导：基础+童年+成年，共 7 火，见 §3.3）**：射击15(大) 医艺7(大，战地急救) 近战6(小) 种植4(小) 驯兽3(小) 建造2 烹饪2 制作1 采矿1 研究1 艺术1 社交0（1-1-1 负截 0）
- 游戏性：Q1 救援目标；射击专精；密信残页是 Q4 证据链之一，Q4 后对话交代伏笔、家人获得义勇军庇护的收尾彩蛋

#### 奥托·维尔纳（Otto Werner，外号"扳手"）——男研究员
- 义勇军技术核心，废品米莉安之父，**28 岁**（后来加入者）
- 工程世家，祖父是当年受援第一批工程师，家中私藏半册米莉拉技术手札
- **米莉安技术自始就是教会禁忌，而奥托恰恰被这种禁忌科技吸引**——他的研究在教会中无处容身，遂离开天羽教会，加入不设技术禁令的义勇军
- 话痨、乐观、技术狂热
- **背景故事**：
  - 童年·车间里的禁书：祖父车间里拆散的钟表与半册手札；别的孩子背经文，他背传动图。加成：研究+4 制作+3 艺术+1 社交-1
  - 成年·义勇军的"扳手"：白日替教会修水泵钟楼、夜里拼装造物的日子在布道点了"僭越"之名后结束——他收拾工具箱，把祖父的半册手札贴身藏好，走出教会大门，没有回头。义勇军不设禁令不问出身，他在废墟与残骸间搭起工棚，用捡来的零件拼出第一台能站起来的"废品"。人们叫他"扳手"，他管那些造物叫"孩子们"。加成：研究+7 制作+5 建造+4 社交+3
- **基础技能值**：研究3 建造3 制作3 社交2 艺术2 采矿2 射击1 近战1 医艺1 烹饪1 种植1 驯兽1
- **初始技能（公式推导：基础+童年+成年，共 7 火，见 §3.3）**：研究14(大) 制作11(大) 社交4(大，话痨的成长型亲和) 建造7(小) 艺术3 采矿2 射击1 近战1 医艺1 烹饪1 种植1 驯兽1
- 游戏性：Q1 救援目标；高研究/建造；**废品科技线蓝图兑换人**（指挥部科技页）

#### 薇丝特拉，圣名"晨祷"（Vestra, called Matins）——米莉拉修女
- 17 名中介修女中最年轻者，**115 岁**（米莉拉长寿种，沉眠数十年）
- 假旗之夜重伤，被知晓内情的老执事藏入遗址地下室冷冻仓
- **她知晓内幕**：遇袭时目睹"教会制式"凶手，老执事抢救她时又告知了部分真相——她清楚这场屠杀是米莉拉守旧派假旗所为、教会当权派是帮凶
- 创伤内核：**不是恨错了人，而是无法面对族人的罪恶**——她把一生献给人类与米莉拉的沟通，而她的同族屠杀了她的同伴与朋友；说出真相会招来当权派灭口、令信众信仰崩塌，于是她选择沉默与沉眠
- 创伤 hediff**"不堪回首的过去"**：拒谈过去；见族人（米莉拉/米莉安）便想起那场屠杀 → 恐惧崩溃（详见 §2.4）
- Q4 攻陷监押要塞：密档铁证让真相大白，而更要紧的是——她在牢区看到还有这么多卡利多同胞因反对守旧派被关押在此，有人即将被押往卡利多处决。**罪恶之外还有抗争，她不是独自背负** → 移除创伤 hediff，换上**"光明美好的未来"**（崩溃阈值 -10%、疼痛偏移 -10%），成为**流放米莉拉联络人**
- **背景故事**：
  - 童年·米莉拉 云端圣咏队：卡利多的晨钟敲过三巡，圣咏队的和声漫过云海。她过目不忘：第七卷注疏背得一字不差，也把画册上每一张人类的脸记进心里——弯的眼睛、笑的皱纹，与云端的面孔如此不同。先生们说这孩子的心朝向地面，她把这当成赞美，还偷偷把一首圣咏填进了人类民谣的调子里；为此被罚抄经卷一整库，她抄完了，也背下来了。加成：艺术+4 社交+3 研究+2
  - 成年·米莉拉 第十七位修女：十七位下地的修女里她最年轻，请命书上只写了一句话："我想去听听他们自己怎么说。"此后数十年，她在人类社区缝合伤口、翻译术语、调解纠纷、守望播种；她的祈祷词用两种语言念，人类的孩子喊她"羽毛阿姨"。然后是那一夜：钟声不对，身披教袍的身影举起武器，她认出其中几张脸不属于任何教会。老执事把她塞进冷冻仓时只说了一句——"活下去。"仓门合拢，此后是长久的沉眠。加成：医艺+7 社交+5 研究+2
- **基础技能值**：医艺2 社交2 研究2 艺术2 种植2 射击1 近战1 建造1 制作1 烹饪1 采矿1 驯兽1
- **初始技能（公式推导，共 7 火，见 §3.3）**——
  基础等级：社交10(大) 医艺9(大) 研究6(小) 艺术6(小) 种植2 烹饪1(小) 射击1 近战1 建造1 制作1 采矿1 驯兽1
  有效等级（+米莉拉 aptitude）：研究 **14**（+8 研究超群）· 社交10 · 医艺9 · 艺术6 · 种植2 · 烹饪 **0**（-8，留火彩蛋：假以时日也能"能吃"）· 驯兽 **0**（-8）· 射击1 近战1 建造1 制作1 采矿1
- 游戏性：Q3 发现→加入；治愈前后两套行为；治愈后解锁流放米莉拉招募+据点米莉拉资源

**证据链闭环**：薇拉的密信残页 + 奥托的祖传手札 + 薇丝特拉的知情证词 = Q4 真相三块拼图。

### 1.3 天羽教会立场

- **教义核心**：米莉拉是神，米莉安的进攻是**神罚**——人类因罪受罚，需赎罪并寻求神的宽恕；**米莉安技术自教会成立之初便是禁忌**（神之造物，凡人不可僭越），这正是奥托被吸引又最终出走的原因
- **大多数教徒**：虔诚信众，至今仍在四处寻找"神的下落"（与本体教会设定衔接），对真相一无所知
- **当权派**：当年借与守旧派交易上位者的后代与同党，长期压制真相、清理知情者（薇拉与奥托的家庭因此出逃）
- **内部张力**：普通信众与当权派之间存在不可见的裂痕；Q4 真相公开后，教会的走向（分裂/清洗/变革）作为结局余韵，预留后续更新空间

### 1.4 流放米莉拉背景池（15 条普通成年背景，Q4 后招募的 `Volun_ExiledMilira` 随机池）

> 命名遵循本体格式"米莉拉 XXX"；童年背景复用本体 `Milira_BackstoryChild` 池。覆盖五类来源：温和派清洗受害者、地下抵抗者、监押要塞解救者、拒命叛逃者、普通不服从者。均不涉及假旗事件与健康状态。
> **数值基准（对齐本体）**：正值总和 13~15、不设负值（本体 19 条仅 1 条有负）、主项 6~10（本体专家型单值可达 10~14）。
> **厨子特例**：米莉拉 Xenotype 真实携带厨艺糟糕基因（烹饪 aptitude -8，见 §3.3 注 5）；`篝火的厨子`的烹饪 +8 是刻意设计——基础等级恰好抵消基因惩罚，达成"苦练到正常人水准"（有效 0）；其余背景一律不提供烹饪高值。**驯兽同理受 -8 惩罚**：背景池不再提供驯兽加成（会被抵消成无效数值），除厨子式的"克服"特例。

| # | 标题 | defName | 文案 | 加成 |
|---|---|---|---|---|
| 1 | 米莉拉 流放学者 | Volun_ExileAdult_Scholar | 温和派时期的学者，研究"与人类共存的社会学"。清洗那年她的著作被当众焚烧，本人改判流放——行刑官说这是仁慈。地面岁月里，她把论文写在羊皮纸、收据和一切能写字的东西背面。 | 研究+10 社交+2 艺术+2 |
| 2 | 米莉拉 叛逃军官 | Volun_ExileAdult_Deserter | 守旧派舰队的炮术军官。拒绝执行对地面难民营的齐射命令后，她带着座舰的钥匙叛逃——那把钥匙至今还挂在她颈间，一次也没用上。她不再为卡利多而战，但射击的本事还在。 | 射击+8 近战+4 社交+3 |
| 3 | 米莉拉 地下印刷工 | Volun_ExileAdult_Printer | 在卡利多底层经营一间地下印刷室，印温和派的传单和未被删改的经文。被举报那天，她把最后一册书塞进了排水管——书页泡烂了，字她都记得。 | 制作+8 艺术+4 研究+3 |
| 4 | 米莉拉 牢区的医者 | Volun_ExileAdult_JailDoctor | 因"资敌"入狱后，她成了监押要塞牢区的医生——用偷来的绷带、以物易物的药品和大量祈祷治疗同胞。押送处决名单上她名字后面的勾，被某位狱卒悄悄划掉了。她一直想知道那个人是谁。 | 医艺+8 社交+4 种植+3 |
| 5 | 米莉拉 不问来处的机械师 | Volun_ExileAdult_Mechanist | 卡利多地下网络里最好的修理匠，规矩只有一条：不问零件的来处，不问成品的去处。她给印刷室修过印机、给逃亡者修过假翼关节，最后栽在一次过于认真的维修上——某个零件的编号，指向了不该存在的名单。 | 制作+10 建造+4 研究+1 |
| 6 | 米莉拉 地下信使 | Volun_ExileAdult_Courier | 她在卡利多与地面据点之间传递未经审查的信件，七年没丢过一封。被捕入狱后她一个字也没说——信使的规矩：信比命重要。监押要塞的牢区里，她仍记得每一封经手的信该去往何处。 | 社交+6 射击+4 近战+2 研究+2 |
| 7 | 米莉拉 垦荒修士 | Volun_ExileAdult_Farmer | 修会的垦荒修士，信条是"食物不分种族"。他偷偷把卡利多的种子分给歉收的地面农庄，事发后被判"资敌"流放。他的口袋里永远揣着一把麦种——种下去，就还能长出来。 | 种植+8 烹饪+4 医艺+3 |
| 8 | 米莉拉 无名的鼓手 | Volun_ExileAdult_Drummer | 原军乐队鼓手，清洗后乐队解散、乐谱上缴。她用鼓点记住了每一位被押走同胞的名字——快板是活着的，慢板是死了的。行军鼓在她手里成了一册名录，没人读得懂，除了她自己。 | 艺术+8 社交+4 近战+2 |
| 9 | 米莉拉 被查禁的诗人 | Volun_ExileAdult_Poet | 她的第三本诗集在清洗那年成为禁书——罪名是"以隐喻动摇秩序"。有趣的是，禁令之后，手抄本反而传遍了卡利多的每一间阁楼。她现在为流放者们写诗：不押韵，但真实。 | 艺术+8 社交+5 研究+2 |
| 10 | 米莉拉 军旗织工 | Volun_ExileAdult_BannerWeaver | 她为守旧派的仪仗织了半辈子军旗，直到有人发现每面旗的旗角都织着一行小到看不清的名字——那些被抹去者的名字。审讯官问她为什么，她说：总得有人记得针脚数。 | 制作+8 艺术+5 社交+2 |
| 11 | 米莉拉 抗命的教员 | Volun_ExileAdult_Teacher | 学院的历史教员。新教材下发那天，她把旧讲义锁进讲桌，继续按原来的讲。第三次警告之后，讲桌被劈开，讲义被焚，她被流放。学生们记住了最后一课：历史不在课本里。 | 研究+10 社交+5 |
| 12 | 米莉拉 哨站的瞭望者 | Volun_ExileAdult_Watcher | 边境瞭望塔的观测员，职责是标记"威胁目标"。某夜她在报告里如实写下"热源为平民聚居点"，齐射被叫停，她也被带走。她的观测记录至今没有一行涂改。 | 射击+6 研究+4 社交+2 种植+2 |
| 13 | 米莉拉 废墟考古者 | Volun_ExileAdult_Archaeologist | 她研究大毁灭前的地面文明——未经批准的怀旧，在卡利多是罪。收缴文物那天，她把一枚人类文明的硬币含在嘴里，一直含到流放地。 | 研究+6 采矿+6 艺术+2 |
| 14 | 米莉拉 篝火的厨子 | Volun_ExileAdult_Cook | 米莉拉的味觉与厨房天生为敌——种族基因让她的厨艺常年徘徊在"可疑"的水准，军营里把她的饭当作非致命性威慑。几十年炊事生涯，她硬是把"能吃"练成了稳定发挥，这在米莉拉中近乎奇迹。某夜她给待审囚犯送了热饭，军法官翻遍条令，最终以"投毒"定罪。流放者对她的评价只有四个字：居然能吃。 | 烹饪+8 社交+4 医艺+2 |
| 15 | 米莉拉 夜航的领航员 | Volun_ExileAdult_Navigator | 空运船领航员，航线记录完美得可疑——完美地"绕开"了七次巡逻，把物资送到了不该去的地方。被查获时她解释那是气流问题；被判流放时她没再解释。 | 社交+4 研究+4 射击+5 制作+1 |

---

## 2. 功能系统总览

### 2.1 剧情任务链

| 章节 | 名称（暂定） | 触发节点（已定） | 内容 | 解锁 |
|---|---|---|---|---|
| Q1 | 火线救援 | **殖民者落地 1 天（60000 tick）后自动触发**（系统组件 tick 定时器，flag 防重）：创建**自动接受的任务**（参照原版流浪者加入式，无拒绝路径）+ 世界地图生成"遇袭营地" Site（**无时限、永久有效**）+ ChoiceLetter 求救信（按钮：标记地点跳镜头 / 稍后处理——均只关信，不影响任务与地点存在） | 玩家前往 Site：救下薇拉+奥托 → 对话树答谢 → 选一名殖民者任**义勇军将军**（挂 `Volun_GeneralRank` hediff）→ 二人加入玩家派系 | 奥托交付研究图 |
| — | 指挥部建立（流程，非任务） | Q1 完成时，奥托**交付研究图**：`Volun_Tech_Base` 研究由隐藏转为**可研究**，玩家在研究桌**完成该研究**后，指挥部方可建造；建成即义勇军系统全功能开放 | — | 义勇军系统 |
| Q3 | 废墟圣歌 | **解锁将军第一档能力（累计 500 点）后，再次打开指挥部界面时自动触发** | 守护逃往天羽教会遗址的难民 → 遗址隐藏地下室冷冻仓发现修女 → 加入但拒谈过去 | —（修女入队） |
| Q4 | 破晓攻坚 | **解锁将军第二档能力（累计 1500 点）后，再次打开指挥部界面时自动触发** | 攻陷米莉拉**监押要塞**——抓捕关押反对守旧派政策的地下米莉拉的监狱，定期将部分囚犯押往卡利多审判甚至处决，以威慑不服从者。攻陷后：缴获守旧派密档铁证（真相公开、当权派掩盖失败）+ **解救被关押的地下米莉拉** → 修女在牢区亲眼看到仍有这么多同胞与自己同一阵线，加之真相大白，心结解开：创伤 hediff 替换为"光明美好的未来"并讲述内幕；薇拉确认仇敌、为家人正名 | 流放米莉拉招募（被解救者即兵源叙事来源）、据点米莉拉资源、（剧情完结） |

**将军实现（hediff 方案，参照 Caravan Adventures 2558957509 的能力-载体绑定思路）**：
- `Volun_GeneralRank` HediffDef：`isBad=false`、`everCurableByItem=false`、`DisappearsOnDeath`——将军身份的唯一载体，随 pawn 序列化跨存档
- 自定义 `HediffComp_VolunGeneral : HediffComp`：`CompPostTick` 每 2500 tick 读 `VolunteerSystemComponent.totalPointsEarned`，跨过 500/1500/3000 阈值 → `pawn.abilities.GainAbility(对应 AbilityDef)` + 通知信 + 设 `GeneralAbilityTier` flag（供 Q3/Q4 触发检测）；`CompPostPostRemoved` 时 `RemoveAbility` 收回全部能力
- 不用原生 `HediffCompProperties_GiveAbility`（静态能力列表，无法渐进解锁）；领袖死亡 hediff 消失、能力自动回收，换领袖重挂即可

### 2.2 义勇军系统（核心循环）

```
接任务 → 义勇军点数 → ┬─ 建据点（大地图不可见）→ 每日资源产出（含转译核心）
                      ├─ 招募义勇军士兵（正式殖民者）
                      ├─ 兑换废品科技蓝图
                      └─ 累计点数里程碑 → 将军支援能力（500 / 1500 / 3000 三档）
```

- 入口：**义勇军指挥部建筑**，选中出 Gizmo 打开 `Dialog_VolunteerHQ`，四页签：任务 / 招募 / 据点 / 科技
- 义勇军 = 群众自发组成的自卫组织，世界观上**不隶属任何势力**，游戏内以独立友好派系 **`Volun_Faction`** 呈现（士兵与增援部队均隶属该派系）：**无定居点、对玩家恒定 100 好感**——呼应"地面共同战线"设定，义勇军不会因任何事件与玩家翻脸
- 义勇军士兵 = **正式殖民者**（以 `Volun_Faction` 生成→`SetFaction(OfPlayer)`→旅行抵达/空投）
- 据点 = `WorldComponent` 内纯数据（`IExposable` 列表），不建 WorldObject → 天然大地图不可见
- 将军 = Q1 选出的领袖殖民者身上的 `Volun_GeneralRank` hediff（详见 2.1 节将军实现：comp 动态授予三档能力）

### 2.3 废品（Scrap）米莉安科技线

世界观：奥托没有卡利多生产线，全靠残骸+半册手札拼装——不耗日凌晶与职阶芯片，以**转译核心**（子核转译适配米莉安架构）驱动，带宽极低、防护拙劣。

| 单位 | 科技 | 阶位 | 带宽 | 护甲 | 定位与技能 |
|---|---|---|---|---|---|
| 废品 1（Scrap-I） | 破旧废品 | 低阶 | **2**（本体士兵 I 为 3） | 低于士兵 I（自然防 5%/5%/60%，血量 0.85，移速 3.85） | 极廉价基础远程炮灰；配 `Volun_Scrap_LightArmor`（仅躯干/肩，24%/14%）、`Volun_Weapon_ScrapRifle`（实弹 8×3）；无背翼架；**任意远程武器** |
| 废品 2（Scrap-II） | 破旧废品 | 低阶 | **2** | 低于士兵 II（自然防 8%/8%/85%，血量 1.05，移速 4.10） | **强化+支援炮灰**：配工业黄对称 `Volun_Scrap_PlateArmor`（含颈部防护 36%/22%）、`Volun_Scrap_Goggle`（精准+1），可另配 `Volun_Weapon_ScrapArcCarbine`（7×2 + EMP 16 干扰，专克米莉安）；翼架不随单位生成；**任意远程武器** |
| 钩索（Grappler） | 猎手废品 | 中阶 | **3** | 更低 | **30 格内敌人勾拽至身边**，冷却快（需持 `Volun_Weapon_ScrapHarpoonGun`）；**任意远程武器** |
| 捕网（Netcaster） | 猎手废品 | 中阶 | **3** | 更低 | 掷出**范围 7 的网**，范围内移动能力 **0%** 持续 **5 秒**（需持 `Volun_Weapon_ScrapHarpoonGun`）；**任意远程武器** |
| 保镖（Bodyguard） | 米莉安护卫 | 中阶 | **3** | **属性 = 劣化版骑士 II**（本体 KnightII 降参：护甲×0.5、市值×0.4 量级） | 技能**劫持冲撞**：选中 5 格内一个敌人，携带其前进 7 格，在终点造成爆炸伤害（需持 `Volun_Weapon_ScrapGuardBaton`）；**任意近战武器** |
| 死侍（Deathstroke） | 米莉安护卫 | 高阶 | **5** | 更低 | 技能**跃击环形壁**：选中 15 格内一个单位，跳跃至目标造成一次伤害，并以该单位为圆心、**半径 5 升起空心圆石壁**（参照原版 Royalty 升壁；墙持续时长参数化，默认 25s；需持 `Volun_Weapon_ScrapDeathBlade`）；**任意近战武器** |
| 爆破手（Sapper） | 米莉安爆破手 | 高阶 | **5** | 更低 | 技能**集群布雷**：35 格内选择一点，在其半径 7 区域内**以间隔 3 布设地雷集群**；地雷被敌人踩中触发爆炸，**仅持续 30s** 后自动消失（需持 `Volun_Weapon_ScrapGrenadeLauncher`）；**任意远程武器** |
| 甲胄骑兵（Cuirassier） | 米莉安甲胄骑兵 | 高阶 | **5** | 更低 | **动能系统**：穿戴 `Volun_Scrap_CuirassierArmor`（无需头盔）方可蓄能，持续移动 5s 达 100%，移速最高 **+5.0**；拥有动能期间持 `Volun_Weapon_ScrapChargeLance` 对前方 **135°、范围 1.5** 敌人直接施加近战伤害 + **按体型曲线击退**并每次削减 **20%** 动能；满动能且持枪可施展**动能冲锋**（沿直线高速突进并对路径全敌造成伤害与击退，消耗全部动能）；**任意近战武器**。击退曲线：`格数 = round(bodySize^-0.9)` 下限 0（锚点：0.1 体型 8 格 / 1 体型 1 格 / 4 体型 0 格；指数 -0.9 为可调常量）；击退沿冲撞方向位移，落点取可站立格，不额外结算伤害 |

装备限制：
- 护甲：只能穿**基础米莉安内衬 + 废品系列专属低防护护甲**（apparel 白名单）
- 躯干配件：`Volun_ScrapWingPack` 是米莉安专用的可卸跳跃翼架，占 `Belt` 层，不替代护甲；完成 `Volun_Tech_Scrap1` 后在机械加工台制作。满载 3 次，每次最远 28 格，每 50 化合燃料补 1 次。选中己方米莉安后右键翼架穿戴、右键化合燃料补充；征召后跳跃，可用单位命令卸下。
- 武器与装备联动：培养舱出舱单位由本体 `Milian_Building_MechGestator_Notify_FormingCompleted_Patch` 清空随机生成的装备（只留培育袍），武器需玩家另造、手动配装；通过 Dev 或 `PawnKindDef` 直接生成时则自带对应护甲、头饰与武器，方便测试。沿用本体 `CompTargetableWeapon` 的远程/近战划分——**保镖、死侍、甲胄骑兵可装备任意近战武器**；废品 1/2、钩索、捕网、爆破手**可装备任意远程武器**。
  - **武器门控技能（非甲胄骑兵）**：技能图标常驻在操作栏，仅在装备对应废品武器时可用，未装备时置灰并提示所需武器：钩索（`Volun_Ability_Grapple`）/捕网（`Volun_Ability_Netcast`）→ `Volun_Weapon_ScrapHarpoonGun`；保镖（`Volun_Ability_HijackCharge`）→ `Volun_Weapon_ScrapGuardBaton`；死侍（`Volun_Ability_LeapWall`）→ `Volun_Weapon_ScrapDeathBlade`；爆破手（`Volun_Ability_ClusterMines`）→ `Volun_Weapon_ScrapGrenadeLauncher`。
  - **甲胄骑兵三层联动**：① 穿戴 `Volun_Scrap_CuirassierArmor`（无需头盔）激活 `Comp_VolunMomentum` 动能蓄力与最高 `+5.0` 移速加成（脱下护甲立即清零）；② 拥有动能期间仅在装备 `Volun_Weapon_ScrapChargeLance` 时直接对前方 135°、1.5 格内敌人施加近战伤害与击退（非攻击动作）并每次消耗 20% 动能；③ 满动能（100%）且穿甲持枪时解锁主动技能 `Volun_Ability_CuirassierCharge`（快速直线冲锋至多 16 格，对路径全敌造成 1.35× 近战伤害与击退，消耗全部动能；条件未满足时置灰并提示具体缺失项）。
- 外观：全系共用废品米莉安基础机体和站姿；单位图标不画手持武器，只用护甲、头饰和背部配件区分型号。
  - 米莉安护卫科技下，保镖穿护卫重板甲和钢盔，死侍穿专属叠片甲（`Volun_Scrap_DeathstrokeArmor`）和弦月盔（`Volun_Scrap_DeathstrokeHelm`）。两套分别限制穿戴对象，沿用同档材料、工时和防护数值。

解锁方式：指挥部科技页用**义勇军点数**买蓝图，前置树逐步解锁：

```
破旧废品(Volun_Tech_Scrap1) → 猎手废品(Volun_Tech_Scrap2) → ┬ 米莉安护卫(Volun_Tech_Scrap3)
                                                              ├ 米莉安爆破手(Volun_Tech_Scrap4)
                                                              └ 米莉安甲胄骑兵(Volun_Tech_Scrap5)
```

实现：照常定义 `ResearchProjectDef` 挂配方，买蓝图 = 系统内完成该研究（复用原版解锁逻辑）。

转译核心三档 = **方案 A 自建** `Volun_Transcore_Basic/Standard/High`：对应档位子核在子核编码器转译（打完仗攒子核→转译→拼废品的循环）；据点产出为补充途径。

### 2.4 修女机制

- **创伤 hediff `Volun_UnforgettablePast`（不堪回首的过去）**：拒绝谈论过去（她知晓内幕但无法面对族人的罪恶）；**禁社交互动**（patch `TryInteractWith` 时检查 `hediffSet.HasHediff`）、**5 格内存在米莉拉/米莉安时按概率触发 `Volun_PanicBreakdown`**（恐惧崩溃，躲藏/逃跑类 MentalState）——两项逻辑都绑定在本 hediff 的 comp 上，**治愈摘除即全部自动失效**
- 检测：挂在本 hediff 上的 `HediffComp` 每 250 tick 半径 5 格扫描（性能安全）
- 身份标记 `Volun_Marker_Sister` 独立保留（永久，治愈后仍在）
- 治愈（Q4）：移除 `Volun_UnforgettablePast` → 添加 **`Volun_BrightFuture`（光明美好的未来）**：`MentalBreakThreshold` -10%（statOffsets -0.1）+ **疼痛偏移 -10%**（stage `painOffset` -0.1）→ 对话树讲述经历

**三 NPC 固定特性**（生成时 `GainTrait` 锁定，全部用原版 trait，defName 制作时按 1.7 中译核对）：

| NPC | 特性 |
|---|---|
| 薇拉 | 乱开枪（ShootingAccuracy -1）、坚韧（Tough）、意志如钢（Nerves +2） |
| 奥托 | 聪明过人（TooSmart）、乐天派（NaturalMood +2）、工作狂（defName 待核对） |
| 薇丝特拉 | 亲外主义（Xenophile）、善良（Kind）、俊俏（Beauty +1）、过目不忘（GreatMemory） |

### 2.5 剧情演出与对话形式

| 场景 | 形式 |
|---|---|
| Q1 求救信 | **`ChoiceLetter`**（按钮："标记遇袭地点"跳镜头 / "稍后处理"——**均仅关信，任务与地点不受影响**；`CanDismissWithRightClick=false` 禁误删，参照 Wolfein AIPT 3741401546） |
| 结算信/指引信等通知 | `LetterDef` 普通信件 |
| Q1 结尾二人答谢、奥托交付研究图、Q3 修女拒谈、Q4 真相讲述 | **原版 `Dialog_NodeTree` 对话树**（代码内构建 `DiaNode`/`DiaOption`；Q4 长讲述用多节点"继续▸"翻页，三块证据各一节） |
| Q1 选领袖（动态列殖民者） | 自定义 `Dialog_ChooseLeader : Window`（原版对话树无动态列表能力；复用 RKU 窗口绘制结构） |
| 通讯台联系义勇军（对话奥托/薇拉、查支援冷却，可选） | Harmony Postfix 挂 `FactionDialogMaker.FactionDialogFor`，向原版通讯对话注入"联系义勇军"选项进入自定义子树（Wolfein AIPT 同款） |
| 指挥部系统交互（含奥托坐镇的科技页） | `Dialog_VolunteerHQ` 窗口内文本 |
| P7 可选演出增强 | JobDriver 走位读信/对话（BertEvent `JobDriver_ReadLetter` 同款） |

约定：对话本身**不落存档**（关窗即逝），剧情进度一律由 storyFlags 记录——存读档时任何对话中途都安全；对话文案与信件统一走 Keyed 翻译键。对话树构建技巧（Wolfein AIPT 验证）：选项用 `linkLateBind` 延迟绑定下一节点（点击时才构建，可反映实时状态如冷却/成败）、`action` 承载副作用、`Disable(reason)` 置灰不满足的选项、`resolveTree=true` 关闭整树。原版对话树支持节点配图（远古信号结局式插图）——若后续为三人绘制半身立绘可放入对话节点增强演出（可选）。若后期对话量膨胀（>30 处），再评估迁移到数据驱动的 DialogueNodeDef（ZHP 模式），当前量级（6-8 处）不值得引入新系统。

---

## 3. 技术架构

### 3.1 组件图

```
剧情层  VolunteersStoryComponent : WorldComponent
        ├─ storyNpcs: Dictionary<string,Pawn>（Gunner/Researcher/Sister）
        ├─ storyFlags: Dictionary<string,int>（Q1-Q4 进度、LeaderPawnId、SisterHealed…）
        ├─ GetOrCreateXxx()：懒生成 + 身份锁定
        └─ 抗GC：注册时 PassToWorld(KeepForever) + ForcefullyKeptPawns.Add
           + 每 2500 tick 重申（跳过：玩家派系/已Spawned/已Dead）

系统层  VolunteerSystemComponent : GameComponent
        ├─ points / totalPointsEarned（里程碑）
        ├─ outposts: List<VolunteerOutpost>（IExposable）
        ├─ missionPool / cooldowns / unlockedResearches
        ├─ GameComponentTick：据点每日产出结算
        └─ 剧情调度：Q1 落地定时器（60000 tick）；
           Q3/Q4 开窗检测（GeneralAbilityTier 达标 + 未触发 → 供指挥部开窗时查询）

入口层  Comp_VolunteerHQ : ThingComp（挂指挥部）
        └─ Gizmo → Find.WindowStack.Add(new Dialog_VolunteerHQ(parent))
           （开窗 action 先查询系统组件：有待触发的 Q3/Q4 → 先发任务信再开窗）

UI层    Dialog_VolunteerHQ : Window（四页签：任务/招募/据点/科技）

内容层  XML Defs + QuestScript + IncidentWorker + Site/GenStep + Harmony Patch
```

### 3.2 持久化与抗 GC 规范（强制）

1. 关键 NPC 一律由 `VolunteersStoryComponent` 持有，`ExposeData` 用 `LookMode.Reference`
2. 注册即 `PassToWorld(pawn, PawnDiscardDecideMode.KeepForever)`（自动进 `ForcefullyKeptPawns` 白名单并随档保存），再手动 `ForcefullyKeptPawns.Add` 双保险
3. 每 2500 tick 重申（< 原版 GC 周期 15000 tick）
4. NPC 落图前必须 `WorldPawns.RemovePawn()` 再 `GenSpawn.Spawn()`（防地图+世界双重持有）
5. 临时任务地图卸载前 `DeSpawn()` + `PassToWorld(KeepForever)` 救回
6. NPC 死亡：从 storyNpcs 清理并记 flag，**永不复活重刷**
7. 身份锁定：`PawnGenerator.GeneratePawn` Prefix（禁亲属/锁性别/锁请求参数）+ Postfix（固定姓名、背景、技能、外观）

### 3.3 技能锁定与生成时序（NPC 数值算法）

RimWorld 生成管线：①backstory skillGains（含随机浮动）→ ②年龄调整 → ③种族/基因修正（米莉拉烹饪 -8 等）→ 返回后由 GetOrCreate 后处理。

**严格公式模型**：

```
基础等级（SetSkill 钉）= 基础值(1~4) + 童年 skillGains + 成年 skillGains（负截 0）
有效等级（游戏内显示/使用）= 基础等级 + aptitude 基因修正（运行时叠加，不进 SetSkill）
米莉拉 aptitude（MiliraXenotype，全体米莉拉携带）：研究 +8（研究超群）/ 烹饪 -8（厨艺糟糕）/ 驯兽 -8（驯兽糟糕）
```

约定：
1. **固定背景**：`request.FixedChildhood / FixedAdulthood` 指定三人背景
2. **数值来源三层**：基础值（§1.2 各卡"基础技能值"表，阅历/教育叙事）+ 背景加成 + 基因修正——技能表不单独拍数值，全部按公式推导
3. **SetSkill 唯一职责**：生成后消除随机浮动，钉在公式值上（负值项截 0）
4. **数值基准**：背景单值 ≤10（本体专家级）、单条正和参照本体 10~19；剧情 NPC 背景总量允许 20~24（略超本体均值，特权明确标注）；基础值每项 1~4、总量 16~20
5. **基因查证结论（2026-12，最终版）**：米莉拉基因 = 基因 patch（3257000248）`MiliraXenotype`，patch 同时将其设为 `Milira_Faction` 默认 xenotype——**全体米莉拉携带**。技能相关：研究超群（aptitude +8）/ 厨艺糟糕（-8）/ 驯兽糟糕（-8，原版 `AptitudeTerrible` 模板）；博闻/谈判专家/慢条斯理等为 stat 修正不影响等级。aptitude 是运行时叠加层（`LevelIncludingAptitudes`），SetSkill 只钉基础值——**公式两段式，勿混**
6. 激情独立设定（7 火/人，见 §1.2），不受背景影响；薇丝特拉生成走 `MiliraXenotype`（种族默认），"同一人"基因天然一致，无需额外锁定

### 3.3 Def 命名规范

- 前缀 `Volun_`；废品单位 `Volun_Scrap_I / II / Grappler / Netcaster`
- 研究：`Volun_Tech_Base`（Q1 解锁指挥部）、`Volun_Tech_Scrap1`（破旧废品）、`Volun_Tech_Scrap2`（猎手废品）、`Volun_Tech_Scrap3`（高阶占位）
- 语言键：`MiliraVolunteers.*`

---

## 4. 目录结构（P0 建立）

```
Milira-Expand-Volunteers/
├── PLAN.md                     # 本文档
├── About/About.xml
├── LoadFolders.xml
├── .gitignore
├── Source/
│   ├── MiliraVolunteers.csproj # net472；引用本机1.7 Assembly-CSharp + UnityEngine + 0Harmony + Milira.dll
│   ├── build.sh
│   └── src/
│       ├── MiliraVolunteersMod.cs        # Mod入口：Harmony init、DefOf
│       ├── DefOf/VolunDefOf.cs
│       ├── Story/                        # 剧情层（P2）
│       ├── System/                       # 系统层（P3/P5）
│       ├── UI/                           # 窗口（P3）
│       ├── Quests/                       # 剧情链（P4）
│       ├── Scraps/                       # 废品科技线（P6）
│       └── Patches/
└── 1.7/
    ├── Assemblies/
    ├── Defs/
    │   ├── PawnKindDefs/     BackstoryDefs/   TraitDefs/
    │   ├── MentalStateDefs/  HediffDefs/      AbilityDefs/
    │   ├── ThingDefs_Buildings/  ThingDefs_Races/  ApparelDefs/
    │   ├── ResearchProjectDefs/  RecipeDefs/      SiteDefs/
    │   ├── QuestScriptDefs/  IncidentDefs/    FactionPatches/
    │   └── Miscellaneous/    ThoughtDefs/
    ├── Languages/ChineseSimplified/  Languages/English/
    └── Textures/
```

---

## 5. 阶段计划

> 每阶段完成定义（DoD）全部满足才进入下一阶段；顺序 P0→P7，P6 可按意愿与 P4/P5 互换。

### P0 工程搭建

**目标**：模组可加载、可编译、可调试的最小骨架。

任务清单：
1. 按第 4 节创建目录树与 `.gitignore`（忽略 `bin/ obj/ *.user .DS_Store`）
2. `About/About.xml`：packageId、supportedVersions 仅 1.7、modDependencies（Ancot.MiliraRace）、loadAfter
3. `LoadFolders.xml`：`<v1.7><li>1.7</li></v1.7>`
4. `MiliraVolunteers.csproj`：目标 net472，引用本机 1.7 的 `Assembly-CSharp.dll`、`UnityEngine.CoreModule.dll`、`0Harmony.dll`（NuGet LibreHarmony 或本地）、创意工坊 `Milira.dll`（Private=false）；输出复制到 `1.7/Assemblies/`
5. `build.sh`：`dotnet build` 封装 + 失败即停
6. `MiliraVolunteersMod.cs`：`Mod` 子类，静态构造 `new Harmony("lzzd.miliravolunteers").PatchAll()`，`Log.Message("[MiliraVolunteers] loaded")`
7. `git init` + 首次提交
8. Languages 骨架 + 最少 Keyed 条目

DoD：
- [ ] 游戏启用模组后日志出现 `[MiliraVolunteers] loaded`，无红字
- [ ] `./Source/build.sh` 一键编译成功
- [ ] git 仓库建立

### P1 XML 基础内容

**目标**：全部静态数据就位，可在 Dev 模式手动生成/触发一切实体。

任务清单：
1. `FactionDefs/Faction_Volunteers.xml`：`Volun_Faction` 义勇军派系——**无定居点、对玩家恒定 100 好感**（地面共同战线）：
   - `<settlementGenerationWeight>0</settlementGenerationWeight>`（世界生成不产生定居点，原版 Ancients 同款）+ `requiredCountAtGameStart=1`（派系实例仍存在）
   - `<playerInitialGoodwill>100</playerInitialGoodwill>` 固定初始好感、`naturalEnemy=false`
   - 不对外开战（无 raid 行为）、被宣战中的 `Milira_Faction` 视为敌对目标、科技等级与义勇军装备匹配（P1 时定）
2. `Patches/Patch_VolunGoodwillLock.cs`（本阶段唯一 C# 件，随 P0 工程编译）：恒定 100 好感锁定——
   - `Faction.TryAffectGoodwillWith` **Prefix**：一方为 `Volun_Faction` 且另一方为玩家 → 直接 return false（拦截一切好感变化，含玩家误伤义勇军）
   - `Faction.CheckReachNaturalGoodwill` Prefix：`Volun_Faction` 对玩家跳过自然回弹（参照 RKU `FactionGoodwill_Patch`，1.7 已验证可行）
3. `PawnKinds_Volunteers.xml`：`Volun_Gunner`（人类女，射击型 combatPower）、`Volun_Researcher`（人类男，研究型）、`Volun_Sister`（**Milira 种族**，kindDef 复制本体修会类）、`Volun_Soldier`（义勇军士兵池，隶属 `Volun_Faction`，按战斗等级 2-3 档）、`Volun_ExiledMilira`（流放米莉拉，Q4 后招募用）
4. `Backstories_Volunteers.xml`：**21 条 BackstoryDef**——三人各童年+成年共 6 条（按 §1.2 设定卡，薇丝特拉标题用"米莉拉 XXX"本体格式）+ 流放米莉拉成年池 15 条（§1.4 表，`Volun_ExileAdult_*`）
5. 三 NPC 固定特性：**不定义自定义 TraitDef**，全部使用原版 trait（见 §2.4 表；生成代码中 `GainTrait` 锁定；"工作狂"等 defName 按 1.7 中译核对）
6. `MentalState_Volunteers.xml`：`Volun_PanicBreakdown`（恐惧行为树挂逃跑/躲藏 worker，recoveryMessage、baseInspectLine）
7. `Hediffs_Volunteers.xml`：
    - `Volun_Marker_Sister`（身份标记，isBad=false 不可移除，永久）
    - `Volun_UnforgettablePast`（**不堪回首的过去（创伤）**：isBad=true、everCurableByItem=false；禁社交 patch 与恐惧检测 comp 都绑定于此，摘除即失效）
    - `Volun_BrightFuture`（**光明美好的未来**：isBad=false、everCurableByItem=false；`MentalBreakThreshold` statOffsets -0.1 + stage `painOffset` -0.1）
    - `Volun_NetBound`（捕网禁移 hediff，MoveSpeedFactor=0，5s 自然消退）
    - `Volun_GeneralRank`（**将军头衔 hediff**：isBad=false、everCurableByItem=false、DisappearsOnDeath；能力由 P5 的 `HediffComp_VolunGeneral` 动态授予，见 §2.1）
8. `Building_VolunHQ.xml`：`Volun_Headquarters`（3x3，costList 钢铁+零部件+组件，researchPrereq=Volun_Tech_Base，DesignationCategory 估算临时放"建筑"）
9. `ResearchProjects_Volunteers.xml`：`Volun_Tech_Base`（初始隐藏，Q1 研究图解锁为可研究，玩家研究完成后解锁指挥部建造）、`Volun_Tech_Scrap1~5`（隐藏，点数蓝图完成；前置链 1→2→{3,4,5}）
10. `Patch_MiliraFaction.xml`：`Milira_Faction` 加 `permanentEnemy=true`（P7 改为设置项开关）
11. ~~ThoughtDefs~~ 移至 P2：心情类 Thought 需要 C# ThoughtWorker（检查 hediff 存在）配套，与 P2 生成代码同批实现

DoD：
- [ ] 新世界生成 `Volun_Faction`：**地图上无任何定居点**、派系列表可见、可被 `Milira_Faction` 袭击
- [ ] 好感恒定 100：初始 100，Dev 触发扣好感事件/误伤义勇军成员后不下降、长期挂机不被自然回弹拉走
- [ ] Dev 模式 `SpawnPawn` 生成五类 pawn，着装/技能/背景正确
- [ ] 创伤/治愈/将军三类 hediff 可 `AddHediff` 且属性生效（崩溃阈值、疼痛偏移数值正确）；MentalState 可 `SetMentalState` 触发并恢复
- [ ] 建筑（临时解锁后）可建造可选中
- [ ] 全部文本有中英键，无缺失红字

### P2 NPC 持久化层

**目标**：三关键 NPC 生成一次后跨存档稳定存在，彻底免疫 WorldPawnGC。

任务清单：
1. `VolunDefOf.cs`：全部 Def 引用（pawnkind/trait/hediff/mentalstate/research…）
2. `Story/VolunteersStoryComponent.cs`：
   - 字段：`storyNpcs`、`storyFlags`、`tmpKeys/tmpValues`（Scribe 缓存）
   - `ExposeData()`：storyNpcs 用 `LookMode.Value/Reference`；PostLoadInit 时 `EnsureState()`（清理 null/Destroyed 项）
   - `GetOrCreateGunner/Researcher/Sister()`：懒生成（`ForceGenerateNewPawn`、`CanGeneratePawnRelations=false`、锁性别锁年龄、**`FixedChildhood/FixedAdulthood` 固定背景**）→ 清库存 → 固定 `NameTriple` → **固定特性（§2.4 表，`story.traits.allTraits.Clear()` 后逐个 `GainTrait`）** → **技能钉公式值（§3.3：`SetSkill` 消除随机浮动钉在"童年+成年+基因"推导值上，负值截 0）+ 激情锁定（7 火）** → 发型/外观设定→ Sister 生成后 `AddHediff(Volun_UnforgettablePast)` + `AddHediff(Volun_Marker_Sister)` → `RegisterStoryNpc()`
   - `RegisterStoryNpc()`：按 3.2 规范抗 GC 注册
   - `WorldComponentUpdate()`：每 2500 tick `ProtectRegisteredStoryNpcsFromGc()`（跳过玩家派系/Spawned/Dead）
   - flags 读写 API：`GetFlag/SetFlag`
3. `Patches/Patch_PawnGenerator_Volunteers.cs`：GeneratePawn Prefix+Postfix 身份锁定（三 pawnkind 命中才介入）
4. `Story/DevDebug.cs`：Dev 菜单（生成三人/查看GC状态/清档重置）
5. 单元式验证脚本（Dev 操作序列写入文档 P2 验证小节）

DoD：
- [ ] 生成三人 → 存档 → 读档：`loadID` 不变、姓名外观技能不变
- [ ] 公式一致性：实际技能等级 === §1.2 表（童年+成年+基因推导），背景详情页显示的 skillGains 与实际等级逐项对得上
- [ ] `Find.WorldPawns.ForcefullyKeptPawns` 包含三人
- [ ] Dev 加速 30000+ tick（跨两个 GC 周期），三人未被 Discard
- [ ] 修女加入玩家派系后重申逻辑正确跳过；死亡后 storyNpcs 清理且 `GetOrCreate` 返回 null

### P3 指挥部 + UI 骨架

**目标**：系统入口与四页窗口骨架可用，状态随档保存。

任务清单：
1. `System/VolunteerSystemComponent.cs`：points、totalPointsEarned、outposts、missionPool、cooldowns、unlockedResearches；`ExposeData()`；`GameComponentTick()`（据点结算占位空实现 + **Q1 落地定时器**：`TicksGame - 游戏开始tick >= 60000` 且 Q1 未触发 → 触发 Q1 信件，flag 防重）
2. `UI/Comp_VolunteerHQ.cs`：ThingComp；`CompGetGizmosExtra` 出 `Command_Action`（**无需权限检查**——建筑本身由 Q1 研究图解锁，建成即系统入口）；开窗 action 先查询系统组件**是否有待触发剧情**（Q3/Q4：`GeneralAbilityTier` 达标且未触发 → 先发任务信/生成 site，再开窗）
3. `UI/Dialog_VolunteerHQ.cs`：`Window` 子类，四页签框架（任务/招募/据点/科技），复用 RKU `Dialog_RKURadio` 的分页绘制结构；每页先画静态占位+真实数据绑定
4. godMode 调试 Gizmo 集：加点数 100/解锁全科技/清冷却/置位 GeneralAbilityTier（参照 RKU）
5. `Patches/Patch_HediffSocialBlock.cs`：`Volun_UnforgettablePast` 禁社交（patch `Pawn_InteractionsTracker.TryInteractWith` 前置拦截，判断 `pawn.health.hediffSet.HasHediff(Volun_UnforgettablePast)`——摘除 hediff 即自动恢复社交）

DoD：
- [ ] 手动完成 `Volun_Tech_Base` 建成指挥部后，Gizmo 可开窗
- [ ] Q1 定时器：新档落地 1 天自动出信（flag 防重，存读档安全）
- [ ] `GeneralAbilityTier` 置 1/2 后开窗 → Q3/Q4 任务信在开窗瞬间发出（各仅一次）
- [ ] 四页签切换正常，窗口缩放/关闭无异常
- [ ] 点数加减 → 存读档保持
- [ ] 带 `Volun_UnforgettablePast` 的 pawn 无法发起/接收社交互动（含安慰等）；摘除 hediff 后恢复

### P4 剧情链 Q1-Q4

**目标**：全剧情可从头玩到尾。

任务清单：
1. **Q1 触发与流程**：`Quests/QuestNode_Root_VolunRescue.cs` + QuestScriptDef——落地 1 天定时器（P3 已建）→ **创建自动接受的任务**（任务栏目标："前往遇袭地点救出两名义勇军成员"，无拒绝路径）+ `SiteDefs/Volun_RaidSite.xml`（遇袭营地，无时限永久有效，进图时才生成战斗）+ ChoiceLetter 求救信（见 §2.5）→ 玩家进 Site 地图：薇拉+奥托（从 StoryComponent 取，落图前 `RemovePawn`）被米莉拉小队围攻 → 击退 → 对话树答谢 → `Dialog_ChooseLeader`：列出玩家殖民者选择 → 选中者 **`AddHediff(Volun_GeneralRank)`**（将军 hediff）+ flag `LeaderPawnId` → **奥托交付研究图：`Volun_Tech_Base` 由隐藏转为可研究**（原版隐藏研究项目的发现机制，具体 API 以 1.7 反编译核对）+ 指引信 → 二人 `SetFaction(OfPlayer)`；玩家研究完成 → 指挥部可建造
2. **Q3**（触发：开指挥部时 `GeneralAbilityTier>=1` 且未触发）`SiteDefs/ChurchRuins.xml` + `GenStep_ChurchRuins.cs`（残破教堂预制布局+隐藏地下室：可交互冷冻仓 `Building_CryptPod`，`CompUsable` → 开仓：从 StoryComponent 取 Sister，`RemovePawn` 后 Spawn → 信件 → 她 `SetFaction(OfPlayer)`）+ 难民守护波次（Refugee 波 + 米莉拉袭击波）
   - `HediffComp_FearOfMilira.cs`：挂 `Volun_UnforgettablePast` 上（治愈摘除即检测自动停止），250 tick 扫半径 5 格 Milira/Milian race → 概率（基础 15%/次检测，参数化）触发 `Volun_PanicBreakdown`
3. **Q4**（触发：开指挥部时 `GeneralAbilityTier>=2` 且未触发）`SiteDefs/MiliraFortress.xml` **监押要塞** + `GenStep`（**牢房区：关押地下反对派米莉拉 NPC（可解救，含"即将押送处决"的氛围囚犯）** + 审讯/押送区 + 守军 + **密档终端** `Building_ArchiveTerminal`）→ 玩家攻陷并占领终端 → flag `FortressCleared` → **解救被关押米莉拉（叙事来源=流放米莉拉兵源；解救后部分加入玩家、部分送往据点社群）** → 修女治愈：随队在场则当场演出，否则回殖民地后首日触发——`RemoveHediff(Volun_UnforgettablePast)` + `AddHediff(Volun_BrightFuture)` + 长信件（三证据拼真相 + 牢区所见）→ flag `SisterHealed` → 解锁 `Volun_ExiledMilira` 招募 + 据点米莉拉资源产出类型
4. 剧情文案与演出：对话/信件形式按 §2.5 映射执行（`Dialog_NodeTree` 对话树 + `Dialog_ChooseLeader` 列表窗 + LetterDef 信件）；文案全部 Keyed（中文先行），Q4 真相讲述为三段式（薇拉密信/奥托手札/修女证词各一节）

DoD：
- [ ] 新开档：落地 1 天自动出 Q1 信→救援→选领袖（获将军 hediff）→二人入队→研究图交付后 `Volun_Tech_Base` 出现在研究屏→研究完成→指挥部可建造，全链无红字
- [ ] Q3：累计 500 点解锁将军一档后开窗触发任务信；遗址可进、难民守护胜负分支、冷冻仓开仓修女入队
- [ ] 修女在 5 格内有米莉拉/米莉安 时崩溃可复现；移出范围恢复；治愈后 hediff 替换、崩溃不再触发、社交恢复
- [ ] Q4：累计 1500 点解锁二档后开窗触发；监押要塞牢区可解救米莉拉（入队/入据点）；终端占领→修女治愈（随队当场/回巢补发两路径）→流放米莉拉可招募
- [ ] 各对话树（答谢/交付研究图/拒谈/真相讲述）开合正常；**对话中途存读档不丢剧情进度**（进度由 flag 记录）
- [ ] 中途存读档每个节点均安全（重点：Q1 进行时存档、Tier 达标但未开窗时存档）

### P5 义勇军循环

**目标**：任务→点数→消费的完整经济循环。

任务清单：
1. `System/VolunteerMissionDef.cs`（Def）+ 任务池：类型=护送/清剿/救援/物资；字段=难度/奖励点数/时长 tick/描述键；`GameComponentTick` 每 3 天刷新池（上限 3 条）
2. 任务执行（MVP 纸面模式，参照 RKU scan/rescue）：接取 → 计时 → 到点结算信（成功给点数/失败扣好感式惩罚）；难度高的生成一次性小地图任务（复用 Q3/Q4 的 GenStep 能力，可选做）
3. 招募页：点数+冷却 → 生成 `Volun_Soldier`（`PawnGenerationRequest`（Faction=`Volun_Faction`）→ `SetFaction(OfPlayer)` → 旅行者抵达事件）；Q4 后追加 `Volun_ExiledMilira` 条目（更贵）
4. `VolunteerOutpost.cs`：def 类型（普通/米莉拉（Q4 后）/混合）、等级、仓库 `List<ThingDefCount>`；建造消耗点数；每日 60000 tick 结算产出入仓；UI 领取 → 指挥部旁掉落/空投
5. 将军能力三档（**hediff 方案，见 §2.1**）：`AbilityDefs` 三项 + `Scraps/../HediffComp_VolunGeneral.cs`（挂 `Volun_GeneralRank`：每 2500 tick 检查 totalPointsEarned，跨阈值 `pawn.abilities.GainAbility` + 信 + 设 `GeneralAbilityTier` flag；移除时 `RemoveAbility` 收回）。能力内容：累计 500=呼叫一个班义勇军增援（空投 4 名友军 Volun_Soldier，战斗结束离场）、1500=强化（8 名+装备升级）、3000=全线支援（12 名+一次轨道支援打击参照本体 Milira 轨道炮能力）；实现用 `IncidentWorker` 友军 raid+DropPods
6. 数值表 v1（写入 `Defs/Miscellaneous/BalanceSheet.md` 供平衡）：任务 10-40 点、士兵 100、流放米莉拉 250、据点 200/级、日产出按类型 20-60 银价折算、里程碑 500/1500/3000

DoD：
- [ ] 接任务→等计时→结算点数，全流程 UI 内完成
- [ ] 招募士兵抵达入队为正常殖民者，可工作可编队
- [ ] 据点建造/升级/产出/领取 闭环；存读档后据点与仓库完好
- [ ] 三档将军能力可施放，增援战斗结束离场不残留
- [ ] 数值表存在且代码常量与表一致

### P6 废品科技线

**目标**：四型废品米莉安可造可用，两科技可兑换。

任务清单：
1. 转译核心三档（`Volun_Transcore_Basic/Standard/High`）+ 图标；**设定（用户定稿）**：奥托家族发现米莉安技术（基于米莉拉身体结构）与标准机械科技（基于智人身体结构）并非不可互通，只是架构与材料互斥、米莉安材料金贵致直连从未成功；奥托的转译适配法把子核重编为米莉安可用驱动核心——性能折损明显，但摆脱卡利多材料封锁、**可无限制制造**。三档由对应子核（基础/标准/高级）在子核编码器转译；低阶（废品1/2，Scrap1）←基础、中阶（钩索/捕网/保镖，Scrap2/3，带宽3）←标准、高阶（死侍/爆破手/甲胄骑兵，Scrap3/4/5，带宽5）←高级（与 §2.3 分阶表一致）；据点产出作为补充途径（P6）
2. `ThingDefs_Races/Race_ScrapMilian.xml`：八单位，复制本体 PawnI/II 结构降参：`BandwidthCost` 2/2/3/3/3/5/5/5（低/中/高三档，全线低于本体同位）、`ArmorRating_*` 士兵系列 *0.5、MarketValue *0.4、寿命/维护成本降低；沿用本体 `CompTargetableWeapon` 远程/近战通用配装（不限制废品专属武器池），对应技能通过 `CompAbilityEffect_RequireWeapon` 门控（未持对应武器时置灰）；**先读本体 `Apparel_Milian` 与 `Buildings_Deploy` 源码确认着装限制与部署机制再动手**（P6 风险项）
3. `ApparelDefs/ScrapArmor.xml`：废品护甲 2 件（轻甲/防护板）+ 白名单（废品系列仅可穿：基础米莉安内衬 + 本系列）；实现按本体 apparel 过滤机制（若本体用 HAR/comp 过滤则同样式接入）。**2026-12-16 定稿（用户确认）：全套 11 件护甲改为 Metallic 可选材料**（`costStuffCount` 沿用原钢耗，塑钢/零件保留固定成本）；系数梯度拉开：甲胄骑兵胸甲 0.60 > 尖盔 0.45 > 护卫板甲 0.40 > 重面盔 0.30 > 爆破甲 0.25（远程线最高）> 防爆镜 0.18 > 防护板/猎手 0.15 > 轻甲/测距镜 0.12 > 护目镜 0.10；基础值 = 原固定值 − 系数×钢 0.9（钢制成品≈原值；骑兵/尖盔热防护因系数×钢热 0.60 超原值而小幅上调）；曜钢成品骑兵胸甲锐防 75% 仍低于本体守卫者曜钢 77.5%
4. 钩索 `Volun_Scrap_Grappler`：`Volun_Ability_Grapple` + `CompAbilityEffect_VolunGrapple` + `CompAbilityEffect_RequireWeapon`（需持 `Volun_Weapon_ScrapHarpoonGun`，30 格射程，命中后将目标牵引至邻格并施加 60 tick 硬直）
5. 捕网 `Volun_Scrap_Netcaster`：`Volun_Ability_Netcast` + `CompAbilityEffect_VolunNetcast` + `CompAbilityEffect_RequireWeapon`（需持 `Volun_Weapon_ScrapHarpoonGun`，半径 7 格施加 `Volun_NetBound` 300 tick 禁移）
6. 科技页：点数买蓝图（前置树 Scrap1→Scrap2）→ `Find.ResearchManager` 完成对应 project；已拥有/前置未满 UI 置灰
7. 制作配方：八单位制作台（本体米莉安制造建筑，P6 开工时确认）costList：次生核心 + 废钢 + 零部件（**不含日凌晶/职阶芯片**）
8. 保镖 `Volun_Scrap_Bodyguard`：属性按本体 KnightII 降参（P6 开工时读本体 `Race_Milian_Knight` 提取基准）；技能"劫持冲撞"= `Volun_Ability_HijackCharge` + `CompAbilityEffect_VolunHijackCharge` + `CompAbilityEffect_RequireWeapon`（需持 `Volun_Weapon_ScrapGuardBaton`；选 5 格内敌人 → 施放者与目标一同突进 7 格 → 终点 `GenExplosion.DoExplosion` 爆炸结算，施放者豁免）
9. 死侍 `Volun_Scrap_Deathstroke`：技能"跃击环形壁"= `Volun_Ability_LeapWall` + `CompAbilityEffect_VolunLeapWall` + `CompAbilityEffect_RequireWeapon`（需持 `Volun_Weapon_ScrapDeathBlade`；15 格选目标 → 跃击命中一次近战伤害 → 目标周围半径 5 升起临时环形石壁 `Volun_ScrapRingWall`，`Comp_VolunTimedDespawn` 默认 25s 后坍塌）
10. 爆破手 `Volun_Scrap_Sapper`：技能"集群布雷"= `Volun_Ability_ClusterMines` + `CompAbilityEffect_VolunClusterMines` + `CompAbilityEffect_RequireWeapon`（需持 `Volun_Weapon_ScrapGrenadeLauncher`；35 格选点 → 半径 7 圆域内间隔 3 布设 `Volun_ScrapClusterMine`，敌方触发爆炸、30s 到期自毁）
11. 甲胄骑兵 `Volun_Scrap_Cuirassier`：`Comp_VolunMomentum` + `StatPart_VolunMomentum` + `Volun_Momentum` hediff——仅当穿戴 `Volun_Scrap_CuirassierArmor`（无需头盔）时检测 `pather.MovingNow` 积累动能（5s 满 100%，脱甲清零，线性映射 `MoveSpeed` 0→+5.0）；拥有动能期间仅当装备 `Volun_Weapon_ScrapChargeLance` 时自动扫描前方 135°、范围 1.5 内敌对 pawn 直接施加一次近战伤害 + 体型击退（`格数 = round(pawn.BodySize^-0.9)`，非攻击动作）并每次削减 20% 动能；满动能且穿甲持枪时解锁主动技能 `Volun_Ability_CuirassierCharge` / `PawnFlyer_VolunCuirassierCharge`（直线高速冲锋至多 16 格，对路径全敌造成 1.35× 近战伤害与击退，消耗全部动能；条件缺失时置灰提示；`PostSpawnSetup` 自动为旧存档单位补授技能）

DoD：
- [ ] 科技页买蓝图→研究完成→配方出现，无研究桌参与
- [ ] 八单位可制造、带宽占用 2/2/3/3/3/5/5/5 正确（`GetBandwidthCost` 验证）；近战系可任意装备近战武器、远程系可任意装备远程武器，未持对应废品武器时技能按钮置灰
- [ ] 甲胄骑兵三层联动：脱下冲锋甲动能归零；无骑枪时不触发被动冲撞且冲锋技能置灰；满动能+穿甲+持骑枪时可施放直线冲锋并横扫路径敌人
- [ ] 钩索 30 格勾人、冷却短；捕网范围 7 禁移 5 秒后自动恢复
- [ ] 废品仅能穿限定护甲；本体正规米莉安不受影响
- [ ] 次生核心两条产出途径可用

### P7 打磨与发布

任务清单：
1. Mod 设置（`VolunteersModSettings`）：宣战开关（读设置决定 patch 生效，改为运行时 `Faction` good will 处理或 PatchOperations）、崩溃触发频率倍率、数值倍率
2. 双语补齐：全部 Keyed/DefInjected 英文化；翻译键命名审查
3. 存档兼容：模拟"旧版本档升新版模组"路径（版本号字段 + 迁移逻辑）；卸载模组读档不炸（Def 缺失容错）
4. Debug Gizmo 审查收口；`Debug` 面板注册剧情跳关命令
5. README（创意工坊文案：中英、依赖声明、FAQ）；发布打包脚本（zip 排除 Source/PDB）

DoD：
- [ ] 设置项全部生效并可持久化
- [ ] 中英切换无缺键红字
- [ ] 升级/卸载存档测试通过
- [ ] 打包产物在本机纯净 1.7 + 本体环境下完整跑通 Q1-Q4 + 系统循环

---

## 6. 待定决策清单（开工前/中需用户拍板）

| # | 事项 | 状态 |
|---|---|---|
| 1 | 三 NPC 姓名/背景细节修改 | 用户提供 1.2 节改稿 |
| 2 | 捕网"范围 7"= 半径还是直径 | 默认半径 7（参数化可改） |
| 3 | 次生核心方案 A（自建）/B（引用民主之翼） | 默认 A |
| 4 | ~~高阶废品科技内容~~ 已定：护卫/爆破手/甲胄骑兵三科技四单位（§2.3） | 已完成 |
| 5 | packageId / 作者署名 / 创意工坊分类 | 默认 `lzzd.MiliraExpandVolunteers` |
| 6 | 将军三档支援的具体规模数值 | P5 数值表审定时确认 |
| 7 | Q3 难民守护失败分支后果（仅点数损失 or NPC 死亡风险） | 默认：难民死亡+点数损失，修女线不受阻 |

## 7. 风险与依赖注意事项

1. **本体米莉安着装/部署机制已核实**（2026-12，Milira 1.7 `Milira.dll`）：`MilianUtility.IsMilian` 仅判 `body == Milian_Body && IsMechanoid`；护甲权限由 `Milira.CompTargetable_Milian.targetableMilianPawnkinds` 控制（须通过 patch 将废品追加到 `Milian_Lining`）；武器装备由 `Milira.CompTargetableWeapon.Available`（右键与 `PawnColumnWorker_EquipmentMilian` 共用）按远程/近战通用判定，不再额外锁废品标签，转而通过 `CompAbilityEffect_RequireWeapon` 与 `Comp_VolunMomentum` 做技能/机制的装备门控；头部渲染由 `PawnRenderNode_MilianHead` 硬编码，需继承覆写 `PawnRenderNode_ScrapMilianHead`；`Building_MechGestator.Notify_FormingCompleted` 后处理强穿羽线内衬，由低优先级 Postfix 剥离；废品培育配方双挂 `MechGestator` 与 `Milian_Gestator`。
2. **1.7 API 变动**：涉及窗口/研究/带宽的 API 以本机 1.7 反编译为准；RKU 1.7 源码作同行参照
3. **修女禁社交**：trait 无法原生禁互动，P3 的 Harmony patch 需覆盖发起与接收两侧，并处理"被安慰"等边缘交互
4. **派系宣战 patch 的卸载安全**：permanentEnemy 直接改本体 def，卸载模组后已生成的存档里敌对关系残留——P7 设置项用 goodwill 修正兜底
5. **性能**：修女 250 tick 扫描、据点每日结算、任务池刷新均为低频 tick，无帧率风险；避免在 UI 绘制内做 LINQ 分配（参照 RKU 窗口的缓存字符串做法）
6. **抗 GC 回归测试**：每次涉及 storyNpcs 的改动后，重复 P2 DoD 的三项验证（存读一致/白名单在册/长挂机存活）
