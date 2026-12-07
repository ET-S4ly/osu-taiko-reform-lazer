# osu!taiko Reform for osu!lazer

在 osu!lazer 的太鼓单人选曲页左下角显示 Reform 定数、星数、满连 PP 估算、OD 和当前 Mod。切换谱面、Mod 或固定倍速时，面板随之更新。可以在同一个面板里记录自己对当前谱面和 Mod 组合的体感定数。

## 安装

本版面向 Windows x64，已在 [osu!lazer 2026.1117.0-lazer](https://github.com/ppy/osu/releases/tag/2026.1117.0-lazer) 验证。

1. 退出 osu!lazer，下载并解压 `TaikoReformLazer-0.1.0-win-x64.zip`。
2. 将解压目录下 `rulesets` 里的 DLL 和 `ReformPreview-2026.1117.0` 文件夹复制到 `%APPDATA%\osu\rulesets`。使用自定义数据目录时，复制到该目录下的 `rulesets`。
3. 打开平时用的 osu!lazer，选择 **osu!taiko → 单人**，再选一张谱面。左下角会显示 **Reform**。

也可以从解压后的目录运行随包提供的安装脚本。它会检查客户端版本和包内文件，并在更新时备份旧的扩展文件。非默认数据目录可指定 `-OsuDataDirectory`，非默认程序位置可指定 `-OsuExe`。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1
```

卸载时退出 osu!lazer，移除 `rulesets` 中的 `osu.Game.Rulesets.ReformPreview.dll` 和 `ReformPreview-2026.1117.0`。体感评分可另存于 `ReformPreview-data`。

## 记录与分享体感定数

选好谱面和 Mod 后，在左下角输入体感定数，再按 Enter 或点击 **保存**。登录时使用 osu! 昵称和 ID，离线时可手填昵称。每次提交都会追加一条本地记录。记录包含 UTC 时间、曲目、难度、已选 Mod 和参数，例如 DT 或 HT 的倍速、HR、HD 和 DA 设置的 OD。

默认评分文件位于 `%APPDATA%\osu\rulesets\ReformPreview-data\ratings.json`。评分由玩家自行保存和分享，扩展仅写入本地。

如果你愿意支持后续更新，可以把想分享的 `ratings.json` 压成 ZIP，在本仓库的 Issues 联系维护者，约定私下接收方式。实际游玩中的体感数据可以帮助我们对照 Reform 定数，找出可能需要修正的谱面或 Mod 组合。评分里有昵称、账号 ID 和时间，发送前可以在副本中删去不愿分享的记录或身份信息。

## 从源码构建

在 Windows 上准备 .NET SDK 10.0.100、Python 3.11 或以上和上方所列的 osu!lazer 版本，在仓库根目录运行下列命令。客户端程序放在其他位置时，用 `--lazer-install` 指向含 `osu!.exe` 的目录。

```powershell
python -X utf8 scripts/package_stock.py
```

构建输出位于 `dist/`，包括可安装 ZIP、SHA-256 和用于发布仓库的源码 ZIP。固定的依赖版本见 `stock/packages.lock.json`。

## 致谢

感谢 **Real-1zE** 和原项目的贡献者。这里的 Reform 定数计算沿用他们的浏览器扩展「osu!taiko 谱面预览器」v1.9.0，也感谢 ppy 和 osu!lazer 的贡献者。 [Real-1zE 原项目](https://github.com/Real-1zE/osu-taiko-preview) · [所用算法的提交](https://github.com/Real-1zE/osu-taiko-preview/tree/3b0c65fb08fb637ec9364dc6fc5fdc216842535c) · [第三方许可](THIRD-PARTY.md)
