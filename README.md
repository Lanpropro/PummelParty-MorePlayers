# Pummel Party · 16 人好友私房

**MorePlayers 0.1.0 大厅测试版已打包，离线检查通过。尚未安装、启动游戏或进行 Steam 联机实测。**

**目标是 16 名真人，各自用一台电脑和一个 Steam 账号，在好友房完成整局游戏。** 目前有社区原型能让 16 个角色参与部分玩法。尚无充分证据表明 16 个独立客户端能稳定加入、同步和完成终局。

## 0.1.0 大厅测试版

本阶段确定全员安装同版插件，限 Steam 好友或仅邀请房间。只测第 9–16 名真人入座、准备、退出与重新入座。房主在在线建房页面按 F8 启用，客人通过 Steam 邀请加入。测试房采用两列 16 席面板，锁定开局、读档与 AI。普通房默认沿用游戏原来的容量。

- 候选包位于 `work/MorePlayers-0.1.0-lobby-test.zip`，内含 `BepInEx/plugins/MorePlayers/MorePlayers.dll` 和 [安装、验收与回退说明](INSTALL.md)。不含原游戏、加载器或第三方插件。候选包仅保留在工作区，待实测后再决定交付。
- 插件独立实现，面向 Windows x64 Mono，Pummel Party `1.14.1k`，BuildID `20246854`。构建时核对游戏主程序集 SHA-256，运行时检查模块版本标识。游戏更新后需要重新核对。
- 仅使用 [BepInEx 5.4.23.5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) 及其自带的 HarmonyX 加载插件。游戏的官方工坊说明覆盖棋盘和小游戏，未确认开发商明确允许这种联机插件。仅限获许可的私房测试。

### 实现与证据

| 范围 | 已做的工作 | 尚需实测 |
| --- | --- | --- |
| 建房和邀请 | 检查 [Steam 房间类型](https://partner.steamgames.com/doc/api/ISteamMatchmaking#ELobbyType)，调整成员上限、游戏连接数和玩家槽位。测试中给游戏版本加 `-GJLobby-0.1.0`，供原有版本检查区分客户端 | Steam 建房回调、邀请、网络中继、版本不匹配时是否拒绝加入。版本标记不能认证身份 |
| 大厅和退出 | 针对性调整 14 个座位相关字段的分配与 7 处容量判断，保留原来的 8 项房间设置。使用原有入座、准备和离座请求，退出后恢复容量配置 | Unity 里能否正确显示和操作面板、16 台电脑的同步、掉线与退房后重建普通房 |
| 禁止开局 | 测试房隐藏原版大厅控件，拦截启动按钮、倒计时、读档、关卡加载和 AI。跳过原版大厅中的小游戏和工坊准备流程 | 全员准备、键鼠和手柄操作时持续停留在大厅 |

离线检查使用本地程序集的内存副本。在普通桌面进程直接注册全部补丁曾因缺少 Unity 原生接口触发 `System.Security.SecurityException`。测试进程现将引擎原生调用替换为抛错或空日志，隔离游戏初始化、外观选择、玩家展示数据、翻译和原版界面。未修改磁盘上的游戏文件。这些检查不能覆盖 Unity 生命周期、网络传输或真人操作。

- 已在该测试进程注册 34 个补丁目标，检查普通模式、测试模式、普通模式的容量和版本策略。调用倒计时、读档、加载关卡和添加 AI 入口均被拦截。
- 游戏服务端逻辑为房主和 15 个模拟客户端分配独立玩家编号与位置，第 17 个请求被拒。客户端槽位容量按 8 → 16 → 8 切换。
- 预填前 8 席后，直接调用游戏的入座请求处理函数。第 9–16 席依次分配，重复请求未多占座。逐席准备、取消、拒绝代改、离座、重新入座均通过。模拟第 9、16 席断开，人数降至 14，座位归属和准备状态清空。

### 在工作区复现

使用 PowerShell 7、Visual Studio 2022 Build Tools 的 Roslyn 编译器及本机正版游戏。将官方 Windows x64 加载器包解压到本专项 `work/BepInEx5/`，使 `BepInEx/core` 位于其下。构建只读取游戏 `PummelParty_Data/Managed`。测试额外使用加载器自带的 Mono.Cecil。接口核对用 [ILSpyCmd 9.1.0.7988](https://www.nuget.org/packages/ilspycmd/9.1.0.7988)，构建无需该工具。

在本目录执行以下命令，将 `$Managed` 指向目标副本的程序集目录。打包会先重新编译并运行离线检查，成功后核对 ZIP 内两项文件的路径和内容哈希。也可以单独执行 `build.ps1` 或 `test.ps1`。支持通过 `-Core`、`-Csc` 指定本地工具位置。

```powershell
$Managed = Read-Host 'PummelParty_Data/Managed'
./package.ps1 -Managed $Managed
```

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

1. 获准部署后，记录原版表现并完成备份。先用两台电脑核对加载、邀请、准备和退出，检查关闭插件后普通大厅恢复。
2. 在第 9 名真人加入时对照各端座位和状态，逐步加至 16 人。全员准备后仍须留在大厅。验证离座、掉线、重新加入和房主退出。详见[逐步验收清单](INSTALL.md)。
3. 大厅通过且另行确定开放开局后，再验证棋盘与小游戏往返。优先比较共享圆周、共享直线和固定起点各一款。验证出生、重生、操作、计分、结束和奖励后再纳入轮换。
4. 最终用 16 名真人走完整局，比较各端排名，验证掉线重连及回退。AI 测试单列。
