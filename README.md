# Pummel Party · MorePlayers

支持 **9–16 人**一起玩棋盘或纯小游戏。可开 Steam 好友房和邀请房，可以用 AI 补位。

**[下载 1.0.0 完整包 · Windows x64](https://github.com/Lanpropro/PummelParty-MorePlayers/releases/download/v1.0.0/MorePlayers-1.0.0-Win64-Full.zip)**　·　[安装和卸载](INSTALL.md)　·　[更新记录](https://github.com/Lanpropro/PummelParty-MorePlayers/releases)　·　[反馈问题](https://github.com/Lanpropro/PummelParty-MorePlayers/issues)

> 适用游戏版本为 Steam Windows x64 **1.14.1k**（BuildID 20246854）。所有真人玩家都要安装相同版本的插件，每人使用一台电脑和自己的 Steam 账号。压缩包已含 BepInEx 5.4.23.5，游戏和工坊作品需自行安装。

## 和朋友开第一局

1. 全员退出游戏，备份现有插件、配置和存档。首次安装时，把上方完整包解压到 `PummelParty.exe` 所在目录。已有 BepInEx 5.4.23.5 时只合并 `BepInEx/plugins/MorePlayers/`，并把旧版插件移到游戏目录外。
2. 从 Steam 启动，等工坊内容载入完成。房主打开 **多人游戏 → 创建游戏 → 游戏类型**，向下滚动选带 **9–16人** 的好友房或邀请房。
3. 点 **邀请好友**。真人入座后可用 **添加 AI** 补足人数。两位朋友加七个 AI 就能试一局。
4. 在大厅右侧选 **棋盘** 或 **纯小游戏**，按需要分队。客人全部就绪后，由第 1 席的房主开始游戏。

## 房主能调什么

| 功能 | 操作 |
| --- | --- |
| 个人或 2–8 队 | 在「单人/团队」选择队数。切换队数会重新均分，取消就绪后可在自己的大卡片下换队。 |
| 纯小游戏 | 选择 10、15、20、25 或 30 局。轮换名单稳定时，抽完一轮才开始下一轮。 |
| 选关和换图 | 好友进房后仍可用「游戏规则组」勾选小游戏。工坊作品需全员预先安装同一版本。 |
| 棋盘动作倍速 | **Esc → 设置 → 一般 → 棋盘自动动作倍速**。全员确认后，自动走格、部分道具动画和 AI 行动最高 3×。真人选择、倒计时和小游戏保持原速。 |

个人棋盘记分栏每页 8 人，可用 **Page Up / Page Down** 翻页。小游戏开始和结算时看黄色箭头找自己。底部头像开场 3 秒后自动缩小，按 **Tab** 切换大小。

## 兼容性和反馈

- 这是非官方扩展。请仅在获准的好友房或邀请房使用。扩容对局不支持中途加入、断线重连和读档，建议用新对局体验。
- 1.0.0 通过了 40 组离线检查。尚未完成本版跨电脑整局验证。不同队数下可选的原版小游戏有所不同，具体见[可用范围](INSTALL.md#原版与工坊小游戏范围)。
- 工坊小游戏会尝试复用现有出生点。固定赛道、计分和终点脚本可能限制人数。如果某关无法完成，请先在规则组中关掉它。
- [报告问题](https://github.com/Lanpropro/PummelParty-MorePlayers/issues/new)时请写明插件和游戏版本、真人和 AI 人数、分队、模式、关卡名称或工坊编号，以及房主与客人分别看到了什么。请遮挡昵称、Steam ID、网络地址和本机路径。

## 从源码构建

需要 Windows x64、PowerShell 7、Visual Studio 2022 Build Tools 的 Roslyn 编译器及匹配版本的游戏。

1. 将[官方 BepInEx 5.4.23.5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) 的 `BepInEx_win_x64_5.4.23.5.zip` 保存为 `work/BepInEx.zip`，解压到 `work/BepInEx5/`，确认其下有 `BepInEx/core/`。
2. 在仓库根目录打开 PowerShell，运行以下命令并输入游戏根目录。

```powershell
$gameDir = Read-Host 'PummelParty.exe 所在目录'
$managed = Join-Path $gameDir 'PummelParty_Data/Managed'
./package.ps1 -Managed $managed -Full
```

脚本先编译并运行离线检查，再校验加载器和[第三方文件](tools/bundle-sources.csv)，将完整包输出到 `work/`。首次打包需要联网获取许可和对应源码。只运行检查可用 `./test.ps1 -Managed $managed`。

## 许可

MorePlayers 暂未指定开源许可。游戏及创意工坊作品归各自权利人所有。加载器和随附组件分别遵循[第三方许可说明](THIRD-PARTY.txt)。
