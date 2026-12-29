# Pummel Party · 16 人好友私房

2026-12-29 可行性调研 · 暂用目录名 `MorePlayers` · 未开发、未安装、未实测

**目标是 16 名真人，各自用一台电脑和一个 Steam 账号，在好友房完成整局游戏。** 目前有社区原型能让 16 个角色参与部分玩法。尚无充分证据表明 16 个独立客户端能稳定加入、同步和完成终局。

**建议先验证第 9 名真人能否加入并参与一轮。** 按作者的说明，现有包在 16 人时只有一个可用的小游戏。如果希望轮换游玩，需要逐个适配。是否接受全员安装、首批必玩内容及组队要求留待立项时确定。

## 最接近的现成方案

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

## 后续验证顺序

1. 立项时确认是否接受全员安装，并确定首批小游戏。对照当前版本复查社区源码、许可与实测进展，再决定试用现有包或独立实现。
2. 获准部署后，先在隔离环境记录原版表现，确认启用和停用都能正常启动。用两个独立客户端核对好友邀请及基本同步。
3. 用 9 名真人跨过原版上限，观察第 9 人能否进入、操作、完成棋盘回合、自然进入小游戏并回到棋盘。未通过时记录失败阶段，先解决该问题。
4. 用 16 名真人走完整局，比较各端排名，验证掉线重连及回退。AI 测试单列，保留真人验证状态。

本轮没有启动游戏、安装加载器、执行第三方插件或改动游戏文件与存档。无须回退，暂无成品。
