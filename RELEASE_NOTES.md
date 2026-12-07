# osu!taiko Reform v0.1.0 · osu!lazer 测试版

这个小工具把 Reform 定数带到 osu!lazer 的太鼓选曲页。选中一张谱面后，左下角会显示 Reform 定数、官方星数、满连 PP 估算、OD 和当前 Mod。换难度、切 Mod 或调整 DT、HT 倍率时，面板会重新计算。

## 安装

此版本已在 Windows x64 的 `osu!lazer 2026.1117.0-lazer` 上验证。下载本页的 `TaikoReformLazer-0.1.0-win-x64.zip`，退出 lazer 后解压，按包内说明把插件装进 osu! 数据目录的 `rulesets` 文件夹。默认路径是 `%APPDATA%\osu\rulesets`。重新打开 lazer，进入 **osu!taiko 单人选曲**即可使用。[对应的 osu!lazer 版本](https://github.com/ppy/osu/releases/tag/2026.1117.0-lazer)

## 分享体感定数

打完一张谱后，可以在选曲页填写自己的体感定数，按 Enter 或点击 **保存**。已登录时会记录 osu! 昵称和玩家 ID，离线时可以手填昵称。每条记录也会保存评分时间、曲目、难度、Mod 参数和 OD。默认记录文件位于 `%APPDATA%\osu\rulesets\ReformPreview-data\ratings.json`，由玩家自行决定是否分享。

如果你愿意支持后续更新，可以把愿意分享的 `ratings.json` 记录保留在一份副本里，压成 ZIP 发给我。欢迎先在本仓库的 **Issues** 联系我，约定私下接收文件的方式。发送前请看一眼副本里有哪些昵称、账号 ID、时间和游玩的谱面。收集到的记录会作为比对玩家体感和 Reform 定数的参考，帮助后续校准。

## 致谢

感谢 **Real-1zE** 和原项目的贡献者。本项目使用了「osu!taiko 谱面预览器」1.9.0 的 Reform 计算代码，并把它接到了 lazer 的单人选曲页。原项目继续提供网页上的太鼓谱面预览。[Real-1zE/osu-taiko-preview](https://github.com/Real-1zE/osu-taiko-preview) · [本版使用的源码提交](https://github.com/Real-1zE/osu-taiko-preview/tree/3b0c65fb08fb637ec9364dc6fc5fdc216842535c)
