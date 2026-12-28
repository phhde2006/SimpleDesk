# 简桌 · 项目说明

快照 SD-1.0.3 · 2026-12-28 13:49 +08:00 · 分支 `main` · 功能提交 `b731263b3c9b7d8e87a9a77177566777d87cbb63` · 发布标签 `v1.0.3`。

## 运行边界

简桌是 Windows 桌面原生应用。普通项目和文件保留原路径，自动部署只复制符合条件的桌面快捷方式。全新账户首次正常运行会整理四组、隐藏 Windows 桌面图标并创建当前用户登录启动项。右键菜单可以独立关闭自启动或一键复原。程序不注入 Explorer，不注册系统服务。系统壁纸、任务栏固定项和任务栏隐藏策略仍由用户管理。

支持目标为 Windows 11 x64 和 .NET Framework 4.8 以上。实测为 1920 × 1080、125% 缩放的主屏。程序清单采用系统 DPI，混合缩放的多屏仍需实测。

## 代码地图

| 路径 | 职责 |
| --- | --- |
| `src/DesktopLinks.cs`、`src/ShortcutWindow.cs` | 已有桌面快捷方式、按页提取图标、搜索和原链接启动 |
| `src/DeployWindow.cs`、`src/DeployActions.cs` | 手动部署与复原预览、右键和托盘入口、确认后的刷新 |
| `src/Deployment.cs`、`src/DesktopIcons.cs` | 四组分配、底栏覆盖、部署和撤销、Explorer 图标状态及恢复 |
| `src/DeploymentTests.cs`、`src/UpdateTests.cs` | 隔离目录、图标开关模拟、恢复与失败回滚、更新来源和版本校验 |
| `src/ReleaseCheck.cs`、`src/UpdateChannels.cs`、`src/UpdateNotice.cs` | 版本和安装包检测、每日检查、手动入口及托盘提示 |
| `src/Program.cs`、`src/Profile.cs` | 同一账户会话内的单实例、启动与退出事件、异常恢复助手、身份选择和界面偏好 |
| `src/Folders.cs`、`src/Choices.cs`、`src/Manager.cs` | 原目录校验、临时属性与回滚、按身份保存分组、管理窗口 |
| `src/Widget.cs`、`src/FanView.cs`、`src/FanFocus.cs` | 右侧贴边窗口、旋展、单扇区缩放与命中、搜索、外观选择 |
| `src/Library.cs`、`src/ItemActions.cs` | 文件与文件夹的路径引用、拖放、添加、换组、启动和移除 |
| `src/Personal.cs`、`src/PersonalWindow.cs` | 四组命名、可选底栏位置、右键打开程序和参数 |
| `src/Sakura.cs`、`src/Petals.cs`、`src/Artwork.cs` | 花心、图标、折纹、扇骨、星轨和小螃蟹 |
| `src/Dock.cs`、`src/DockFocus.cs`、`src/Frost.cs`、`src/Layers.cs`、`src/UI.cs` | 底栏、双跳动效、磨砂缓存、材质、菜单和可访问名称 |
| `src/Pins.cs`、`src/PinChanges.cs`、`src/Win.cs` | 固定应用解析、变化通知、手动入口、窗口切换和任务栏避让 |
| `src/build.ps1`、`src/app.manifest`、`src/package.ps1` | x64 构建、程序清单、图标嵌入、白名单打包和 SHA-256 清单 |
| `src/Tests.cs`、`src/SpringTests.cs`、`src/PortableTests.cs`、`src/CollectionTests.cs`、`src/verify.ps1` | 隔离目录、交互测试和进程级恢复验证 |
| `src/AccountData.cs`、`src/Login.cs` | 账户存档、旧版导入、首次标记、登录快捷方式、撤销与重试 |
| `src/ShortcutCopies.cs`、`src/FolderBadge.cs` | 物理文件夹、快捷方式复制与去重、图标生成和复原 |
| `src/StartupTests.cs`、`src/UserPinTests.cs`、`src/ShortcutCopyTests.cs`、`src/FolderBadgeTests.cs`、`src/verify-login.ps1` | 模拟个人和公共桌面、存档迁移、异常恢复及登录测试 |

## 一键部署和复原

