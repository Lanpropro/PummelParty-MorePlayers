# 从源码构建 MorePlayers

需要 Windows x64、PowerShell 7、Visual Studio 2022 Build Tools 的 Roslyn 编译器及匹配版本的游戏。

1. 将[官方 BepInEx 5.4.23.5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) 的 `BepInEx_win_x64_5.4.23.5.zip` 保存为 `work/BepInEx.zip`，解压到 `work/BepInEx5/`，确认其下有 `BepInEx/core/`。
2. 在仓库根目录打开 PowerShell，运行以下命令并输入游戏根目录。

```powershell
$gameDir = Read-Host 'PummelParty.exe 所在目录'
$managed = Join-Path $gameDir 'PummelParty_Data/Managed'
./package.ps1 -Managed $managed -Full
```

脚本先编译并运行离线检查，再校验加载器和[第三方文件](tools/bundle-sources.csv)，将完整包输出到 `work/`。首次打包需要联网获取许可和对应源码。只运行检查可用 `./test.ps1 -Managed $managed`。
