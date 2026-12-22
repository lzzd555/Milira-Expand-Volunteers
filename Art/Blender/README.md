# 废品米莉安灰模

下载并解压整个目录，直接打开想看的装备工程即可试穿。请将 `ScrapMilian.blend` 与下表中的七套装备放在同一目录。它们都通过相对路径引用这份机体。

![共享机体与七套装备的同尺度预览](overview.png)

| Blender 工程 | 内容 |
| --- | --- |
| [ScrapMilian.blend](ScrapMilian.blend) | 共享机体、头部、耳翼、简化短发与机械背翼 |
| [ScrapI.blend](ScrapI.blend) | 废品 1 轻甲，无头具 |
| [ScrapII.blend](ScrapII.blend) | 废品 2 板甲与焊接护目镜 |
| [Hunter.blend](Hunter.blend) | 钩索和捕网两种猎手共用的胸挂、工具包与双灯护目镜 |
| [Guard.blend](Guard.blend) | 保镖的战地头盔与铆接板甲 |
| [Deathstroke.blend](Deathstroke.blend) | 死侍的月牙兜、面甲和分层裙甲 |
| [Sapper.blend](Sapper.blend) | 爆破手的防爆护目镜、高领甲与腰包 |
| [Cuirassier.blend](Cuirassier.blend) | 甲胄骑兵的封闭头盔、动力甲、腰侧推进器与裙甲 |

## 在 Blender 中查看

- 时间线的第 1、25、49、73 帧分别对应正面、朝右、背面、朝左。播放 1 至 96 帧可环绕查看。
- 在大纲视图切换集合的可见性。`01` 是头具，`02` 是护甲。`M01` 至 `M05` 依次是躯干与腿、头部、耳翼、短发、背翼。隐藏全部 M 集合即可单看装备。
- 如需修改共用身形，编辑并保存 `ScrapMilian.blend`，再重新打开对应装备工程。只想修改一套护甲时，在该工程内编辑 `02` 集合即可。

## 单独查看废品 2

以下两份工程已移除共享机体链接，可以只下载其中一个。

- [ScrapII-Armor.blend](Standalone/ScrapII-Armor.blend) 仅含板甲，方便检查肩甲、腹板与腰甲的遮挡。
- [ScrapII-Gear.blend](Standalone/ScrapII-Gear.blend) 包含板甲和护目镜。

灰模用于检查造型与穿戴比例，预览使用 Blender 4.5.3 渲染。游戏读取的成品贴图在 [1.7/Textures/Volun/Scrap](../../1.7/Textures/Volun/Scrap)，无需 Blender 即可运行模组。
