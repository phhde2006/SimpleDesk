# 简桌 · v1.0.2 交接

快照 SD-1.0.2 · 2026-12-28 00:12 +08:00 · 分支 `main` · 功能提交 `3240c12bc65ea34265df015d185912241410adc8` · 发布标签 `v1.0.2`。

## 当前版本

[默认下载 · 腾讯云](https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/SimpleDesk-v1.0.2-win-x64.zip)　·　[GitHub Release](https://github.com/phhde2006/SimpleDesk/releases/tag/v1.0.2)　·　[项目说明](PROJECT_CONTEXT.md)　·　[验证记录](docs/verification.md)　·　[待办](TODO.md)

本版让新用户一次整理自己的桌面，并可撤销。保留已有分组、收藏和工作区的原路径。变更可从 `v1.0.1..v1.0.2` 复核，上一版提交为 `1973e4ff9d5c92dd5b8e98c13878455759f60ed8`。旧版交接见 [v1.0.1 快照](https://github.com/phhde2006/SimpleDesk/blob/v1.0.1/HANDOFF.md)。

## 本轮完成

| 入口或模块 | 行为与复验位置 |
| --- | --- |
| 首次打开、右键菜单和托盘 | 沿用樱花风格，突出「一键部署」和「一键复原」。预览可跳过。参见 [部署预览](docs/deploy.png)、`src/DeployWindow.cs` 和 `src/DeployActions.cs`。 |
| 桌面和四组 | `src/Deployment.cs` 从当前账户的实际桌面扫描，先保留已有入口，再将新增普通目录依次分到文件夹最少的组。不移动原件，不将本机路径写入安装包。 |
| 底部应用栏 | 部署后第一格是资源管理器，第二格汇集个人与公共桌面的快捷方式。复用「快捷方式」或 `Shortcuts`，没有时创建个人桌面的「快捷方式」。旧版自选入口在复原后生效。 |
| 图标与复原 | `src/DesktopIcons.cs` 通过 Explorer 的活动桌面视图读取和设置图标显示。退出恢复本次会话状态，重启简桌再次应用部署。一键复原撤销部署，回到首次部署前的状态。 |
| 更新与打包 | `src/UpdateChannels.cs`、`ReleaseCheck.cs`、`UpdateNotice.cs` 实现双渠道。`src/package.ps1` 生成 ZIP 和校验清单。旧程序在部分机器使用过旧的 TLS 默认值，本版明确以 .NET Framework 4.8 为目标。 |

## 每次更新都要同步腾讯云和 GitHub

**网站与 README 的首选下载为腾讯云，GitHub 是第二个可选入口。** 继续使用现有静态托管目录 `https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/`。原始的 [v1.0.1 直链](https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/SimpleDesk-v1.0.1-win-x64.zip) 继续有效。每次升级使用新的版本文件名，保留旧版链接。

1. 用 `git grep` 核对版本、下载地址和入口。同步应用版本、清单、测试、使用说明、README、CHANGELOG、交接和中文发行说明。按[构建与复验](PROJECT_CONTEXT.md#构建与复验)从干净源码构建并测试，正式包只生成一次。
2. 腾讯云只增量上传 `simpledesk/SimpleDesk-vX.Y.Z-win-x64.zip` 和 `simpledesk/SHA256SUMS.txt`。**先传 ZIP，确认可读，再更新同目录的清单。** 不清空托管目录。清单为单行 ASCII，校验值与文件名之间恰好两个空格。可在仅含这两个文件的目录使用 CloudBase CLI 的 `hosting deploy`，目标子目录 `simpledesk`，明确指定正确环境，`--entry SHA256SUMS.txt --verify`，不使用清理选项。
3. 向 `phhde2006/SimpleDesk` 的 `main` 提交源码和文档，正式标签使用 `vX.Y.Z`。GitHub Release 附同一份 ZIP、校验清单和中文说明，两个附件齐全后再设为最新正式版。不要将重新压缩的 ZIP 当作同一份发布包。
4. 两端分别匿名下载，核对 HTTP 状态、ZIP 和 EXE 的 SHA-256。腾讯云用无参数 URL 读取[正式清单](https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/SHA256SUMS.txt)，留意 CDN 缓存。用旧版号和当前版号分别检查自动、腾讯云、GitHub，前者应发现安装包，后者不重复提醒。旧版若因 TLS 无法检查，直接从主页下载安装包。
5. 如需撤回，先在用户侧用当前版本「一键复原」再退出。保留本地数据和原安装目录，恢复经核对的备份。发布侧如需切回旧版，须协调腾讯云清单、首页和 GitHub 最新正式版，避免两个渠道指向不同版本。旧版 ZIP 保留供回退使用。

本版清单应为

```text
869abd7d60af3b93c63c3eea7aed1980bc26f51973292bf7b6df4cd831e4bd0a  SimpleDesk-v1.0.2-win-x64.zip
```

## 验收与边界

- Windows 11 x64 单主屏、125% 缩放。功能测试 323 项通过，Git 快照重建后同样通过。发行包解压后通过 10 项进程检查，腾讯云回下载的副本也通过这 10 项检查。
- 在独立目录通过原生界面执行部署、重启和复原，核对底栏与桌面文件。既有安装完成原位更新与部署，原有设置和快捷方式校验一致。没有把个人目录、配置、真实桌面截图或测试日志放入发行包。
- 本机原来已隐藏桌面图标。真实 Shell 已验证读取和保持原状态，显示与隐藏的切换、开关失败和回滚覆盖于模拟测试。另一台电脑、混合 DPI、多屏和真实断电尚未验证。
- 腾讯云仅托管两个公开文件。程序在本地运行，不上传用户的桌面内容或快捷方式。日常检查默认先腾讯云，失败时再用 GitHub。手动指定后仅访问该来源。

## 接手顺序

先读 [PROJECT_CONTEXT.md](PROJECT_CONTEXT.md) 了解状态文件、恢复助手与构建命令。优先核对 [SD-40](TODO.md) 的独立账户桌面复原，再验证 SD-35 的真实系统通知。其余多窗口、固定项、拖放、多屏和应用参数场景继续保留。后续升级勿更换原账户和目录，不提交 `本地数据/`、体验区、用户备份或 `--preview` 的真实桌面输出。
