# 简桌 · v1.0.3 交接

快照 SD-1.0.3 · 2026-12-28 13:49 +08:00 · 分支 `main` · 功能提交 `b731263b3c9b7d8e87a9a77177566777d87cbb63` · 发布标签 `v1.0.3`。

## 当前目标

[默认下载 · 腾讯云](https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/SimpleDesk-v1.0.3-win-x64.zip)　·　[GitHub Release](https://github.com/phhde2006/SimpleDesk/releases/tag/v1.0.3)　·　[使用说明](README.md)　·　[验证记录](docs/verification.md)　·　[待办](TODO.md)

全新账户首次自动部署，之后登录直接读回分组、底栏和快捷方式。保留用户原桌面路径、原件和显式复原选择。对照基线 [v1.0.2](https://github.com/phhde2006/SimpleDesk/blob/v1.0.2/HANDOFF.md) 的 `c5c1a5944bf42f9ece23c60e22792f329a259589`，可用 `git diff v1.0.2..v1.0.3` 复核。对外只提供通用程序和说明，用户原存档、两处安装备份、指纹清单和实机日志仅在本机。

## 本轮完成与复验

| 变更 | 文件和依据 |
| --- | --- |
| 统一账户存档 | `src/AccountData.cs`、`src/Folders.cs`、`src/Program.cs` 将存档置于 `%LOCALAPPDATA%\SimpleDesk\本地数据`。从旧目录首次打开可自动迁移。验证迁移后原数据未动，第二路径唤起同一套进程。 |
| 登录与撤销 | `src/Login.cs`、`src/Widget.cs`、`src/DeployActions.cs` 保存首次标记、开关与待复原操作。实机使用当前账户的启动链接重开，未弹部署框，关键记录校验值不变。 |
| 底栏添加与持久化 | `src/DesktopLinks.cs`、`src/PersonalWindow.cs`、`src/PinChanges.cs`、`src/Pins.cs`、`src/Dock.cs` 优先打开实际快捷方式目录，保存手动入口并过滤过期刷新。真实 Windows 选择框和重开检查通过。 |
| 物理目录和图标 | `src/Deployment.cs`、`src/ShortcutCopies.cs`、`src/FolderBadge.cs` 复用或创建快捷方式目录，复制本人和公共桌面的普通链接，面板按记录去重，使用内置叠页图。仅清理身份和内容均可确认的自建副本。原有的 `desktop.ini` 不覆盖。 |
| 自动化检查 | `src/build.ps1`、`src/verify-login.ps1`、`src/verify.ps1` 与隔离测试。419 项功能、24 项登录和 10 项正式程序检查通过，均退出 0。具体范围和内存采样见[验证记录](docs/verification.md)。 |

## 使用与已知限制

- **原位升级**　先退出 v1.0.2，备份原目录的「本地数据」，从资源管理器在相同账户、原程序所在目录首次打开新版。其他位置首次启动没有原路径线索。v1.0.3 起再换目录时共享同一份存档。不要把现有存档换成空目录，也不要在真实桌面运行旧的验证脚本。
- **退出与复原**　「退出并还原」保留部署和自启动。「一键复原」关闭启动、撤销部署，后续手动打开不会再自动部署。手动关闭启动不会清除分组。若遇占用，解除占用后重试。恢复助手和 `--restore` 详见 [PROJECT_CONTEXT.md](PROJECT_CONTEXT.md)。
- **实际失败及重试**　打包宿主重定向 AppData 时曾出现「路径包含重定向，未处理」。保留检查，改用普通资源管理器启动后验证成功。详见 SD-46。界面测试曾过早点击扇区，已等待展开动效完成并核对列表宽度。
- **下一步**　优先 SD-45，在独立账户真实注销、登录并复验。接着处理 SD-40 的真实图标可见场景、SD-35 的系统通知及其余多屏、拖放和应用窗口兼容性。当前未强制重启工作电脑，未在第二台实体机实测。

## 每次更新都要同步腾讯云和 GitHub

**网站与 README 的首选下载为腾讯云，GitHub 是第二个可选入口。** 继续使用现有静态托管目录 `https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/`。原始的 [v1.0.1 直链](https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/SimpleDesk-v1.0.1-win-x64.zip) 继续有效。每次升级使用新的版本文件名，保留旧版链接。

1. 用 `git grep` 核对版本、下载地址和入口。同步应用版本、清单、测试、使用说明、README、CHANGELOG、交接和中文发行说明。按[构建与复验](PROJECT_CONTEXT.md#构建与复验)从干净源码构建并测试，正式包只生成一次。
2. 腾讯云只增量上传 `simpledesk/SimpleDesk-vX.Y.Z-win-x64.zip` 和 `simpledesk/SHA256SUMS.txt`。**先传 ZIP，确认可读，再更新同目录的清单。** 不清空托管目录。清单为单行 ASCII，校验值与文件名之间恰好两个空格。可在仅含这两个文件的目录使用 CloudBase CLI 的 `hosting deploy`，目标子目录 `simpledesk`，明确指定正确环境，`--entry SHA256SUMS.txt --verify`，不使用清理选项。
3. 向 `phhde2006/SimpleDesk` 的 `main` 提交源码和文档，正式标签使用 `vX.Y.Z`。GitHub Release 附同一份 ZIP、校验清单和中文说明，两个附件齐全后再设为最新正式版。不要将重新压缩的 ZIP 当作同一份发布包。
4. 两端分别匿名下载，核对 HTTP 状态、ZIP 和 EXE 的 SHA-256。腾讯云用无参数 URL 读取[正式清单](https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/SHA256SUMS.txt)，留意 CDN 缓存。用旧版号和当前版号分别检查自动、腾讯云、GitHub，前者应发现安装包，后者不重复提醒。旧版若因 TLS 无法检查，直接从主页下载安装包。
5. 如需撤回，先在用户侧用当前版本「一键复原」再退出。保留本地数据和原安装目录，恢复经核对的备份。发布侧如需切回旧版，须协调腾讯云清单、首页和 GitHub 最新正式版，避免两个渠道指向不同版本。旧版 ZIP 保留供回退使用。

本次发行校验行如下。

```text
a6231962cee3f6fb7231d9e185f5b7f8ab8cd0fe400b91bbcf8953c110fe332f  SimpleDesk-v1.0.3-win-x64.zip
```

## 给下一位接手者

先读 [PROJECT_CONTEXT.md](PROJECT_CONTEXT.md) 的数据与恢复、构建与复验，在新建隔离目录执行三套检查。预期全部通过且真实桌面不变。再按 [TODO.md](TODO.md) 的 SD-45，在可注销的独立测试账户核对真实登录恢复、手动固定和一键复原。不要发布任何含个人数据的测试目录。
