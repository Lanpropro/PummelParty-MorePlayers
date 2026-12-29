# Pummel Party · 9–16 人好友私房

**MorePlayers 0.3.1 是本机棋盘测试版。** 允许第 1 席房主和 8–15 名原版 AI 开局。目前只适配原版「击鼓传弹」（Explosive Exchange）。验收终点为首轮棋盘、小游戏、结算发奖和第二轮开始。其他真人加入后只开放大厅。尚未验证多人跨机开局、持续多轮和整局终局。长期目标仍为 16 名真人各用一台电脑和一个 Steam 账号完成整局。

## 0.3.1 小游戏界面

- 「击鼓传弹」进行时，底部放大原版头像和名字，按两排居中，每排最多 8 名。个人模式按座位顺序排列。团队优先整队排在同一行，无法分成两排时在队伍框内分行。保留原版队色、队名、头像动画和淘汰标识。
- 结算把原版 3D 角色、名次和玩家名对齐到上下两排。奇数时上排多一人。个人奖励跟在对应角色下方，团队按原版队伍名次展示成员并在底部按队汇总奖励。并列不重叠，不改变原版奖励和行动次序。
- 本机用 16 人个人、16 人四队两局核对双排名单、结算与返回第二轮。测试组件临时缩短引信。个人局实测 16 个名次、每人结算一次，四队局分为 4/3/5/4。调整暗色名字、上下间距及奖励栏留白后按用户要求只做离线验证。共检查 2,346 种分队人数排列和 9–16 人的结算顺序。15 对 1 的队内换行尚未实机验证。头顶姓名与开启的聊天框仍可能遮挡局部内容。
- 后续界面小改优先用局部检查与现有截图验证，无需每次走整轮。下一步集中检查其他人数、极端分队和不同分辨率，再继续扩展小游戏。

## 怎么玩