1. 只有全新账户首次常规启动才自动部署。操作前保存首次标记。旧用户的部署、手动模式和明确复原都会保留。`--setup` 进入手动部署或复原窗口，已运行的副本用命名事件响应。`--demo` 使用独立的「体验会话」。
2. 部署前检查恢复助手，保留当前有效目录和收藏。扫描当前账户实际桌面的普通直属目录并按路径去重，新增项分给目录最少的组，平局取编号最小的组。桌面路径、文件夹身份和文件保持不变。避开已隐藏、系统、重解析点和不可访问项。
3. 部署期底栏优先显示资源管理器与快捷方式。优先复用「快捷方式」或 `Shortcuts`，均不存在时新建个人桌面的「快捷方式」。使用嵌入的 `StackPages.png` 生成 10 个尺寸的图标和相对路径 `desktop.ini`。有同名设置时不覆盖。复制个人及公共桌面直属普通 `.lnk`、`.url`，同名同内容复用，冲突编号。只重试首次未完成的项。`快捷方式副本.bin` 和 `快捷方式图标.bin` 分开记录。复原核对文件身份、校验值、原件和用户引用。遇到额外数据流、用户修改或身份不符时保留文件。
4. `本地数据/一键部署.bin` 通过 LocalRecord 保护，保存桌面身份、图标原状态、新建目录身份、底栏选择和分组。部署中管理的目录写入这份记录，原配置和独立收藏继续保留。重启按身份匹配，略过同名替换。
5. `IFolderView2` 只切换 `FWF_NOICONS`。图标原先可见时，先写 `桌面图标恢复.bin` 再隐藏。正常退出/异常恢复按本次会话的记录恢复，保留部署供下次启动。明确「一键复原」按首次部署快照恢复，撤销部署并恢复底栏和原有分组。保留原位置和当前账户，避免丢失恢复依据。
6. `登录设置.bin` 保存首次状态、开关和待复原意图。默认在当前用户「启动」文件夹添加可见的 `简桌.lnk`，参数 `--startup`。用户主动关闭或移除启动项后不会自动重建。手动打开新版本会尝试修复旧目标已失效或版本落后的自启入口。常规退出保留部署和自启动，显式复原会取消二者。故障后先处理待复原操作，启动设置损坏时可手动复原。

## 数据与恢复

- 四组默认名称为收件箱、课程、项目、资料。编号 1 到 4 保持稳定，重命名只更新显示名称。全新账户首启会按目录数量分组。`--demo` 单独使用样例、模拟桌面和模拟图标状态，不写真实账户的启动项。
- `Session.Entries` 存放受管理的桌面目录或样例目录。`Library.Items` 仅保存个人主动添加的路径引用，支持普通文件及任意可访问的本机普通目录。两者按路径去重后在同一面板显示。按文件名和扩展名过滤，列表每页 60 项。移除收藏只写本机索引。重新拖入已有条目时改变分组。
- 文件按绝对路径打开，因而可兼容保存时替换原文件的软件，文件被替换后会访问当前位置的新内容。目录核对身份。文件拖放只接受 Windows 文件列表，返回链接或复制效果，拒绝移动。收藏不会传入 `Lease.Apply`。
- 「仅入口」按卷、文件编号和创建时间匹配选择，不写原目录属性。自动隐藏需要完整匹配已有身份，新增目录不会自动纳入。检测到同名替换时，重新选择后才允许操作。
- 可选隐藏对固定磁盘上符合条件的直属目录使用句柄，只处理隐藏与系统两位。先持久化恢复日志，再设置属性。跳过原先已隐藏、系统、重解析点及无法安全打开的目录。还原时保留其他属性。发生未解析身份时保留日志，避免误改同名对象。
- 正式版存档位于 `%LOCALAPPDATA%\SimpleDesk\本地数据`。敏感记录由 DPAPI 绑定当前 Windows 账户，附加信息取自稳定的账户目录。首次原位升级从旧程序相邻的「本地数据」读取已知文件，逐份解密、重新保护、回读校验，再整体提交。已有共享存档时绝不由其他程序目录覆盖。原记录、用户路径和备份不进入发行包。
- `自选入口.bin` 保存手动添加的有序链接。读取失败时沿用上次可用列表并拒绝覆盖损坏的存档。手动链接优先于等价的任务栏入口。底栏文件对话框优先打开个人桌面的「快捷方式」，再找 `Shortcuts` 和桌面。
- `--exit` 正常退出，恢复会话中的临时隐藏并保留部署。`--restore` 撤销部署、关闭自启动、恢复临时属性、停用下次自动隐藏。`--watch` 是内部恢复助手参数。遇到两进程同时异常退出，请使用同一 Windows 账户重新打开。

## 界面与事件

三款菜单共用同一套扇区矩阵，绘制与按钮区域同步，放大时将当前扇区移到顶层。拖动外部文件到花朵时保持菜单展开。收起后只保留花朵的点击范围，动画计时器停止。扇面展开后按交互状态调整刷新率。底栏跟随系统任务栏在底部让位。磨砂模式按需读取本机系统壁纸文件，缓存小尺寸模糊亮度，不捕获其他窗口。

