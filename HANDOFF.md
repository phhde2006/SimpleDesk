# 简桌 · v1.0.8 正式发布交接

快照 SD-1.0.8 · 2027-01-02 · `main` · 发布标签 `v1.0.8` · 相对基线 `v1.0.7`（`3fe2ad4dfed1b9ffbf9fa8fa810672884ca2f3ac`）已同步发布至腾讯云（默认）与 GitHub。

[默认下载 · 腾讯云](https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/SimpleDesk-v1.0.8-win-x64.zip)　·　[GitHub 下载](https://github.com/phhde2006/SimpleDesk/releases/download/v1.0.8/SimpleDesk-v1.0.8-win-x64.zip)　·　[校验清单](https://github.com/phhde2006/SimpleDesk/releases/download/v1.0.8/SHA256SUMS.txt)　·　[发行说明](https://github.com/phhde2006/SimpleDesk/releases/tag/v1.0.8)　·　[验证记录](docs/verification.md)　·　[待办](TODO.md)

## 当前交付

本版融合 12-29 v1.0.8 本地体验能力（跨组查找、桌面待归组、体验版构建）、12-30 浏览器窗口配置级复用修复（已另保留纯热修历史分支 `hotfix/1.0.7-browser`）与 2027-01-02 审计补强（单分组同名保护一致性 + 4 处真实生产接线回归测试），同步上线腾讯云静态托管 `/simpledesk/` 与 GitHub Release `v1.0.8`。

| 编号 | 已实现 | 本轮通过 |
| --- | --- | --- |
| SD-63 | `Widget.cs`、`ItemActions.cs` 支持同词跨组查找，**同组与跨组**同名项均显示完整路径并禁止页首隐式回车；每页 60 项，按需构建屏外行 | `FindTests.cs` 覆盖单分组/跨组同名保护、全路径显示、第 1/61/121 项、翻页与空结果；`--find-window` 8/8 通过 |
| SD-64 | `LooseFiles.cs`、`LooseWindow.cs`、`Folders.cs` 按需枚举桌面顶层文档与图片，复核后批量写入已有收藏 | `FindDesktopChecks` 验证部署前后新增、复原和移除入口；变动、移走、占用、读档失败与旧快照均整批拒绝 |
| SD-65 | `build.ps1 -PreviewOnly` 生成独立 `简桌体验版.exe`（不启底栏监听、自动更新或登录自启） | `verify-find.ps1` 15/15 实窗检查通过 |
| SD-67 | `BrowserWindows.cs`、`PinShell.cs`、`Pins.cs`、`DesktopLinks.cs`、`Dock.cs` 实现浏览器多配置窗口精准复用 | `BrowserWindowTests.cs` 覆盖规则测试及 `PinShell.cs:L85`、`Pins.cs:L79`、`DesktopLinks.cs:L116-L128`、`Dock.cs:L295,L305` 4 处真实生产接线端到端回归 |

按 [PROJECT_CONTEXT](PROJECT_CONTEXT.md#构建与复验) 在独立临时目录用 Windows PowerShell 5.1 完成构建与五组测试，全部退出码 0：功能测试 `DeckTests.exe` 730 项、`--find-window` 8 项、`verify-login.ps1` 47 项、`verify.ps1` 10 项、`verify-find.ps1` 15 项，**合计 810 项全部通过**。唯一正式发布包校验值：

```text
889457ba6e22e8d6be751c7203c3a1fa2a02bab02b896859c0641f2983058c05  SimpleDesk-v1.0.8-win-x64.zip
2eb7fe51fa73dda0e69be2c52cb683d519fa8acf6158b95e53c1da19c5ec934e  SimpleDesk/简桌.exe
```

**接手顺序。** 后续仍在独立账户核对 [SD-66](TODO.md) 的资源管理器定位与关联打开，再接 SD-45、SD-40 真实注销与重启，以及 SD-22 混合缩放。本机日常安装已从临时对话目录迁移至固定安装目录 `%LOCALAPPDATA%\Programs\SimpleDesk\`，用户存档仍位于 `%LOCALAPPDATA%\SimpleDesk\本地数据`。

## 历史交接 · v1.0.7

快照 SD-1.0.7 · 2026-12-29 22:15 +08:00 · `main` · 基线 `ef15a6781b9e72770784f0e99bc8e8aefa4094d6` · 本次源码、测试与文档随 `v1.0.7` 一同提交。

### v1.0.7 交付

[GitHub v1.0.7](https://github.com/phhde2006/SimpleDesk/releases/tag/v1.0.7) 包含上版源码中的底栏排序、默认入口管理及本次修复。发布范围为 GitHub，腾讯云未同步。自动更新若读取到有效旧版清单会停止查询，请手动选择 GitHub。后文双渠道流程供后续同步参考。

| 工作 | 实现与验证 |
| --- | --- |
| SD-61 恢复记录短时锁定 | Program.cs 和 Widget.cs 在单侧进程中断时重试还原。verify-login.ps1 在模拟账户中分别终止主程序和助手，解锁后完成还原，保留部署计划 |
| SD-56 分组查找 | Widget.cs 保留当前页首项。CollectionTests.cs 验证 121 条记录、末页、翻回、换词和空结果 |
| SD-55 底栏翻页 | Dock.cs 翻页前应用等待中的列表，忽略拖动期间的启动。DockOrderTests.cs 验证列表更新与缩页 |
| SD-62 图标方框 | Pins.cs 检测与主体分离的半透明外框，读取 EXE 内置图标，失败回退。Tests.cs 覆盖四种边缘条件 |

构建与复验见 [PROJECT_CONTEXT](PROJECT_CONTEXT.md#构建与复验) 和 [验证记录](docs/verification.md)。Windows PowerShell 5.1 构建和打包退出码均为 0，653 项功能、47 项模拟登录、10 项体验会话检查通过。发布文件只取打包脚本生成的 ZIP 和 SHA256SUMS.txt，不发布个人存档和测试目录。

下一步先看 [TODO](TODO.md) 的 SD-45、SD-40。在独立 Windows 账户验证注销、重启、恢复桌面和顺序持久化，再复核 SD-22 混合缩放与 SD-27 固定项变化。真实系统通知仍需 SD-35 验证。

## 历史基线 · v1.0.6

快照 SD-1.0.6 · 2026-12-28 20:53 +08:00 · 开发分支 `feature/dock-reorder` · 代码 `b28c3199c1684d50a77be84e90e68189709fdfc3` · 基线 `v1.0.5`（`583d616`）。

## 当前目标与状态

底栏排序和默认入口管理已实现并在 Windows 本机升级验证。此次交接覆盖源码和说明，最新正式下载仍为 v1.0.5。公开发版另见 SD-60。无需获取开发账户存档即可构建。

| 变更 | 代码与验收 | 本轮结果 |
| --- | --- | --- |
| 拖动和键盘排序 | Dock、DockFocus、DockReorder、DockDragMotion。任意图标跨分隔线和页面移动，松手落位，Esc 取消 | 通过 |
| 保存和恢复 | DockOrder、RetryActions。读旧顺序，写入失败保留原始记录。Widget 菜单单独加回默认入口 | 通过 |
| 文案与版本 | PersonalWindow、DeployWindow、Program、app.manifest、UpdateTests、README、使用说明、CHANGELOG | 已核对 v1.0.6 源码与 v1.0.5 下载的区别 |
| 回归 | Tests 接入 DockOrderTests。见[验证记录](docs/verification.md) | 功能 639、模拟登录 44、正式程序 10 项通过 |

## 接手与复验

先读 [PROJECT_CONTEXT](PROJECT_CONTEXT.md#底栏排序与默认入口) 和 [TODO](TODO.md)，在 Windows PowerShell 5.1 按构建说明运行至 verify.ps1，预期三组共 693 项通过。优先做 SD-45，在独立账户验证注销登录、重启和底栏顺序，结合 SD-40 检查初始图标可见时的复原。混合缩放和固定项实机测试见 SD-22、SD-27。

共享桌面失焦曾使扇面自动收起并出现 `Missing button: 课程`。在独立桌面运行通过。重试前先核对焦点，勿关闭正常的失焦收起逻辑。要回退到上一体验版，先备份新排序记录，旧版无法读写第二版格式。发布前按下方双渠道步骤核对首页、包名、标签与校验值。

## 历史交接 · v1.0.5

以下下载地址、校验值和审查结果属于 v1.0.5。

快照 SD-1.0.5 · 2026-12-28 15:52 +08:00 · 分支 `main` · 基线 `v1.0.3`（`2582a95`）· 发布标签 `v1.0.5`。

[腾讯云直接下载](https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/SimpleDesk-v1.0.5-win-x64.zip)　·　[GitHub 下载](https://github.com/phhde2006/SimpleDesk/releases/download/v1.0.5/SimpleDesk-v1.0.5-win-x64.zip)　·　[校验清单](https://github.com/phhde2006/SimpleDesk/releases/download/v1.0.5/SHA256SUMS.txt)　·　[发行说明](https://github.com/phhde2006/SimpleDesk/releases/tag/v1.0.5)　·　[验证记录](docs/verification.md)　·　[待办](TODO.md)

## 本次交付

本版从 v1.0.3 升级，包含本地测试版 v1.0.4 的底栏多选。已处理审查 01–18 共 4 项高优先级和 14 项中优先级问题。可用 `git diff v1.0.3..v1.0.5` 复核。原有的腾讯云首选下载、GitHub 备用下载和同账户存档位置继续使用。

| 范围 | 行为与检查入口 |
| --- | --- |
| 登录与读档 | `src/Program.cs`、`src/RetryActions.cs`、`src/Login.cs` 在同一主进程中重读临时被占用的记录。长期不可读时右击选择「重新读取布局」。关闭登录保留待复原意愿。 |
| 目录与分组 | `src/Folders.cs`、`src/ManualChange.cs`、`src/GroupCommit.cs` 只重试未还原的原目录。手动切换和混合拖放可回滚，保存成功后才更新界面。 |
| 自选入口 | `src/PinShell.cs`、`src/PinChanges.cs`、`src/UserPinWindow.cs` 校验链接、重读参数与工作目录。可在「管理自选入口」移除离线项。多配置调用所点链接。 |
| 桌面副本 | `src/ShortcutCopies.cs`、`src/ShortcutFile.cs` 保留原件，分开记录个人和公共桌面的扫描结果。重试认原目录。处理已占用文件、同名副本、附加流和改名中断。 |
| 复原 | `src/Deployment.cs`、`src/FolderBadge.cs` 先验记录，再清理可确认的自建副本。损坏时可明确选择「保留文件并停用部署」，备份记录并核对图标。 |

## 复验、限制与回退

- Windows 11 x64 共 581 项功能、44 项登录与复原、10 项正式程序检查通过。本机从既有启动项打开后界面、布局、快捷方式及当前账户记录均已核对。没有重启工作电脑或变更真实桌面的部署意愿。
- 复验步骤见 [PROJECT_CONTEXT.md](PROJECT_CONTEXT.md#构建与复验)。窗口测试要求桌面空闲，扇面会在失去焦点时自动收起。下一步为 SD-45 和 SD-40 的独立登录、真实重启与第二台电脑测试。低优先级项目见 SD-52 至 SD-57。
- v1.0.3 起存档在 `%LOCALAPPDATA%\SimpleDesk\本地数据`。升级先「退出并还原」，保留用户数据，原位置替换程序。v1.0.2 及更早版本必须从旧程序所在目录首次启动新版。使用资源管理器启动，避免打包宿主将 AppData 重定向到专用缓存。
- 新版可读旧的 `copies-1`。旧版不能完整处理新版复制和回滚记录，降级前请在新版本完成复原、退出并恢复可信备份。记录受当前账户保护，不可随安装包传播。

## 每次更新都要同步腾讯云和 GitHub

**网站与 README 的首选下载为腾讯云，GitHub 是第二个可选入口。** 继续使用现有静态托管目录 `https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/`。原始的 [v1.0.1 直链](https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/SimpleDesk-v1.0.1-win-x64.zip) 继续有效。每次升级使用新的版本文件名，保留旧版链接。

1. 用 `git grep` 核对版本、下载地址和入口。同步应用版本、清单、测试、使用说明、README、CHANGELOG、交接和中文发行说明。按[构建与复验](PROJECT_CONTEXT.md#构建与复验)从干净源码构建并测试，正式包只生成一次。
2. 腾讯云只增量上传 `simpledesk/SimpleDesk-vX.Y.Z-win-x64.zip` 和 `simpledesk/SHA256SUMS.txt`。**先传 ZIP，确认可读，再更新同目录的清单。** 不清空托管目录。清单为单行 ASCII，校验值与文件名之间恰好两个空格。可在仅含这两个文件的目录使用 CloudBase CLI 的 `hosting deploy`，目标子目录 `simpledesk`，明确指定正确环境，`--entry SHA256SUMS.txt --verify`，不使用清理选项。
3. 向 `phhde2006/SimpleDesk` 的 `main` 提交源码和文档，正式标签使用 `vX.Y.Z`。GitHub Release 附同一份 ZIP、校验清单和中文说明，两个附件齐全后再设为最新正式版。不要将重新压缩的 ZIP 当作同一份发布包。
4. 两端分别匿名下载，核对 HTTP 状态、ZIP 和 EXE 的 SHA-256。腾讯云用无参数 URL 读取[正式清单](https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/SHA256SUMS.txt)，留意 CDN 缓存。用旧版号和当前版号分别检查自动、腾讯云、GitHub，前者应发现安装包，后者不重复提醒。旧版若因 TLS 无法检查，直接从主页下载安装包。
5. 如需撤回，先在用户侧用当前版本「一键复原」再退出。保留本地数据和原安装目录，恢复经核对的备份。发布侧如需切回旧版，须协调腾讯云清单、首页和 GitHub 最新正式版，避免两个渠道指向不同版本。旧版 ZIP 保留供回退使用。

本次发行校验行为

```text
de623fe63928a36ba2a18cf7025ba465e48c674f900f28ca6a248e8665a96064  SimpleDesk-v1.0.5-win-x64.zip
```

## 上一公开版 v1.0.3

快照 SD-1.0.3 · 2026-12-28 13:49 +08:00 · 分支 `main` · 功能提交 `b731263b3c9b7d8e87a9a77177566777d87cbb63` · 发布标签 `v1.0.3`。

### 公开版目标

[默认下载 · 腾讯云](https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/SimpleDesk-v1.0.3-win-x64.zip)　·　[GitHub Release](https://github.com/phhde2006/SimpleDesk/releases/tag/v1.0.3)　·　[使用说明](README.md)　·　[验证记录](docs/verification.md)　·　[待办](TODO.md)

全新账户首次自动部署，之后登录直接读回分组、底栏和快捷方式。保留用户原桌面路径、原件和显式复原选择。对照基线 [v1.0.2](https://github.com/phhde2006/SimpleDesk/blob/v1.0.2/HANDOFF.md) 的 `c5c1a5944bf42f9ece23c60e22792f329a259589`，可用 `git diff v1.0.2..v1.0.3` 复核。对外只提供通用程序和说明，用户原存档、两处安装备份、指纹清单和实机日志仅在本机。

### v1.0.3 完成与复验

| 变更 | 文件和依据 |
| --- | --- |
| 统一账户存档 | `src/AccountData.cs`、`src/Folders.cs`、`src/Program.cs` 将存档置于 `%LOCALAPPDATA%\SimpleDesk\本地数据`。从旧目录首次打开可自动迁移。验证迁移后原数据未动，第二路径唤起同一套进程。 |
| 登录与撤销 | `src/Login.cs`、`src/Widget.cs`、`src/DeployActions.cs` 保存首次标记、开关与待复原操作。实机使用当前账户的启动链接重开，未弹部署框，关键记录校验值不变。 |
| 底栏添加与持久化 | `src/DesktopLinks.cs`、`src/PersonalWindow.cs`、`src/PinChanges.cs`、`src/Pins.cs`、`src/Dock.cs` 优先打开实际快捷方式目录，保存手动入口并过滤过期刷新。真实 Windows 选择框和重开检查通过。 |
| 物理目录和图标 | `src/Deployment.cs`、`src/ShortcutCopies.cs`、`src/FolderBadge.cs` 复用或创建快捷方式目录，复制本人和公共桌面的普通链接，面板按记录去重，使用内置叠页图。仅清理身份和内容均可确认的自建副本。原有的 `desktop.ini` 不覆盖。 |
| 自动化检查 | `src/build.ps1`、`src/verify-login.ps1`、`src/verify.ps1` 与隔离测试。419 项功能、24 项登录和 10 项正式程序检查通过，均退出 0。具体范围和内存采样见[验证记录](docs/verification.md)。 |

旧版说明、测试与版本信息保存在历史提交中。后续工作以本页顶部快照和待办为准。