- 从「多人游戏 → 创建游戏 → 游戏类型」选择「仅限好友 · 9–16人」或「仅限邀请 · 9–16人」。普通选项仍走原版。左侧放大本机角色，中央 5 列 × 3 行排其余座位，右侧保留原版设置。复用原版角色、定制、难度、就绪、移除、邀请和开始按钮。
- 点「添加 AI」8–15 次。16 是房间上限，按实际人数开局，允许中间空位。开局要求房主独占 Steam 房间、首席是本机玩家、其余在座的都是 AI、处于原版棋盘模式且未加载存档。倒计时关闭加入入口。AI 不占 Steam 连接。
- 房主用「单人/团队」箭头切换单人、2 队、3 队和 4 队。切换队数会重新均分，再用玩家卡片上的队伍箭头调整。允许不等人数，仍显示原版「团队不平衡」提醒。每队至少一人，新成员优先补人数最少的队。访客大厅依据已入座成员推断队数，末队为空时可能少显示一队。
- 房主用「地图」箭头切换原版棋盘。推荐人数沿用原版。没有逐一验证地图事件，工坊地图、规则组和读档暂未开放。
- **房主棋盘倍速**默认 1 倍，F7 提高，F6 降低，F5 恢复原速。提供 1、1.5、2、3 倍。仅在棋盘目标生成、回合准备、AI 行动和真人自动移动等阶段提速。真人掷骰、选路、使用道具及小游戏保持原速。Esc 菜单显示当前档位和按键，菜单打开时停止提速。沿用原版联机菜单的暂停规则。
- 棋盘个人排名每页 8 条，跟随当前行动者。用 Page Up 或 Page Down 翻页，下一位行动时重新跟随。团队按队显示，扩展原版队员标记与颜色。角色在场景中靠拢时，头顶姓名仍可能重叠。
- 小游戏按实际人数布置出生点、加载名单、头像和计分。仅为「击鼓传弹」补齐计时器，沿用原版时长。按原版规则计算并列和奖励，个人第 9 名起延续末位零钥匙，团队按原版队伍名次结算。未全局修改其他小游戏的人数上限。
- 实验局不写棋盘存档、重连记录、小游戏胜负和成就。原版仍可能保存偏好。安装包不含自动操作或自动退出功能。完成验收后请退出。
- [安装、操作与回退](INSTALL.md) 和插件 DLL 打入 `work/MorePlayers-0.3.1-lobby-test.zip`，不含临时实测组件、游戏文件或加载器。目标为 Steam Windows x64 Mono，Pummel Party 1.14.1k，BuildID 20246854。构建检查主程序集 SHA-256，启动检查模块版本标识。
- 全部真人参与者需安装同版插件与 [BepInEx 5.4.23.5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)。扩容受 [Steam 房间类型](https://partner.steamgames.com/doc/api/ISteamMatchmaking#ELobbyType)限制。测试模式在原有版本校验中增加版本后缀。未确认开发商明确允许这类联机插件，仅限获许可的私房测试。

## 0.3.0 本机实测与限制

2026-12-29 从 Steam 启动。临时测试组件触发原版好友建房及按钮事件，用本地非 AI 玩家的身份提交骰子动作，在岔路或交互时调用游戏内自动选择。测试直接调用倍速和翻页处理函数，未模拟实体键盘或手柄。未邀请其他真人，测试建房时临时关闭 UPnP。

| 实测组合 | 观察 |
| --- | --- |
| 9 人个人 · 冬日之光 | 添加 9 个 AI 后移除中间一席，切换地图后切回。第 2 页仅第 9 名。9 人各完成一次行动，小游戏使用正常引信和原速，随后结算并回到第二轮 |
| 16 人四队 · Pummel 镇 | 从冬日之光换图，逐次选择 2、3、4 队。手动调整到 4/3/5/4，16 人完成首轮并进入小游戏，四队均显示奖励，返回第二轮 |
| 12 人两队 · 冬日之光 | 6/6 分队，移走一名 AI 变 5/6，补回后恢复 6/6，手动换队到 7/5。两队结算并返回第二轮。首次发现真人输入首帧恢复延迟，修复后在 11 人和 16 人局复测 |
| 11 人三队 · Pummel 镇 | 4/4/3 试调到 4/0/7 时开局禁用，补回队员后恢复。按 4/3/4 结束首轮和小游戏并进入第二轮，真人三次进入选择状态均为 1 倍 |
| 16 人个人 · 冬日之光 | 正常引信，小游戏 7 分 13 秒后结束。16 个头像、四张图集四角透明。1 名胜者，名次 1–16 齐全。逐人检查原版结算调用、钥匙增量和待发道具数量，无重复或漏发。第二轮顺序值为 1–16，无重复。真人三次进入选择状态均为 1 倍 |
| 16 人两队 · 冬日之光 | 两队模式逐个添加 AI，8 人禁用开局，9–16 人逐档可开局。手动从 8/8 改到 15/1，棋盘列出 16 人，倍速提示位于回合数旁。初测发现单人队奖励遮住队名，给 1–2 人队的奖励栏预留三人宽度后复测，队名与图标已分开，回到第二轮 |

组队用例的临时测试组件将引信缩到 2.6 秒，专门检查出生、淘汰、分队、发奖和回棋盘。个人赛和安装版均保留原版计时。真人选择与小游戏的时间倍率均为 1，原版暂停时插件不覆盖其计时。首轮自 `PlayTurns` 到 `SelectingMinigame`，同图 16 人个人赛的本次 3 倍档用时 72 秒，旧版 0.2.0 原速记录为 202 秒。两局骰点和事件不同，不能将时间差视为固定收益。

0.2.1 已验证定制、头像透明、翻页跟随、岔路无输入设备时的回退与大厅退出。进入小游戏前按实际人数补齐出生点，必要时复位入场动画后偏离的 AI。退出程序时仍可见 `TMPro.TMP_SubMeshUI.UpdateMaterial` 与原版贴花渲染器清理异常。未验证其他插件共存、多台电脑、其他小游戏和完整终局。

以上为 0.3.0 迭代期间的实测。最终包复测了 15 对 1，五次真人选择均保持原速。10、13、14、15 人只在大厅验证了分队和开局按钮。最后退出后已移出测试组件，包内 DLL 与本机插件一致，主程序集、棋盘存档与解锁记录哈希未变。

### 离线检查与复现

PowerShell 7、Visual Studio 2022 Build Tools 的 Roslyn 编译器和正版游戏的 `PummelParty_Data/Managed`。将官方加载器包解压到 `work/BepInEx5/`，使 `BepInEx/core` 位于其下。使用自带的 HarmonyX 和 Mono.Cecil。接口核对使用 [ILSpyCmd 9.1.0.7988](https://www.nuget.org/packages/ilspycmd/9.1.0.7988)，构建无需该工具。

在本目录执行以下命令。打包会先编译并运行离线检查，成功后核对 ZIP 内两项文件的路径和内容哈希。可以单独执行 `build.ps1`、`test.ps1`，通过 `-Core`、`-Csc` 指定工具位置。

```powershell
$Managed = Read-Host 'PummelParty_Data/Managed'
./package.ps1 -Managed $Managed
```

离线测试使用内存副本。普通桌面进程直接注册补丁曾触发 `System.Security.SecurityException`，现隔离 Unity 原生调用、初始化、外观、翻译、原版展示数据与界面。未修改磁盘上的游戏程序集。

- 已注册 81 个补丁目标。检查容量和版本策略、14 个座位相关字段的分配、7 处容量判断，以及保留 8 项房间设置。非实验开局的测试大厅拦截倒计时、读档和加载关卡。另测房主和 8–15 名 AI 的开局条件、岔路空输入、16 个不同站位与每个本机座位的 5 × 3 排布。
- 覆盖空位、末位真人拦截、每个 9–16 人的分页边界、2–4 队记分栏高度、双向切队、并列与不均分奖励。模拟引擎时钟，检查真人开始选择的第一帧恢复原速、原版暂停不被覆盖。
- 服务端为房主与 15 个模拟客户端分配独立玩家编号和位置，拒绝第 17 个请求。客户端槽位容量按 8 → 16 → 8 切换。
- 预填前 8 席，逐席检查入座、重复请求、准备、取消、拒绝代改、离座和重新入座。第 9、16 席模拟掉线后人数降到 14。另测房主与 15 个 AI、房主离座重入及移除 AI。

## 2026-12-29 可行性调研

## 只让房主装 Mod 能否玩 16 人整局

**按本机 `1.14.1k` 的正常联机流程，可行性很低。** 即使房主扩大 Steam 大厅，另外 15 台原版电脑仍要识别各自的座位、显示其他玩家并处理小游戏。以下是 2026-12-29 对 BuildID `20246854` 的只读检查，未实测第 9 人加入时的具体表现。

- **每台电脑只查找前 8 个座位。** `MultiplayerLobbyController` 为座位归属、姓名、准备状态和队伍等分别分配了长度为 8 的网络数组。`GetLocalPlayerSlot` 在这 8 个座位中找不到本机玩家时返回 `-1`。`UpdateLobbyUI` 和 `GetActiveCount` 也只遍历 8 个位置。
- **小游戏另有人数限制。** `GameManager.RemoveIncompatibleMinigames` 会按实际人数移除超出人数范围的小游戏。`ModPlayerSpawn.CalculateMaxPlayersSupported` 只检查 1–8 人，`MinigameController.uiScore` 默认有 8 个位置。个人赛的小游戏名次奖励和道具表默认也只有 8 项。

### Steam 创意工坊

[工坊](https://steamcommunity.com/app/880940/workshop/)提供棋盘和小游戏。[官方分享说明](https://workshop.pummelparty.com/wiki/Tutorials/Creating_Your_First_Mod#Sharing_your_mod_with_others)确认，房主订阅并启用后，其他人进房时会自动下载可访问的作品，免去逐个手动订阅。未找到通过此机制给原版客户端加载 BepInEx 插件或增加大厅位置的官方接口。本机已有的 50 个工坊小游戏均标注 2–8 人，仅代表本机样本。

2026-12-29 在本游戏工坊精确搜索 `16 players`、`16人`、`人数上限`、`player limit`、`more than 8` 和 `host only` 均无结果。`more players` 的 4 条都只谈现有人数下的玩法。单搜 `16` 看过 13 条标题和摘要，其中 6 条因 Steam 限流未核对全文。未发现支持 16 名真人跨机整局的作品。

- MMustafaG 和 Sugra 的 [Welcome to the City](https://steamcommunity.com/sharedfiles/filedetails/?id=2937308555) 是射击小游戏。说明提到 4×4 或 8×8，未说明如何让第 9 至 16 名真人入座。
- Alm 的 [Player Counter](https://steamcommunity.com/sharedfiles/filedetails/?id=2903620131) 演示按已有玩家数调整玩法。Valatone 的 [Roll 16 to win!](https://steamcommunity.com/sharedfiles/filedetails/?id=3338110366) 中的 16 指掷骰目标。两者均未提供扩容功能。

## 最接近的现成方案

[原帖](https://github.com/huiawa/core/issues/1)创建于 2026-12-24，最后活动为 12 月 26 日。截至 12 月 29 日，作者公开说明仍为 `v0.1.0`，未见[后续版本发布](https://github.com/huiawa/pummel-party-16-/releases)。

[huiawa 的 Pummel Party 16 Players v0.1.0](https://github.com/huiawa/pummel-party-16-/blob/e5fc231b7a907abc46d537736f57ebc643bd3676/README.md) 要求全员安装同版 BepInEx 5 和插件。作者使用 Windows x64、Unity 2021.3.45 和 [BepInEx 5.4.23.5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)。运行环境与本机相近，未见相同游戏构建号的证明。

下表中的测试均为作者在 2026-12-24 报告的结果。测试环境只有一名真人房主，另有 15 个 AI。

| 环节 | 作者提供的证据 | 我们仍需验证 |
| --- | --- | --- |
| 好友大厅 | 16 个槽位，每页 8 个 | 第 9 至 16 名真人能否受邀加入，各端看到的姓名、位置和准备状态是否一致 |
| 棋盘 | 16 个角色完成首轮，可分成 4 队 | 多端行动顺序、道具和奖励是否同步，断线返回后是否恢复原位置 |
| 小游戏 | 16 人仅支持「击鼓传弹」。早期构建自然选中，发布构建由测试插件强制进入并完成结算、返回棋盘 | 发布包能否在正常流程进入和返回，能否扩展其他小游戏 |
| 整局结算 | 终局相关补丁只检查了编译与注册 | 16 名真人能否全部完成最后一轮，看到一致的排名和颁奖结果 |

### 发布物核对

只读检查了[作者原帖附件](https://github.com/huiawa/core/issues/1)。包内有 `PummelParty16.dll`、说明和校验清单。DLL 的 SHA-256 与清单一致，前缀符合作者描述的发布构建。校验结果只能用于识别版本，不能证明安全或兼容。

- ZIP SHA-256 为 `431E50E237C28061B48859697F22485FDAF9E086CA65EAF573387B746F9BAE1B`
- DLL SHA-256 为 `E8F1D913DDBA7124148539839125B438163808F6C9443D83A335AB8AC192F161`

[公开仓库的此次快照](https://github.com/huiawa/pummel-party-16-/tree/e5fc231b7a907abc46d537736f57ebc643bd3676) 仅有 README。仓库与附件中都未找到说明提到的源码、验证日志文件或明确的复用许可。先作为技术参考，避免直接将第三方 DLL 收入自己的成品或仓库。

## 本机与官方资料交叉核对

| 核对项 | 观察结果 | 对方案的影响 |
| --- | --- | --- |
| 运行环境 | Steam AppID `880940`，BuildID `20246854`，游戏 `1.14.1k`，Unity `2021.3.45f2`，Windows x64 Mono。根目录未见常规 BepInEx 或 MelonLoader 安装 | 可评估 [BepInEx 的 Unity Mono 方案](https://docs.bepinex.dev/master/articles/user_guide/installation/index.html)，仍需核对插件版本 |
| 房间人数 | [Steam 商店](https://store.steampowered.com/app/880940/Pummel_Party/?l=schinese) 标明上限 8 人。本机 `Assembly-CSharp.dll` 的 `GameManager.MAX_PLAYERS` 和 `MultiplayerLobbyController.SLOT_COUNT` 均为 8 | 至少要核对大厅和实际玩家槽位，不能仅凭菜单出现 16 就判定成功 |
| 联机 | [Steam 大厅接口](https://partner.steamgames.com/doc/api/ISteamMatchmaking#CreateLobby) 允许 16 名成员。本机另有 `NetGameServer.MaxConnections` 和 `NetSystem.MaxPlayers` | 平台房间容量无法证明游戏客户端能同步 16 名真人。AI 补位测不到远端连接 |
| 小游戏 | `StreamingAssets` 下 6 个小游戏模板和 4 个内置 Mod 的 `MinigameDefinitionData.json` 均标明 2–8 人。人数和玩家掩码也只列出前 8 位 | 官方[小游戏说明](https://workshop.pummelparty.com/wiki/Minigame_Mod)和[出生点规则](https://workshop.pummelparty.com/wiki/Player_Spawn_Component)涉及人数适配。要逐项验证出生、计分和排名 |
| 结算 | 本机存在 `PassTheBombController`、`UIMinigameResultScreen` 和 `EndScreenManager.SpawnSoloPlayers` 等作者提及的类型或成员 | 名称吻合只说明有对应功能，无法确认补丁实际生效 |

检索了 GitHub、Steam 创意工坊及讨论区、Thunderstore、Nexus Mods 和中英文社区。未找到有 16 名真人跨机完整对局证据的另一方案。仅房主安装的 [MinigameVariety](https://github.com/rentanmaru/pummel-party-mods/blob/main/thunderstore/MinigameVariety/README.md) 可优化小游戏轮换，依然按当前人数筛选，无法单独完成扩容。

## 全员安装一个插件后，哪些小游戏能批量适配

2026-12-29 只读核对 `1.14.1k`，BuildID `20246854`。以 16 名真人同时参与同一个小游戏为目标。尚未开发小游戏适配功能，未验证任何一款的 16 人联机兼容性。

**有机会把通用规则和个别修正放在同一插件里。** 玩家可以继续使用原工坊作品，插件在运行时处理兼容问题。能否保持安装简单、开销小，仍要看具体玩法和实测。只放宽 `MaxPlayers` 会让游戏选中原来被过滤的作品，无法补齐座位、赛道和计分逻辑。

### 工坊样本

本机 50 个工坊小游戏均标注 2–8 人。逐一核对场景中 418 个出生点组件的标识和配置，按开局可用的出生点分类，排除仅用于重生的点。所有组件的人数和玩家编号设置均未覆盖第 9–16 位。下表只估计开局排位的难度，不能换算成整局兼容率。

| 初始出生方式 | 作品数 | 可能的处理 |
| --- | ---: | --- |
| 共享圆周或直线 | 12 | 9 个等距圆周、2 条等距直线、1 个随机圆周。优先试用通用规则，检查站位间距、碰撞和场地边界 |
| 全员共用同一坐标 | 1 | 检查重叠是否影响操作 |
| 独立起点，前 8 名均可使用 | 13 | 每款有 8–15 个初始位置，需补足安全位置，检查出生是否公平 |
| 起点限定玩家编号或分组 | 24 | 其中 20 款在 8 人时每人恰好对应一个起点。先区分普通排位和绑定赛道、队友或角色的设计 |

本机 `ModPlayerSpawn.DetermineInitialSpawnPoints` 先按人数、再按玩家编号筛选，非共享起点用过即移除。等距圆周和直线按实际人数计算位置，重生另有筛选。官方[出生点说明](https://workshop.pummelparty.com/wiki/Player_Spawn_Component)和[小游戏规则](https://workshop.pummelparty.com/wiki/Mod_Settings#Minigame_Settings)也区分了开局、重生、结束条件和排名。若要求全员完赛，还要检查第 9–16 人能否触发终点。

例如，Fier Official 的 [Battle Royal Seasons](https://steamcommunity.com/sharedfiles/filedetails/?id=2899932997) 使用共享随机圆周起点，剩一人时结束，适合优先验证。Malcolm Justice 的 [dungeon duos](https://steamcommunity.com/sharedfiles/filedetails/?id=3474254064) 只有四条双人赛道，保留玩法需增加赛道并处理配对。以上仅作兼容性参考，不涉及重新分发作品。

### 原版小游戏

- 多款共用 `MinigameController.SpawnPlayers`。直线分散模式可按人数插值，默认模式会循环使用已有位置，8 个点放 16 人可能两人重叠。`RacerController` 另有长度为 8 的圈数、进度与排名数组，`PassTheBombController` 只生成 8 项炸弹计时数据，需分别处理。
- [官方用编辑器制作的四款内置小游戏](https://steamcommunity.com/games/880940/announcements/detail/3457104097702491078)也能按工坊规则分析。本机构建中，Pummel Punch 共享圆周起点，另有 4 个重生点。Foggy Fall 共享直线起点。House Hunting 有 11 个独立起点。Aftershock Arena 有 8 个按玩家编号绑定的起点，另有 10 个仅用于重生的点。
- [2019 年官方扩到 8 人](https://steamcommunity.com/games/880940/announcements/detail/1580124309511229479)时，38 款中有 30 款能容纳超过 4 人。[2022 年更新](https://store.steampowered.com/news/posts/?appids=880940&enddate=1682281737&feed=steam_community_announcements)又列出 8 款从 4 人升级到 8 人的小游戏。[组队更新](https://store.steampowered.com/news/posts/?appgroupname=Pummel+Party&appids=880940&enddate=1722207294&feed=steam_community_announcements)还为 Bouncing Balls 单独调整了场地和球门。个人和组队模式需要分别验证。

## 后续验证顺序

1. 在原版计时下继续测试组队模式、跨多轮发奖和二次进出小游戏，核对每轮只领一次奖励、顺序正确、无人丢失。排查同格角色姓名重叠和退出阶段异常。
2. 补测其他原版棋盘的特殊事件，在相同人数和地图下做多局用时对照。随后逐款检查原版及工坊小游戏的出生、重生、操作、计分和结算，按通过项开放轮换。
3. 真人测试先用两台电脑核对版本、邀请、准备、手动换队、地图同步和退出，再核对停用后普通大厅恢复。第 9 名真人加入时对照各端座位和状态，逐步加至 16 人。详见[验收清单](INSTALL.md)。
4. 当前真人开局保持关闭。多端棋盘同步、房主倍速同步、掉线重连、排名和整局验收须在开放前单独处理。