底栏以文件资源管理器开头，第二格默认为「快捷方式」，未部署时可由使用者指定的其他常用文件夹替代。可选的优先应用排在其后。快捷方式面板每次打开读取个人和公共桌面，以及各自「快捷方式」和 `Shortcuts` 文件夹中的普通链接，后台按页提取图标，不扫描其他子目录。悬停按图标原始中心计算连续缩放，文字只画字形和描边，停稳后计时器停止。右键指定的程序使用 `ProcessStartInfo` 直接接收带引号的原路径，也可以只复制路径再启动。默认打开文件使用 Windows 文件关联。

固定项通过 `RegNotifyChangeKeyValue` 与 `FileSystemWatcher` 订阅变化。连续事件合并约 420 毫秒，图标读取在后台 STA 线程执行。事件正常订阅后不会空闲循环扫描固定项。检测到系统键不可用时尝试恢复订阅，用户也可以手动刷新或加本机快捷方式。任务栏内部记录的解析依赖 Windows 实现。

## 更新提醒与发布约定

- 三段正式版本 `vX.Y.Z`。同步核对 `Program.cs`、`app.manifest`、`UpdateTests.cs`、`docs/使用说明.txt`、README、CHANGELOG、交接文档和 Release。程序集与应用清单的第四段为 0，产品版本为三段。显式指定 .NET Framework 4.8，TLS 使用系统默认值。
- 自动模式优先读取腾讯云 [SHA256SUMS.txt](https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/SHA256SUMS.txt)，读取或包检查失败再尝试 GitHub。有效的同版或旧版响应不会继续查询 GitHub。指定来源后仅访问该来源。切换会取消旧请求，迟到的结果不弹窗。`更新来源.bin` 与已有的提醒设置分开保存。自动检查至少间隔 24 小时，手动检查不受此限制。
- 腾讯云清单限制为 512 字节以内的单行 ASCII。64 位十六进制 SHA-256、两个空格、`SimpleDesk-vX.Y.Z-win-x64.zip`。程序从固定根目录构建 URL，发现更高版本再用 HEAD 核对 ZIP。GitHub 读取最新正式标签和附件响应头。用户确认后用浏览器下载或打开发布页。程序不会自动下载、校验本地 ZIP 或替换可执行文件。
- 每次只打包一次。腾讯云静态托管 `https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/` 为默认入口，先传 ZIP，验证可下载后再更新同目录清单。保留旧包。GitHub Release 同步使用同一份 ZIP 和清单，附中文说明。两端匿名下载后都要验证 SHA-256、程序版本和更新结果。具体步骤见[交接文档](HANDOFF.md)。
- 从 v1.0.2 或更早版本首次升级，请退出并备份，直接用资源管理器在原账户、旧程序位置打开新版。若宿主将 AppData 虚拟化为其软件包专用缓存，会触发路径检查。改用 Windows 资源管理器双击启动，核对存档确实在用户本地目录。降级前先执行新版的一键复原、退出并恢复旧版备份。

## 构建与复验

在仓库根目录用 **Windows PowerShell 5.1** 执行。命令为每次测试建立独立目录，避免覆盖正在运行的程序。构建只依赖系统框架、WPF 和内置的 64 位 C# 编译器。

```powershell
$qa = Join-Path ([IO.Path]::GetTempPath()) ('DeckQA-' + [guid]::NewGuid().ToString('N'))
& '.\src\build.ps1' -Destination $qa -Tests
& (Join-Path $qa 'DeckTests.exe')
if ($LASTEXITCODE) { throw '功能检查失败' }
& '.\src\verify-login.ps1' -WorkRoot $qa -Executable (Join-Path $qa 'VerifyDesktop.exe')
& '.\src\verify.ps1' -WorkRoot $qa -Executable (Join-Path $qa '简桌.exe')
& '.\src\package.ps1' -Executable (Join-Path $qa '简桌.exe') -Destination (Join-Path $qa 'release')
```

功能测试通过 `DECK_TESTS` 将可写桌面替换为模拟目录，真实任务栏只读。自动通知测试使用专门建立的临时注册表项和样例链接。登录测试只接受 `DECK_PROCESS_TESTS` 专用构建，共用一份模拟账户。正式程序验证脚本所有调用都带 `--demo`。进程测试只终止新建测试目录中的副本，涉及短暂的界面展示。`DeckTests.exe --preview` 会生成包含本机背景与应用图标的预览，禁止直接作为公开素材。

发行验收要求新装无个人内容、原路径和目录身份不变、收藏改名和移除不改变原件、仅入口模式可正常枚举、隐藏后可恢复、九种搭配有效、空闲无时钟层、压缩包无本机数据。实测结果和数目见[验证记录](docs/verification.md)。
