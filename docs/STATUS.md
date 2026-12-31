# 开发进度

- 当前版本：[v1.5.0](https://github.com/nyamuch1/PhotoMotion/releases/tag/v1.5.0)。Windows x64 构建附 SHA-256 和构建来源记录。
- 技术路线：C#、.NET 10 LTS、WPF 设置窗口、WinForms 托盘、Win32 桌面宿主、GDI+ 和 Media Foundation。[Microsoft .NET 支持策略](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)
- 待办：全屏暂停的原始异常待实机复测。显示器热插拔、混合 DPI、锁屏/睡眠、安装向导交互和长时间稳定性仍待验收。

## 2027-01-01 · v1.5.0 发布

- 纳入逐屏来源分配、按列表设置播放目录、命名播放分组及下拉框切换修复。现有逐屏来源和命名分组可以继续使用。
- 打标前在本地 Windows 环境运行 ImageChecks、MotionChecks 和 `Test-WindowsInstallRegistry.ps1`，结果通过。
- 标签触发现有 Windows 发布流程。该流程从标签构建 Windows x64 安装包，执行 ImageChecks、MotionChecks、注册表与静默安装卸载检查，并生成发行说明、SHA-256 校验文件和构建记录。

## 2027-01-01 · 每个分组独立使用自己的播放目录

- 复现目录仅保存在命名分组时无法播放的问题。旧逻辑又用屏幕的手动播放列表筛选，可能使分组的实际队列为空。
- 命名分组改为直接使用自己的保存目录。「设为播放目录」开关只修改当前选择的手动列表或命名分组。继续读取现有的版本 9 配置，之前保存的分组目录可以直接使用。
- ImageChecks 复现了目录只存在于命名分组时的切换和恢复。隔离 WPF Release 构建 0 个警告、0 个错误，验证下拉框切换后目录开关和实际画面都更新，手动列表及另一块屏幕保持各自的配置。MotionChecks 和 `git diff --check` 通过。
- 使用 `Build-WindowsSetup.ps1 -Runtime win-x64` 构建安装包并复制到 `D:\PhotoMotion\PhotoMotion-Wallpaper-1.4.0-win-x64-GroupDirectories-Setup.exe`。复制后的 SHA-256 和 7-Zip 完整性检查通过。

## 2027-01-01 · 下拉框直接切换播放分组

- 「播放分组」下拉框的选择事件现在会更新目标显示器的实际播放队列。无已启用目录的分组可继续编辑，并保留当前播放。新建分组后首次可用「使用此分组播放」按钮启动。
- Windows .NET SDK 10.0.404 下的隔离 WPF Release 构建 0 个警告、0 个错误。使用真实下拉框和模拟横竖双屏，验证了壁纸切到新组、另一屏保持原画面、空分组保留播放，以及连续切换以后最后选择的分组生效。ImageChecks、MotionChecks 和 `git diff --check` 通过。物理双屏壁纸仍待实机确认。
- 通过 `Build-WindowsSetup.ps1 -Runtime win-x64` 构建并复制到 `D:\PhotoMotion\PhotoMotion-Wallpaper-1.4.0-win-x64-PlaybackGroupSwitch-Setup.exe`。复制后的 SHA-256 和 7-Zip 完整性检查通过。

## 2027-01-01 · 逐屏播放目录和风格分组

- 来源卡片的分配菜单只管理目标屏幕。进入该屏的「已分配来源」后，可逐个设置播放目录。每屏可建立多个命名分组，单独编辑成员，并明确切换当前播放的分组。命名分组播放其中已设为播放目录的来源。
- 配置升级到版本 9，按屏幕标识与来源路径保存分配、播放开关、分组和当前分组。旧配置已生效的来源继续作为手动播放列表。撤销分配会移除分组成员，删除分组会保留目录和播放开关。关闭当前队列的最后一个播放目录时，只撤下该屏的壁纸。
- Windows .NET SDK 10.0.404 Release 构建为 0 个警告、0 个错误。ImageChecks 和 MotionChecks 通过。用模拟横竖双屏验证了分开分配与启用、分组切换、空队列撤下及重新加载配置。隔离 WPF 测试验证了分配菜单、卡片开关、新建分组、成员及激活入口。物理双屏壁纸与热插拔待实机验证。
- 通过 `Build-WindowsSetup.ps1 -Runtime win-x64` 构建并复制到 `D:\PhotoMotion\PhotoMotion-Wallpaper-1.4.0-win-x64-PlaybackGroups-Setup.exe`。复制后的 SHA-256 和 7-Zip 完整性检查通过。

## 2027-01-01 · 为指定显示器分配并播放

- 来源卡片按目标显示器提供「分配并播放」和「仅分配」。对已分配的来源可直接选择「播放此来源」。播放操作优先在目标屏预载此来源，等待目录扫描和首帧就绪后切换，之后继续使用该屏的播放队列。
- Windows .NET SDK 10.0.404 的 Release 构建为 0 个警告、0 个错误。`dotnet run --project tests/PhotoMotion.ImageChecks -c Release` 验证模拟双屏的定向播放、扫描等待、坏图跳过和空目录保持原画面。`dotnet run --project tests/PhotoMotion.MotionChecks -c Release` 通过。物理双屏桌面显示待实机验证。
- 通过 `Build-WindowsSetup.ps1 -Runtime win-x64` 构建安装包并复制到 `D:\PhotoMotion\PhotoMotion-Wallpaper-1.4.0-win-x64-AssignAndPlay-Setup.exe`。复制后的 SHA-256 和 7-Zip 完整性检查通过。

## 2027-01-01 · 来源库按显示器分组

- 来源卡片可直接指定目标显示器。来源库增加「全部来源」和逐屏的「已分配来源」分组，点选显示器预览时切换到该屏分组。在逐屏分组内添加的目录或视频会同时分配给该屏。来源库复用已有的四宫格和图集。
- 复用按显示器标识、来源路径和类型存储的分配配置。首次分配时，该组从一个来源开始，后续可继续添加。独立播放中，选择「使用全部来源」的屏幕仍使用完整库。切回同步时保留逐屏分组，恢复独立播放后继续使用。
- Windows .NET SDK 10.0.404 下运行 `dotnet build src/PhotoMotion.P0/PhotoMotion.P0.csproj -c Release`，0 个警告、0 个错误。`dotnet run --project tests/PhotoMotion.MotionChecks -c Release`、`dotnet run --project tests/PhotoMotion.ImageChecks -c Release` 和 `git diff --check` 通过。
- Windows 隔离测试用模拟横竖双屏和本地位图，验证 WPF 分组、从卡片向未选中屏幕分配、各屏不同队列、保留至少一个来源、组内添加和取消分配、同步模式复用配置，以及显示器和来源顺序变化后的恢复。物理双屏桌面显示和热插拔仍待实机验证。
- 使用 `Build-WindowsSetup.ps1 -Runtime win-x64` 和 NSIS 3.13 从当前工作区构建安装包，复制到 `D:\PhotoMotion\PhotoMotion-Wallpaper-1.4.0-win-x64-DisplayGroups-Setup.exe`。复制后的 SHA-256 与构建记录一致，7-Zip 完整性检查通过。

## 2026-12-26 · README 界面展示

- README 将 Windows x64 安装包入口、界面预览和配置步骤放在前面，补充来源库四宫格封面、应用内图集和逐屏分配的用法。
- 在 Windows 下使用 .NET SDK 10.0.404，从 v1.4.0 源码的临时副本运行 `dotnet build -c Release`，结果为 0 个警告、0 个错误。使用隔离配置和模拟的横竖双屏排列，在实际 WPF 设置窗口中采集深色总览、浅色目录图集和窄窗布局。截图保存在 [docs/screenshots](screenshots/)。

<details>
<summary>ImageGen 内置模式生成演示壁纸的提示词</summary>

> Create one wide contact sheet of 12 different original photorealistic scenic wallpaper photographs in a structurally exact 4-column by 3-row grid. Exactly equal rectangular cells aligned to quarters of the width and thirds of the height. The four cells in row one show blue mountain lake, pine forest ridge, alpine glacier overlook, and green valley foothills. Row two shows rocky coastal sunrise, turquoise waves, a sandy bay seen from above, and orange sunset over the sea. Row three shows a rainy blue-hour city street with warm neon reflections but no readable signs, skyscrapers at twilight, a city crossing in light rain, and a warm-lit skyline. These image regions will be used as temporary wallpaper samples in real Windows product screenshots, so make every cell a distinct scene with photo detail, well-balanced color, and clearly independent edges. Edge-to-edge images, with no gutters, borders, lettering, watermark, people in foreground, computer, window frames, mockups, labels, or UI.

</details>

## 2026-12-26 · v1.4.0 发布

- 将来源库四宫格封面及应用内浏览、逐屏直接分配、托盘壁纸开关和设置窗口性能优化纳入 `v1.4.0`。发布源码来自 `main`，版本说明见 [RELEASE_NOTES.md](RELEASE_NOTES.md)。
- 发布流程从标签源码构建 Windows x64 安装包，运行播放、配置、安装注册表及静默安装卸载检查，并附 SHA-256 校验及构建来源记录。

## 2026-12-26 · 设置窗口最大化性能

- 来源封面在后台合成为一张冻结位图并缓存，减少界面逐格缩放和裁剪。改变窗口宽度时合并连续的列数调整，普通扫描状态更新仅刷新对应条目的状态。设置窗口缩放和滚动期间短暂延后实时预览刷新。
- 显示器预览复用最长边 256 像素的缓冲区，尺寸按显示器比例确定。合成线程占用位图时，预览立即跳过本次写入并在之后重试。桌面壁纸保持原有渲染路径。[WPF 位图非阻塞锁](https://learn.microsoft.com/en-us/dotnet/api/system.windows.media.imaging.writeablebitmap.trylock)
- Windows 11 构建 28000、.NET SDK 10.0.404、2560 × 1440 和 1920 × 1080 双屏上，用 81 个临时来源、4K 图片和同一组滚轮消息对照测试。设置窗口最大化时，每次界面处理的第 95 百分位从 12.84 毫秒降至 2.60 毫秒，最长一次从 42.03 毫秒降至 4.54 毫秒。连续四轮最大化／还原测试从 2072 毫秒降至 1225 毫秒，其中包含固定等待时间。前后均滚动了 1152 WPF 逻辑像素。数据来自隔离测试的窗口消息处理，未测量整个系统的端到端输入延迟。 另验证竖屏最大化、滚动后继续显示双屏预览图像，以及四宫格封面和来源分配。Windows Release 构建 0 警告、0 错误，MotionChecks、ImageChecks 和 `git diff --check` 通过。 `Build-WindowsSetup.ps1 -Runtime win-x64` 生成的安装包通过 7-Zip 完整性及 SHA-256 校验，已放入 `D:\PhotoMotion\窗口最大化修复`。

## 2026-12-26 · 来源库四宫格封面与直接分配

- 来源库首页使用自适应卡片。图片目录为横向 16:9 封面，从目录及其子目录随机抽取最多四张不同的可读图片拼成四宫格。图片不足时保留空格，点击封面可浏览图片，更多菜单可以更换封面。后台按需生成并有界缓存封面。
- 删除 WPF 与 WinForms 的来源启用按钮及菜单项。已添加的来源始终可供分配，读取旧配置时将原停用来源恢复可用。WPF 卡片可直接修改当前显示器的来源选择，个性化分配时切换到各屏独立播放。
- 用合成彩色图片在 Windows 上验证四个格子对应不同原图、宽高比 16:9、列数变化、窗口滚轮、空目录和少量图片、点击封面、旧配置迁移和直接分配。Windows Release 构建 0 警告、0 错误，MotionChecks、ImageChecks 和 `git diff --check` 通过。 `Build-WindowsSetup.ps1 -Runtime win-x64` 生成的安装包通过 7-Zip 完整性和 SHA-256 校验，保存在 `D:\PhotoMotion\来源库四宫格封面`。

## 2026-12-26 · 来源库内浏览图片

- 图片目录增加「查看图片」入口。图集在设置窗口内展示目录及子目录中的图片，支持返回、刷新和翻页。卡片宽高比为 16:9，按可用宽度自动调整列数，竖图完整显示。浏览停用目录不会改变播放状态。
- 使用后台目录扫描与现有解码器，缩略图分批加载，每页最多 24 张。刷新、换页或返回会取消上一批请求。无法解码的图片有占位提示。
- 在 Windows 11 构建 28000、.NET SDK 10.0.404 下，用 30 张隔离图片验证递归浏览、停用目录、损坏占位、原生滚轮消息、两页浏览及返回。调整窗口宽度后从 1 列变为 5 列，卡片保持横向 16:9。Windows Release 构建 0 警告、0 错误，MotionChecks、ImageChecks 和 `git diff --check` 通过。 通过 `Build-WindowsSetup.ps1 -Runtime win-x64` 生成本地安装包，7-Zip 完整性和 SHA-256 核对通过，文件保存在 `D:\PhotoMotion\来源库图片预览`。

## 2026-12-26 · 托盘一键启用或禁用壁纸

- WPF 和 WinForms 设置窗口共用全局壁纸开关，均可在托盘菜单里操作。禁用时停止渲染、释放播放器并撤下桌面壁纸窗口。重新启用后按原来的逐屏启停和来源分配恢复播放。设置会自动保存，已有配置默认启用。
- Windows 11 构建 28000 和 .NET SDK 10.0.404 上的 Release 构建为 0 警告、0 错误，MotionChecks、ImageChecks 和 `git diff --check` 均通过。隔离窗口测试执行了 WPF 最小化及 WinForms 隐藏时的托盘菜单项，验证帧停止、按原选屏恢复及自动保存。测试使用临时配置和生成的图片。用 `Build-WindowsSetup.ps1 -Runtime win-x64` 生成的本地安装包通过 7-Zip 完整性及 SHA-256 校验，放到 `D:\PhotoMotion\托盘快捷开关`。

## 2026-12-26 · v1.3.0 发布

- 将图片和视频混播、WPF 设置界面及竖屏布局、来源库滚动修复纳入 `v1.3.0`。发布标签以 `视频动态壁纸` 分支为来源，版本说明见 [RELEASE_NOTES.md](RELEASE_NOTES.md)。
- 发布流程从标签的干净源码构建 Windows x64 安装包，执行 MotionChecks、ImageChecks、安装注册表回归及静默安装卸载检查，并附上 SHA-256 和构建来源记录。

## 2026-12-26 · 竖屏布局、预览背景与来源库滚轮

- 显示器排列画布按可用宽度、虚拟桌面比例和当前窗口可用高度测量。深浅主题背景随画布一同缩放，预览框继续按原始坐标等比例排列。
- 窄窗以「显示器」「来源库」「播放设置」三个页面分配完整内容区，顶部播放按钮在更窄的宽度换行。宽窗仍用左右两栏和底部播放控制。
- 来源库直接处理指向其区域的 Windows 滚轮消息，并保留 WPF 路由滚轮入口。列表使用虚拟化，每行宽度绑定到实际可滚动视口，缩窄时同步更新。开关仅在鼠标、键盘或辅助功能主动切换时更新来源。扫描和布局绑定只更新显示状态。
- 在 Windows 11 构建 28000、.NET SDK 10.0.404 上，用 72 个本地临时目录和混合横竖屏拓扑进行隔离测试。向窗口发送五次 `WM_MOUSEWHEEL`，新版滚动 240 WPF 逻辑像素，之前没有滚动。持续滚到末项后核对目录及启用状态完整，再通过辅助功能验证主动启停。验证 540 × 960、390 × 690、360 × 480 和 1120 × 790 窗口布局，深色画布随缩放从约 458 × 245 变为 291 × 157，最小窗口的来源滚动视口为 99 逻辑像素。 宽窗切到最窄尺寸时，旧列表行仍占约 581 逻辑像素，超过约 278 的列表宽度。绑定后开关和菜单均位于 258 逻辑像素的有效行宽内。
- Windows Release 构建 0 警告、0 错误，MotionChecks、ImageChecks 和 `git diff --check` 通过。以 `Build-WindowsSetup.ps1 -Runtime win-x64` 生成修复包，通过 7-Zip 完整性和 SHA-256 校验。只将安装包放到 `D:\PhotoMotion\竖屏布局与滚动修复`，未覆盖本机已安装应用或同步远程。

## 2026-12-26 · 修复深色主题和来源库滚动

- Windows 11 标题栏的背景和文字随应用主题同步切换。来源操作菜单和下拉选项使用主题颜色绘制，包括高亮和停用状态。
- 来源库使用像素滚动，继续虚拟化和复用列表容器。扫描计数、启停和分配徽章原位更新。窄且矮的窗口使用显示器与来源库切换按钮，高级设置以浮层打开，避免挤掉来源列表。
- 在 Windows 11 构建 28000 与 .NET SDK 10.0.404 下，用 48 条隔离来源验证滚轮、拖动滚动条、滚到底以及扫描状态更新时保持滚动位置。实测 620 × 540 的最小窗口打开高级设置后仍可滚动，旧版在原最小窗口的列表视口为 0。原生标题栏实测浅色和深色分别为 RGB 243 和 32，菜单及下拉文字随主题切换。
- Windows `dotnet build src/PhotoMotion.P0/PhotoMotion.P0.csproj -c Release` 通过，0 警告、0 错误。MotionChecks、ImageChecks 和 `git diff --check` 通过。`Build-WindowsSetup.ps1 -Runtime win-x64` 生成的安装包通过 7-Zip 完整性及 SHA-256 校验，已复制至 `D:\PhotoMotion\深色与滚动修复`。未覆盖安装或同步远程。

## 2026-12-26 · 修复显示器排列首次布局

- WPF 预览将投影后的显示器矩形直接用作预览框的测量与排列尺寸，首次打开即按当前画布的可用宽高布局。预览图采用实际排列尺寸生成。移除预览框内的常驻文字，悬浮和辅助功能名称继续提供编号、分辨率和状态，停用屏幕继续显示灰色遮罩。
- 在 Windows 11 构建 28000 与 .NET SDK 10.0.404 下，用实机双屏拓扑验证首次打开时的预览位置和尺寸。用模拟的横竖混排、负坐标及 100%／150% 缩放验证窄窗首次布局，并检查后续缩放、点击选屏、隐藏文本和悬浮信息。 单次布局对照中，旧版首次把两块预览都排成约 14 × 24，新版在首次布局即得到预期的 81 × 146 和 197 × 109。
- Windows Release 构建 0 警告、0 错误，MotionChecks、ImageChecks 和 `git diff --check` 通过。以 `Build-WindowsSetup.ps1 -Runtime win-x64` 生成修复版安装包，7-Zip 完整性及 SHA-256 校验通过，仅将安装包复制到 `D:\PhotoMotion\显示器排列修复`，未覆盖安装。

## 2026-12-26 · 本地设置界面现代化

- `视频动态壁纸` 分支新增 .NET 10 WPF 设置窗口，默认从原来的应用入口打开。界面使用标准 WPF 控件和资源字典，未引入第三方 UI 包。WinForms 回退入口为 `PhotoMotion.exe --legacy-settings`。窗口、托盘、WorkerW 宿主和原播放器继续共用一个进程。为避免 WPF 初始化时锁定进程 DPI 模式，通过应用清单统一声明 PerMonitorV2。
- 新界面包含顶部播放控制、可点击的多屏 Canvas 预览、逐屏设置、统一来源库、全局播放条和高级设置，并支持浅深主题、自动保存和保存结果提示。来源库直接显示每屏分配，后台任务负责目录枚举、去重和队列构建。过期队列结果会被丢弃，单屏来源修改复用其他屏幕的队列。扫描缓存保存在内存中，清理时丢弃停用来源的缓存并安排启用来源重扫。
- 配置升至 v8，可读取 v1–v7 并保留现有迁移、原子保存及备份恢复。独立播放可按屏覆盖分辨率和默认间隔，同步播放可使用跨屏拼接。视频继续使用 Media Foundation，选项可降低帧输出分辨率。软件渲染开关只作用于 WPF 设置窗口。诊断为有限的本次运行记录。
- Windows 11 构建 28000、.NET SDK 10.0.404 上运行 `dotnet build src/PhotoMotion.P0/PhotoMotion.P0.csproj -c Release`，0 警告、0 错误。运行 `dotnet run --project tests/PhotoMotion.MotionChecks -c Release` 和 `dotnet run --project tests/PhotoMotion.ImageChecks -c Release` 均通过。新增回归覆盖 v7 迁移、逐屏间隔与主题的保存、异步队列和旧 UI 启动参数。附加扫描验证在本地 NTFS 临时目录创建 12,000 个占位图片文件和两组重叠分配，扫描、去重及队列发布用时 263 毫秒，最慢单次 `Poll` 为 3.8 毫秒。
- 隔离窗口测试通过横竖混排、负坐标、模拟 100% 与 150% DPI、点击选屏、来源分配、自动保存、窄窗、深色、跨屏绘制、隐藏恢复和 WinForms 回退，并使用本地生成的 H.264 视频验证实际解码与降低帧输出尺寸。真实系统的 GPU 为 NVIDIA GeForce RTX 5070 Ti 和 AMD Radeon Graphics。从安装包提取的发布版通过实际设置窗口启动、UI Automation 播放控制以及关闭后继续播放和退出清理检查。双屏环境的两块壁纸窗口均挂在 Progman 下并禁用输入。提取版首轮未检测到桌面壁纸窗口，随后两次用同一产物复测均通过，偶发挂载待继续观察。
- 本地使用 NSIS 3.13 执行 `Build-WindowsSetup.ps1 -Runtime win-x64`，安装包保存在 `artifacts/ui-modernization/`。7-Zip 完整性检查和 SHA-256 核对均通过。尚未操作安装向导或执行覆盖安装，真实混合 DPI 热插拔、Explorer 重启、锁屏与睡眠恢复及 24 小时测试仍待验收。本轮未同步远程仓库。

## 2026-12-01 · 图片和视频混合循环

- 设置总览使用同一「壁纸来源」列表添加多个图片目录、多个视频目录和手动指定的视频文件。「此屏来源」可多选，共享目录可供多屏同时选用。各屏独立模式分别维护队列，`各屏同步`模式共用一个播放器和时钟。目录继续递归扫描、监控和重扫，重叠来源的文件去重。
- 照片按换图间隔显示，视频播放到结尾后再切换。默认随机，每轮重新洗牌，避免轮与轮之间立即重复当前项。保留照片运镜和七种照片转场，涉及视频时预加载首帧并交叉淡入淡出。正常播放只保留当前与下一项。不可用文件跳过，暂时无有效候选时保留最后画面。
- 配置版本升至 7，按路径和来源类型保存勾选项。同一物理目录可以分别注册为图片来源和视频来源。旧图片绑定保留，v5/v6 的视频来源迁移到共享列表并加入原屏的来源选择。
- Windows x64 构建 28000、.NET SDK 10.0.404 上，`dotnet build src/PhotoMotion.P0/PhotoMotion.P0.csproj -c Release` 通过，0 警告、0 错误。`PhotoMotion.MotionChecks`、`PhotoMotion.ImageChecks` 和 `git diff --check` 均通过。隔离测试用实际 MP4 和 PNG 验证混播转场像素、整段视频播放、坏文件跳过、暂停恢复、单文件循环、每轮洗牌、跨屏共用目录，以及同步与独立播放。物理多屏桌面合成和长时间运行仍待验收。
- 旧实例正常退出，已从本次 Release 输出启动设置窗口，并用 Windows UI Automation 确认「此屏来源」「壁纸来源」、三个添加入口及「随机播放」。本次启动未手动选择用户文件。

## 2026-12-01 · 视频来源按显示器绑定

- 从顶部选择显示器后，在「此屏视频壁纸」设置该屏的单个视频或视频目录。同一目录只能绑定一台显示器，在另一屏重新选择该目录会转移绑定，原屏恢复照片。其他屏可独立循环不同视频或继续播放照片。设置窗口和托盘的视频前后切换跟随当前选择，暂停仍作用于所有屏幕。
- 配置版本升至 6，按显示器标识保存来源。v5 的全局视频迁移到原先指定的独占屏，未指定时优先选启用的主屏。断开或停用显示器释放该屏播放器并保留绑定。每个活动视频保留自己的帧，按屏幕物理像素选择覆盖尺寸，有界并发扫描视频目录。
- Windows x64 构建 28000、.NET SDK 10.0.404 下，应用 Release 构建通过，0 警告、0 错误，`PhotoMotion.MotionChecks`、`PhotoMotion.ImageChecks` 和 `git diff --check` 均通过。使用隔离的三屏拓扑与实际 MP4 验证两个目录与照片同时播放、按屏切换、目录转移、解绑、配置迁移及模拟断开重连。物理热插拔和真实桌面多屏合成仍待验收。
- 旧实例正常退出，从隔离的 Release 输出运行新版 `PhotoMotion.exe --configure`。确认设置窗口已打开，Windows UI Automation 找到「此屏视频壁纸」和两个循环入口。

## 2026-12-01 · 视频动态壁纸

- 设置总览新增「循环单个视频…」「循环视频目录…」和「切回照片」。视频目录递归扫描，按完整路径排序、播完回绕。目录模式可用设置窗及托盘前后切换，手动暂停和全屏暂停沿用现有控制。重新选择同一目录可重扫。配置版本升至 5，旧版配置仍从照片模式启动。
- 视频默认静音，启用屏幕共享同一帧，分别按视口等比裁剪。目录切换时保持旧帧直至新视频首帧就绪，坏文件跳过，缺失或全部不可用时提示并限频重试。沿用现有 Explorer 挂载、刷新和退出路径。视频使用 Windows Media Foundation 异步打开与解码，GDI+ 绘制共享位图。共享帧最长边 3840 像素、面积上限约 415 万像素。没有增加第三方运行时依赖。[异步打开](https://learn.microsoft.com/windows/win32/api/mfapi/nf-mfapi-mfbegincreatefile) · [视频帧传输](https://learn.microsoft.com/en-us/windows/win32/api/mfmediaengine/nf-mfmediaengine-imfmediaengine-transfervideoframe)
- Windows x64 构建 28000、.NET SDK 10.0.404 上，`dotnet build src/PhotoMotion.P0/PhotoMotion.P0.csproj -c Release` 通过，0 警告、0 错误。`dotnet run --project tests/PhotoMotion.MotionChecks -c Release` 与 `dotnet run --project tests/PhotoMotion.ImageChecks -c Release` 均通过。新增回归覆盖视频与照片扫描隔离、顺序、单文件来源、Unicode 路径和 v4 配置迁移。`git diff --check` 通过。
- 隔离的 Windows 播放检查用本地 960 × 540 MP4 验证实际像素变化、单文件循环、目录顺序和回绕、损坏及缺失文件、20 次取消异步打开、暂停恢复、竖屏覆盖、模拟双屏共享画面、设置窗口初始化及切回照片后的释放。实际桌面壁纸未切换。下一步是在真实 Explorer 桌面上验收视频画面和桌面交互，复测全屏暂停、热插拔与长时间资源占用。
- 应用户要求重新执行 Windows Release 构建，0 警告、0 错误。旧托盘实例正常退出后，从工作区启动新版 `PhotoMotion.exe --configure`。确认设置窗口保持打开，Windows UI Automation 找到「视频壁纸」「循环单个视频…」「循环视频目录…」。本次启动检查未选择视频来源。

## 2026-12-01 · 配置总览与显示器排列

- 配置窗口改为单页总览。多屏时复用 Windows 枚举的桌面坐标绘制排列图，保留横竖比例、相对偏移和间距。点击屏幕切换下方设置，显示拓扑变化优先按稳定标识保留选择。单屏时隐藏排列和切换区域。
- 下方左栏为当前显示器的播放、画面和来源绑定，右栏为图片目录和全局播放。窄窗口下可以纵向滚动，「修改间隔」会直接定位到原有的间隔设置。顶部播放按钮固定为横排。沿用原生 WinForms 控件。
- Windows `dotnet build -c Release` 通过，0 警告、0 错误。`MotionChecks` 和 `ImageChecks` 均通过，新增排列投影的负坐标、屏幕间距、横竖比例及空区域检查。临时 WinForms 预览验证了多屏选择、单屏和无屏状态、模拟排列变化后保留选择、逐屏编辑、小窗口滚动与顶部按钮，并生成 `artifacts/settings-overview/` 下的两张截图。真实显示器热插拔和混合 DPI 仍待现场验收。
- 应用户要求重新执行 Windows Release 构建，0 警告、0 错误。退出托盘中的已安装实例后，从工作区启动本次构建的 `PhotoMotion.exe --configure`，确认设置窗口已打开。
- 修正最大化时配置总览仍使用固定高度的问题。宽窗保留两栏，窄窗改为单栏，列表与排列图随可用空间调整，仅在内容放不下时启用纵向滚动。Windows 预览在 2560 × 1417 客户区确认总览填满可用高度，并通过还原、窄窗、选中屏幕保留和单屏最大化检查。`dotnet build -c Release` 通过，0 警告、0 错误。`MotionChecks` 通过。`ImageChecks` 首次因旧进程占用默认输出文件失败，旧进程退出后重跑通过。已启动修正版本并确认实际设置窗口最大化。
- 排列图加入实时壁纸预览。各屏直接复用桌面播放器已解码的帧和绘制函数，按当前屏幕显示裁剪、运镜和转场。多屏预览可点击切换，单屏只显示画面。设置窗隐藏或最小化时停止请求预览重绘。
- 实时预览的 Windows Release 构建通过，0 警告、0 错误，`MotionChecks` 和 `ImageChecks` 均通过。临时 WinForms 测试验证逐屏图片、绘制像素、转场、暂停时手动换图、隐藏与停用状态、单屏和点击切换。示例截图位于 `artifacts/settings-live-preview/`。新版已在 Windows 打开并最大化。

## 2026-12-01 · v1.2.0 发布整理

- 以 `v1.1.0` 的源码提交 `acab271` 为父提交，将之后的主线改动及本地安装包减重合并为一个发布提交。下文保留原开发过程和测试记录，其中的旧提交号用于追溯当时的工作。

## 2026-12-01 · Windows 安装包减重

- 自包含发布的暂存目录移除 SkiaSharp 随原生 DLL 提供的 `libSkiaSharp.pdb`。NSIS 同时过滤该文件，覆盖使用已有 ZIP 重新打包的路径。继续分发 WebP 解码 DLL、第三方许可和 PhotoMotion 自身的调试符号。
- 使用 Windows .NET SDK 10.0.404 与 NSIS 3.13 执行 `Build-WindowsSetup.ps1 -Runtime win-x64`，将本地安装包写入 `artifacts/slim-v1.1.4/`。体积为 54,982,530 字节（52.44 MiB），比已发布的 79,432,180 字节（75.75 MiB）少 30.8%。
- 7-Zip 完整性检查和 SHA-256 核对通过，包内确认保留解码 DLL 和许可，已排除原生符号。Windows ImageChecks 与 MotionChecks 均通过。本轮对减重产物做了构建和检查，尚未执行安装向导，产物保存在本地。

## 2026-12-01 · v1.1.4 自动发布修复

- 标签推送触发的 [首次运行](https://github.com/nyamuch1/PhotoMotion/actions/runs/46467838030) 收到 HTTP 200，但 NSIS 下载只有 143,216 字节，SHA-256 与官方 3.13 安装器不符。流程按预期停止。
- 本地直连 SourceForge 主镜像通过校验，但 [Windows runner 的第二次运行](https://github.com/nyamuch1/PhotoMotion/actions/runs/46468899287) 从三个直连镜像取回的文件仍约 143 KB，均未通过校验。
- 构建改用 [Tauri 在 GitHub 托管的 NSIS 3.13 ZIP](https://github.com/tauri-apps/binary-releases/releases/tag/nsis-3.13)。已下载 [NSIS 官方 ZIP](https://sourceforge.net/projects/nsis/files/NSIS%203/3.13/)，确认两者逐字节一致，并固定 SHA-256。校验通过后解压，显式向构建脚本传入便携版编译器。
- 手动运行时可在默认分支填写已有标签，构建该标签的源码并补发，发布前再次核对标签提交。留空仍只构建及验证。已通过本地 YAML、PowerShell 解析和五种发布引用场景检查。
- [第三次 Windows 运行](https://github.com/nyamuch1/PhotoMotion/actions/runs/46469557251) 已通过 NSIS 下载、构建、播放、注册表及安装卸载检查。旧标签的打包脚本未记录 Git 来源，发布校验阻止了上传。现在由工作流在打包前后独立校验干净的源码提交，仅在记录缺失时补入已验证的值，之后仍校验标签和安装包摘要。
- 使用 `gh workflow run windows-release.yml --ref main -f release_tag=v1.1.4` 补发。[当时的 Windows 运行](https://github.com/nyamuch1/PhotoMotion/actions/runs/46470341134) 的下载校验、安装包构建、MotionChecks、ImageChecks、注册表、静默安装卸载及发布步骤全部通过，构建来自 `3d33ffa`。

## 2026-11-29 · v1.1.0 GitHub 发布

- 将此前本地开发版本的改动合并到正式版 v1.1.0，涵盖 Windows 原生设置页、逐屏运镜、静态布局、横竖屏虚化背景和可配置的换图间隔。发布说明见 [RELEASE_NOTES.md](RELEASE_NOTES.md)。
- 使用 `gh` 凭据将发布提交 `acab2719c5074bb56d6efb79b780f828be1ba13e` 快进推送到 `main`，同时推送 `v1.1.0` 标签。仓库简介已更新为「Windows 本地照片动态壁纸，支持多屏独立播放、单屏运镜、横竖屏虚化背景和自定义换图间隔。」现有 Topics 已核对。
- Windows 发布工作流在校验下载的 NSIS 安装器时失败。改用本机 .NET SDK 10.0.404 和 NSIS 3.13，以标签源码运行 `Build-WindowsSetup.ps1 -Runtime win-x64`，成功生成安装包。NSIS 报告版权字段与暂存文件名提示。[工作流记录](https://github.com/nyamuch1/PhotoMotion/actions/runs/46264932719)
- 基于同一标签运行 `dotnet run --project tests/PhotoMotion.MotionChecks/PhotoMotion.MotionChecks.csproj -c Release`。20,020 组裁剪与 3,535 组转场样本通过，其他画质、启动参数、显示器选择、时钟、配置和来源扫描检查也通过。未运行安装向导或 Windows 桌面手工验收。
- 分步使用 `gh` 创建草稿、上传两个附件并发布。已核对 GitHub 附件摘要与本地文件一致。此次构建产物的本地副本在 `artifacts/release-v1.1.0/`。[v1.1.0 Release](https://github.com/nyamuch1/PhotoMotion/releases/tag/v1.1.0)
- 下次使用自动发布前需排查 NSIS 下载校验失败。

## 2026-11-29 · v1.1.3 Windows 原生设置布局

- 「显示器」页左侧使用原生列表，整行点选，按列展示编号、分辨率与状态。右侧用原生分组呈现播放、画面和图片来源。列表刷新时按显示器标识恢复选择。
- 「图片目录」和「播放」各使用完整页宽。全局播放设置集中显示同步模式、换图范围、间隔、随机播放和启动选项。顶部保留播放控制，沿用现有即时生效和目录批量确认流程。
- 通过 C# 词法、布局与事件接线、项目 XML、文档链接以及相对首版的 `git diff --check`。尝试运行应用构建与 MotionChecks 时，WSL 中缺少 Linux `dotnet`。Windows `dotnet.exe --list-sdks` 因 WSL 互操作套接字被拒未启动，当前环境也缺少 PowerShell。
- 下一步为在 Windows 构建 `PhotoMotion-Wallpaper-1.1.3-win-x64-Setup.exe`。原生列表的键盘操作、视觉效果和高 DPI 表现仍待实机验证。

## 2026-11-29 · v1.1.2 设置窗口重排

- 左侧常驻显示器列表，展示编号、分辨率与启用状态。用鼠标直接点选，也可以用键盘在列表中切换。刷新显示器列表时按标识保留当前屏幕。
- 右侧分为「此屏」「图片目录」「播放」。顶部保留照片状态和播放控制。首次无图片目录时直接打开目录页。
- 屏幕启停、运镜和静态布局修改后生效。单屏目录绑定支持批量勾选后应用，与启停操作独立提交。「修改间隔」直达播放页，按当前模式选中默认项或此屏的分辨率。
- 设置继续采用 WinForms 和系统颜色，配置结构延续 v4。
- 通过 C# 词法、项目 XML、界面事件接线、文档链接和相对首版的 `git diff --check`。尝试运行 `dotnet build src/PhotoMotion.P0/PhotoMotion.P0.csproj -c Release -p:EnableWindowsTargeting=true` 与 `dotnet run --project tests/PhotoMotion.MotionChecks -c Release`，WSL 中缺少 Linux .NET。尝试运行 `dotnet.exe --list-sdks` 时，WSL 互操作套接字被拒。当前环境缺少 PowerShell，未能打包。
- 下一步为在 Windows 构建 `PhotoMotion-Wallpaper-1.1.2-win-x64-Setup.exe`。新窗口的实机显示、键盘操作及缩放表现尚未验证。

## 2026-11-29 · v1.1.1 单屏运镜与静态布局

- 设置窗口选中显示器后，可取消「启用运镜」，选择自动、居中、适应、铺满或拉伸，再点「应用显示效果」。居中保持小图原尺寸，适应等比显示全图，铺满等比裁剪，拉伸填满视口。居中及适应留出的区域使用同图模糊填充。
- 每屏按显示器标识保存设置，同分辨率也能分别配置。同步和独立模式均可用。关闭运镜时仍使用原有换图间隔和转场。按分辨率与布局复用有界的预加载缓存，重解码保留当前照片及播放时钟。
- 配置版本升至 v4，读取 v1–v3。旧设置默认启用运镜并沿用自动布局。补充回归检查覆盖居中、等比适应、同分辨率不同布局和 v3 间隔迁移。
- C# 词法、项目 XML、文档链接、相对首版的 `git diff --check` 以及 1,004 组独立几何模型检查通过。运行 `dotnet build src/PhotoMotion.P0/PhotoMotion.P0.csproj -c Release -p:EnableWindowsTargeting=true` 与 `dotnet run --project tests/PhotoMotion.MotionChecks -c Release` 时，WSL 无 Linux .NET。尝试 `dotnet.exe --list-sdks` 时 WSL 互操作套接字被拒。PowerShell 打包脚本也未能在本环境运行。
- 下一步为使用现有 Windows 打包脚本生成 `PhotoMotion-Wallpaper-1.1.1-win-x64-Setup.exe`。此次 Windows 构建、实机显示和设置回归检查尚未运行。

## 2026-11-29 · v1.1.0 横竖屏适配与换图间隔

- 解码后按 EXIF 校正图像方向。横图遇竖屏或竖图遇横屏时，在解码线程生成铺满屏幕的模糊底图，并按比例叠加居中的完整原图。合成帧继续使用现有转场；其他画面沿用覆盖裁剪和 Ken Burns。设置窗口显示当前照片的尺寸和方向。
- 换图间隔支持 1 秒至 24 小时，可切换秒和分钟并保存显示单位。默认 4 秒；同步使用一个默认间隔；独立模式按显示器物理宽高取专属设置。相同宽高的显示器共享专属值，无专属设置时使用默认值。配置升至 v3，读取 v1 和 v2 时保留已有的全局间隔、目录和显示器设置。
- 应用文件和详细信息页进程名更新为 `PhotoMotion.exe`，产品与文件标题为 `PhotoMotion Wallpaper`。安装升级会识别旧安装、更新开始菜单快捷方式，并迁移指向旧版安装路径的开机启动项。旧 ZIP 包仍可用于生成对应旧版安装向导。
- 静态检查通过，包括 C# 词法、项目 XML、安装器文件名引用、文档链接和相对 v1.0.0 的 `git diff --check`。Python 独立模型通过全部 86,400 个秒值的单位往返检查和 502 组居中及覆盖几何检查。
- `dotnet build src/PhotoMotion.P0/PhotoMotion.P0.csproj -c Release -p:EnableWindowsTargeting=true` 与 `dotnet run --project tests/PhotoMotion.MotionChecks -c Release` 均因 WSL 没有 Linux `dotnet` 退出 127。Windows `dotnet.exe --list-sdks` 因 WSL 互操作套接字被拒未启动。打包也因本环境缺少 PowerShell 未执行。新增回归检查、实际混屏显示、任务管理器名称和安装升级尚未在 Windows 验证。
- 下一步为在 Windows 构建 `PhotoMotion-Wallpaper-1.1.0-win-x64-Setup.exe`。沿用此前暂缓手工复测的决定。

## 2026-11-29 · v1.0.0 首版整理

- 保留随机且相邻不重复的换图策略，增加侧滑盖入、中心展开、椭圆展开、缩放淡入，总计七种 0.6 秒转场。同步模式共享切换进度，每屏继续覆盖裁剪。
- 原创矢量图标导出为 16 至 256 像素的七种 ICO 尺寸，应用 EXE、设置窗口、托盘和 NSIS 安装向导共用该图标。
- 更新 README、产品规格和首版说明，项目源码及图标采用 MIT。安装包构建会把项目许可证加入应用目录。发布源码排除了构建目录、二进制安装包、个人配置及本地工具目录。
- 已确认 [nyamuch1/PhotoMotion](https://github.com/nyamuch1/PhotoMotion) 是公开空仓库。GitHub 连接尝试写入 README 时返回 403，并且未列出可用安装。当前环境不能通过 GitHub CLI 建立网络连接。远端源码、简介、Topics 和 Release 均尚未写入。
- 下一步为推送归档中的 `main` 和 `v1.0.0`。随源码提供的 [Windows 发布工作流](../.github/workflows/windows-release.yml) 会在推送版本标签后尝试构建 Windows x64 Setup.exe 和 SHA-256 校验文件并发布。远端工作流尚未运行。

### GitHub 仓库资料

- **Description**：Windows 本地照片动态壁纸，支持多目录、Ken Burns 运镜和多屏同步或独立播放。
- **Topics**：`windows`、`wallpaper`、`live-wallpaper`、`desktop-wallpaper`、`photo-slideshow`、`dotnet`、`csharp`、`winforms`、`multi-monitor`、`ken-burns`。
- **License**：`MIT`，仓库根目录 [LICENSE](../LICENSE)。

### 推送首版

如果当前 GitHub 连接仍无法写入，从项目根目录在 Windows PowerShell 用有仓库写入权限的账号推送已准备好的归档。命令在用户目录新建一个源码检出，已有目录请选择另一个名称。

```powershell
$git = Join-Path $env:ProgramFiles 'Git\cmd\git.exe'
$bundle = Join-Path (Get-Location).ProviderPath 'artifacts\PhotoMotion-v1.0.0.bundle'
$checkout = Join-Path $env:USERPROFILE 'PhotoMotion-release'
& $git clone --branch main --origin bundle $bundle $checkout
& $git -C $checkout remote add origin 'https://github.com/nyamuch1/PhotoMotion.git'
& $git -C $checkout push --atomic origin main refs/tags/v1.0.0
```

推送后可用 GitHub 仓库首页 **About** 的齿轮录入简介和 Topics，或用已登录的 GitHub CLI 执行下列命令。[GitHub Topics 帮助](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/classifying-your-repository-with-topics)

```powershell
gh repo edit nyamuch1/PhotoMotion --description 'Windows 本地照片动态壁纸，支持多目录、Ken Burns 运镜和多屏同步或独立播放。' --add-topic 'windows,wallpaper,live-wallpaper,desktop-wallpaper,photo-slideshow,dotnet,csharp,winforms,multi-monitor,ken-burns'
```

### 首版检查

| 命令或检查 | 实际结果 |
|---|---|
| `dotnet build src/PhotoMotion.P0/PhotoMotion.P0.csproj -c Release` | 当前 WSL 无 `dotnet`，退出码 127。 |
| `pwsh -NoProfile -File scripts/Build-WindowsSetup.ps1` | 当前 WSL 无 `pwsh`，退出码 127。没有生成 v1.0.0 安装包。 |
| Windows `dotnet.exe --list-sdks` | WSL 互操作返回 `UtilBindVsockAnyPort: socket failed 1`，Windows 进程未启动。 |
| Python XML/YAML 解析、ICO 结构、C# 词法与定界符、README 和规格本地链接 | 静态检查通过。ICO 有七个 32 位图标尺寸。 |
| `git diff --cached --check`、`git bundle verify`、`git fsck --full`，以及向本地空仓库原子推送 | 检查通过。归档包含完整提交、`main` 和 `v1.0.0`。 |
| Windows 手工验收 | 按用户决定跳过本次复测，旧版本测试结果见下文。 |

## 2026-11-29 · P0 实施计划与结果

1. 检查项目目录、可用工具链和 Windows 互操作，核验候选项目的宿主实现及许可。
2. 独立实现一个桌面宿主探针。每屏绘制一个带编号和尺寸的测试图案，通过实际 Explorer 窗口层级决定挂载位置。
3. 检查构建、窗口清理和恢复路径。在交互式 Windows 会话验收输入、双屏、Explorer 重启、热插拔和退出。

### 环境与开源核验

- 工作目录初始只有规范、说明文档及占位文件。`git status --short --branch` 返回 `not a git repository`，可见的 `.git` 为空。
- 当前是 Ubuntu 26.04 x86-64、WSL2 内核 `6.18.33.2-microsoft-standard-WSL2`。Windows 挂载盘可读。目录中可见 .NET 及 Windows Desktop **运行时** 8.0.30、VS 2022 Build Tools 内的 MSBuild.exe 和 Edge WebView2 版本目录（含 158.0.4370.45）。常规安装位置未找到 .NET SDK、Windows Desktop 引用包或 Windows SDK 头文件。Windows 版本、交互式会话状态和 WebView2 实际可用性未核实。
- **WebDesk**（`NAME0x0/WebDesk`）发布页给出 `v2.1.1`、提交缩写 `6175caf`，并记录 WebView2 包版本 `1.0.4078.44`。在可访问的 `main` 分支读取了 `src/DesktopHost.cs` 和 MIT 许可证。宿主按 Progman 的扩展样式区分传统 WorkerW 与新版桌面层级，向 Progman 请求桌面层后查找图标视图和 WorkerW。项目 README 记录 .NET 8、WinForms、WebView2 和 NAudio。固定标签的宿主源文件及项目文件未能读取，NAudio 版本和依赖许可未审计，本地构建未验证。若将来复制 MIT 代码，需要保留版权及许可声明。[宿主源码](https://raw.githubusercontent.com/NAME0x0/WebDesk/main/src/DesktopHost.cs) · [许可证](https://raw.githubusercontent.com/NAME0x0/WebDesk/main/LICENSE) · [发布记录](https://github.com/NAME0x0/WebDesk/releases/tag/v2.1.1) · [项目说明](https://github.com/NAME0x0/WebDesk)
- **Lively Wallpaper**（`lively-community/lively`）固定到 `v2.2.1.0`、`6860a4093fc50058c4815908658a4391c4449935`。该版本的 `WinDesktopCore.cs` 包含桌面层探测、桌面窗口销毁监听和任务栏重建处理。`Lively.csproj` 以 .NET 9 Windows 为目标，列有 WinEventHook、NLog、Magick.NET、GrpcDotNetNamedPipes 等，并引用其他项目。本地构建和全部组件许可未验证。GPL-3.0 对分发覆盖作品有许可及对应源代码义务，本次只将其作为宿主研究资料。[固定提交](https://github.com/lively-community/lively/commit/6860a4093fc50058c4815908658a4391c4449935) · [宿主源码](https://raw.githubusercontent.com/lively-community/lively/v2.2.1.0/src/Lively/Lively/Core/WinDesktopCore.cs) · [项目文件](https://raw.githubusercontent.com/lively-community/lively/v2.2.1.0/src/Lively/Lively/Lively.csproj) · [许可证](https://raw.githubusercontent.com/lively-community/lively/v2.2.1.0/LICENSE)
- 原型只使用 .NET Desktop 框架与系统 API。两项候选均作为研究资料，未引入其代码、资产或包。WSL 直接访问 GitHub 的 `curl` 在创建套接字时被拒，使用可用的网页读取查验公开源码、许可证和发布资料。

### 文件与行为

- [PhotoMotion.P0.csproj](../src/PhotoMotion.P0/PhotoMotion.P0.csproj) 定义一个可从终端启动和停止的 .NET 10 Windows 项目。项目没有第三方包引用。
- [DesktopLayer.cs](../src/PhotoMotion.P0/DesktopLayer.cs) 校验 Explorer 进程及 Z 序。传统布局选择位于图标窗口之后的 WorkerW。新版布局在 Progman 内将原型自己的分层子窗口排在图标窗口与系统 WorkerW 之间，再显示。无法识别布局时等待。需要请求 WorkerW 时，每次发送最多等待 250 毫秒，失败后限频重试。
- [ProbeSurface.cs](../src/PhotoMotion.P0/ProbeSurface.cs) 创建禁止激活及输入的子窗口，绘制编号、尺寸、坐标和边界。使用图标层级、父窗口归属和窗口矩形检查作为显示前置条件。每个窗口和绘图对象由创建它的线程清理。
- [Program.cs](../src/PhotoMotion.P0/Program.cs) 每秒检查宿主、子窗口和显示区域，变化时释放后重建，记录模式、Explorer PID、父窗口句柄及屏幕矩形。Ctrl+C 在消息循环线程触发清理。
- [Native.cs](../src/PhotoMotion.P0/Native.cs) 封装 Win32 互操作、屏幕枚举、坐标转换和有界 Z 序检查。[.gitignore](../.gitignore) 排除 `bin/` 和 `obj/`。[README.md](../README.md) 提供原型和验收说明入口。

### 构建和验证记录

| 命令或检查 | 实际结果 |
|---|---|
| `dotnet build src/PhotoMotion.P0/PhotoMotion.P0.csproj -c Release -p:EnableWindowsTargeting=true` | WSL 内 `dotnet: command not found`（127）。 |
| Windows `dotnet.exe --info`、`--list-sdks`、`build src/PhotoMotion.P0/PhotoMotion.P0.csproj -c Release`，以及 `MSBuild.exe -version`、`cmd.exe /c ver` | WSL 互操作报 `UtilBindVsockAnyPort: socket failed 1`，Windows 程序未启动。 |
| Python 3 XML 解析、Pygments C# 基础词法与定界符检查、`ctypes` 布局模型、文档本地链接检查 | 项目 XML、4 个 C# 文件和文档本地链接通过所列静态检查。PAINTSTRUCT 模型在 x86 和 x64 上得到 64 和 72 字节，保留字段偏移分别为 32 和 36。实际 P/Invoke 封送和 Windows 运行待验证。 |
| Win32 API 文档核对 | 核对了子窗口、分层窗口、`MapWindowPoints` 的零返回值与错误码以及 `SendMessageTimeoutW` 的超时行为。实际 Explorer 层级与合成仍需实机确认。[窗口特性](https://learn.microsoft.com/en-us/windows/win32/winmsg/window-features) · [坐标转换](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-mapwindowpoints) · [消息超时](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendmessagetimeoutw) |
| Windows GUI 和系统操作 | 已验证当前双屏的显示、基础交互、正常退出及 Explorer 重启后的画面恢复。混合 DPI 和热插拔恢复待验收。 |

### Windows 手工验收

在登录到普通 Explorer 桌面的 Windows 11 上使用同一用户的 PowerShell。从项目根运行以下命令，确认 `dotnet --list-sdks` 有 .NET 10 SDK，并在构建成功后启动 exe。启动原型会替换可见的桌面背景画面，请在同意进行测试后执行。

```powershell
dotnet --list-sdks
dotnet build .\src\PhotoMotion.P0\PhotoMotion.P0.csproj -c Release
.\src\PhotoMotion.P0\bin\Release\net10.0-windows\PhotoMotion.P0.exe
```

记录 `winver` 的系统版本和构建号、显卡、HDR、各屏分辨率及缩放比例、排列及主屏、桌面背景模式，以及原型控制台输出。按下面各项记录通过或失败和恢复用时。

| 场景 | 操作和预期 | 结果 |
|---|---|---|
| 桌面层级与交互 | 看到 `event=attached` 后最小化终端。确认测试图案在图标后方，图标可选中、拖动、打开，桌面空白处右键菜单正常。任务栏、开始菜单、任务切换及 Win+D 正常。 | 用户确认当前画面和交互检查无问题，明确反馈桌面应用交互及右键菜单正常 |
| 双屏及坐标 | 使用扩展模式并覆盖非主屏负坐标的排列。两屏均应显示对应图案，四边覆盖完整，编号及屏幕矩形与日志对应。不同分辨率和缩放比例下重复验证。 | 当前双屏画面及坐标通过，混合 DPI 待确认 |
| Explorer 重启 | **先取得用户许可。** 记录旧 PID，通过任务管理器重启 Windows 资源管理器。预期桌面重建后出现新 PID 的 `event=attached`，旧原型窗口清除，测试图案与交互恢复。 | 用户确认重启后显示正常。重启后的交互、新 PID 日志和恢复用时未记录 |
| 热插拔及显示变更 | **先取得用户许可。** 拔出并重接副屏，然后分别更改分辨率、缩放和排列。预期日志对应新布局，移除屏幕的测试窗口消失，新屏覆盖正确。 | 热插拔因现场不便暂缓，显示设置变更待测 |
| 退出及重复启动 | 在原终端按 Ctrl+C，确认 `event=stopped`、进程结束、原背景恢复、桌面交互正常。重复启动和退出，确认没有残留窗口。 | 本次退出通过，重复启动及退出待测 |

WorkerW 属于 Explorer 私有实现，Windows 构建、HDR、主题和桌面背景状态都可能影响合成。直接创建跨进程子窗口仍需要实测 DPI 行为。预检通过只代表窗口层级和坐标符合探针条件，实机画面和输入决定 P0 验收结果。

### P0 构建复查

- 重试 WSL 交叉构建时仍没有 `dotnet`。Windows `dotnet.exe --list-sdks`、`cmd.exe /c ver` 和 `MSBuild.exe -version` 仍因 WSL 套接字限制未能启动。对微软 SDK 发布元数据执行 `curl -fsSI` 也在创建套接字时被拒，当前会话无法下载 SDK 补齐构建环境。
- `wslpath -w "$PWD"` 返回 `\\wsl.localhost\Ubuntu\root\PhotoMotion Wallpaper`。可以在 Windows PowerShell 中尝试用 `Set-Location -LiteralPath` 打开该路径，然后执行上面的验收命令。若 Windows 侧尚无 .NET 10 SDK，需先安装 Windows 版 SDK。[微软 .NET 10 SDK 下载页](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- 本次只补充构建复查结果和 Windows 入口。仍待取得 Windows 构建与桌面交互测试结果，然后经许可验证 Explorer 重启、双屏热插拔及清理。

### Windows PowerShell 构建实测

- 用户已通过 `Set-Location -LiteralPath` 进入项目的 WSL 共享目录。Windows 上 `dotnet --list-sdks` 输出为空，`dotnet build .\src\PhotoMotion.P0\PhotoMotion.P0.csproj -c Release` 返回 `No .NET SDKs were found`，未进入编译阶段。
- 下一步是在 Windows PowerShell 安装 SDK（`winget install --id Microsoft.DotNet.SDK.10 --exact`），重新打开终端，确认 `dotnet --list-sdks` 列出 `10.0.x` 后重试构建。[微软 Windows SDK 安装说明](https://learn.microsoft.com/en-us/dotnet/core/install/windows#install-with-windows-package-manager-winget)
- 安装后，用户在 Windows PowerShell 运行 `dotnet --list-sdks`，确认 SDK `10.0.404`。再次执行 `dotnet build .\src\PhotoMotion.P0\PhotoMotion.P0.csproj -c Release`，还原和编译成功，报告总耗时 1.9 秒。
- 在共享目录 `src/PhotoMotion.P0/bin/Release/net10.0-windows/` 确认 `PhotoMotion.P0.dll`、`PhotoMotion.P0.exe` 和运行时配置已生成。`file` 将 `.exe` 识别为 x86-64 Windows 控制台程序。当前 WSL 会话仍无法启动 Windows 命令。桌面启动、交互和退出尚无实测结果。

### 首次 Windows 桌面启动及修订

- 16:49 实测运行原型后输出 `event=waiting reason="创建窗口句柄时出错。" win32=0`。异常来自 WinForms 的 `NativeWindow.CreateHandle`。错误码为 0，现有日志无法单独判定原因。
- 检查首版 exe 的嵌入清单，仅有 `asInvoker`，缺少分层子窗口需要的 Windows 兼容性声明。新增 [app.manifest](../src/PhotoMotion.P0/app.manifest) 并绑定到项目，声明 Windows 8 和 Windows 10/11 兼容性。[Windows 分层窗口说明](https://learn.microsoft.com/en-us/windows/win32/winmsg/using-windows#using-layered-windows)
- `NativeWindow` 在构造时捕获 DPI 上下文。修订版在窗口构造及挂载期间使用 Explorer 父窗口的 DPI 上下文，转换物理显示区域并恢复原上下文，再校验窗口的屏幕矩形和 Z 序。创建失败时记录宿主模式、父句柄、DPI 上下文、显示器编号及创建矩形。[WinForms 源码](https://github.com/dotnet/winforms/blob/v10.0.0/src/System.Windows.Forms/System/Windows/Forms/NativeWindow.cs) · [跨进程 DPI 说明](https://learn.microsoft.com/en-us/windows/win32/hidpi/high-dpi-desktop-application-development-on-windows#forced-reset-of-process-wide-dpi-awareness)
- 修订版的项目及清单 XML、4 个 C# 文件的基础词法和定界符检查通过。重试 WSL `dotnet build` 仍找不到 `dotnet`，Windows `dotnet.exe build` 仍因 WSL 套接字限制未启动。需要在 Windows PowerShell 停止旧进程、重新构建并启动修订版。首次失败是否解决及桌面交互均待 Windows 复测。

### 修订版 Windows 双屏挂载复测

- 用户在 Windows PowerShell 执行 `dotnet build .\src\PhotoMotion.P0\PhotoMotion.P0.csproj -c Release`，还原及编译成功，总耗时 0.9 秒。检查共享目录中的 `.exe`，已嵌入新版兼容性清单。
- 16:52 实机启动输出 `event=attached mode=Raised explorer_pid=9700 parent=0x101A4 monitors=2 bounds=[-1080,-1,1080,1920] [0,0,2560,1440]`。这次创建子窗口、Z 序和矩形检查均通过，覆盖一个负坐标的竖屏区域及一个横屏区域。
- 用户确认当前两屏画面、桌面交互及退出检查无问题，明确反馈桌面应用交互和右键菜单正常。退出日志为 `2026-11-29T16:55:12.6490248+08:00 event=stopped surfaces=0`。
- 用户随后确认 Explorer 重启后画面正常显示。重启后的交互、新 PID 日志和恢复用时未提供。热插拔因现场不便暂缓，显示设置变更及重复退出待测。系统构建号、硬件和缩放比例待补录。

## 2026-11-29 · P1 照片运镜原型

- 用户明确要求直接进入 P1。保留 P0 的未验收项，并复用已经实测的 Explorer 窗口宿主。无参数启动仍显示 P0 测试图案。传入照片路径启用 P1。
- [Motion.cs](../src/PhotoMotion.P0/Motion.cs) 按视口宽高比做 cover 裁剪，缩放范围为 1.05–1.15，平移上限为视口尺寸的 5%，并约束在图像可用裁剪范围内。使用平滑插值。[PhotoPlayback.cs](../src/PhotoMotion.P0/PhotoPlayback.cs) 用单调时钟让两屏共享图片、切换时刻和运镜进度。默认每 4 秒开始一次切换，`--duration 3` 改为每 3 秒。0.6 秒过渡计入周期，期间两层继续运镜。下一张未就绪时延长当前画面。
- [PhotoLoader.cs](../src/PhotoMotion.P0/PhotoLoader.cs) 使用单个后台任务读入 JPG/JPEG、PNG、BMP，应用 EXIF 方向，限制源文件及像素数，并按当前屏幕尺寸和缩放余量生成有界位图。原文件仅以只读方式打开。坏图或不支持的图片以序号记入 `event=photo_skipped`。全部输入无效时退出。只有当前图片可用时，保留它的最后一帧。
- 在已有 [ProbeSurface.cs](../src/PhotoMotion.P0/ProbeSurface.cs) 的桌面窗口上使用 GDI+ 双缓冲，定时器以约 30 FPS 为目标。后台同一时间只加载一张，完成后由 UI 线程接管；播放保留当前和下一张位图，每屏一个绘制缓冲。退出时取消待处理任务并释放位图和窗口。实际帧率与稳定性待实测。WebP、独立多屏播放和最终渲染器属于后续验证项。
- 新增 [裁剪检查](../tests/PhotoMotion.MotionChecks/Program.cs)，直接调用生产代码，覆盖极端宽高比、负/超范围进度、20,020 个采样点及淡入淡出缓动端点。项目和清单 XML、C# 基础词法与定界符检查通过，Python 独立几何模型完成相同规模采样。Windows .NET 10 引用 XML 确认所用 `DrawImage` 和 `BufferedGraphics` 重载存在。以上静态结果不代替 C# 执行。
- 尝试 `dotnet run --project tests/PhotoMotion.MotionChecks -c Release`，WSL 中无 `dotnet`。通过 Windows `dotnet.exe` 重试检查和 Release 构建，仍因 `UtilBindVsockAnyPort: socket failed 1` 未能启动。P1 的 C# 检查、构建、桌面画面与退出释放均待 Windows 验收。

### Windows P1 验收

在项目根目录的 Windows PowerShell 运行。将示例路径换成两张真实照片，建议选择横图及竖图各一张。

```powershell
dotnet run --project .\tests\PhotoMotion.MotionChecks -c Release
dotnet build .\src\PhotoMotion.P0\PhotoMotion.P0.csproj -c Release
if ($LASTEXITCODE -eq 0) {
    .\src\PhotoMotion.P0\bin\Release\net10.0-windows\PhotoMotion.P0.exe 'D:\照片\横图.jpg' 'D:\照片\竖图.png'
}
```

1. 观察双屏是否同时开始换图，各自裁剪铺满。对照 `event=transition` 的 `kind` 字段验证三种转场，确认推移时拼接处没有露出底色，擦入和淡入淡出时没有空白闪烁。默认相邻两次过渡的开始时间约相隔 4 秒。
2. 按 Ctrl+C 退出后，用同样的两条路径在前面加 `--duration 3` 再启动，检查过渡开始时间约相隔 3 秒。再把一个不存在或损坏的路径插在两张有效照片之间，确认有 `event=photo_skipped` 且仍能转场。只保留一条有效路径并重复时，确认没有空白画面。
3. 运行期间确认桌面右键、图标和任务栏正常。按 Ctrl+C 后确认 `event=stopped surfaces=0`、原壁纸恢复。记录系统构建号、分辨率、缩放比例及实际现象。

### P1 首轮播放反馈与运镜修订

- 用户反馈两屏同时换图、铺满和过渡正常，运镜的随机变化不易辨认。共享目录中已确认首版 P1 应用和裁剪检查的构建产物。未收到裁剪检查输出或实机周期、坏图及退出日志。
- 首版分别随机选取平移起点和终点，两个端点可能很近。修订版从横向、纵向和两种斜向中随机选轴，排除上一张使用的轴，再随机选平移方向及放大或缩小。平移跨越中心，走完裁剪允许的行程。保留 1.05–1.15 缩放范围、平移上限、传入顺序和 0.6 秒交叉淡入淡出。`event=photo` 增加 `zoom` 和 `pan_axis` 便于观察。
- 裁剪检查增加固定随机种子下的运镜变化测试。C# 基础词法检查和独立的平移轴选择模型通过。复试应用编译和检查执行时，WSL 仍没有 Linux `dotnet`，Windows 互操作仍报套接字错误。修订版待 Windows 构建及视觉复测。

### P1 多种转场与运镜幅度调整

- 按用户要求加入横向擦入和纵向推移。每次从交叉淡入淡出、擦入、推移三种效果中随机选择，相邻两次类型不同。两屏共享所选效果和时间，仍使用各自的裁剪。保留照片顺序、0.6 秒转场以及 4 秒默认和 3 秒可选的播放周期。
- 将 cover 缩放范围从 1.05–1.15 收至 1.04–1.10，平移偏移距中心的上限从 5% 收至 3%。仍保留放大或缩小及平移方向的随机变化。[项目规格](PROJECT_SPEC.md) 已同步。
- [Transition.cs](../src/PhotoMotion.P0/Transition.cs) 提供渲染布局。擦入以裁剪区域揭示新图，推移让两层共用一个整数像素边界。`PhotoPlayback` 记录 `event=transition kind=CrossFade|Wipe|Push`。
- 扩展 C# 检查覆盖 1,515 个转场采样点与随机类型不重复。C# 基础词法、检查项目引用和独立几何模型通过。重试 `dotnet run --project tests/PhotoMotion.MotionChecks -c Release` 与 Windows `dotnet.exe build`，当前 WSL 会话仍缺少 Linux SDK，Windows 互操作仍报套接字错误。新版编译、C# 检查执行及三种转场实机效果待验证。

## 2026-11-29 · P2 多目录来源原型

- 每次添加一个独立根目录，默认递归。`list` 显示来源 ID、启停状态、图片数量和扫描状态。`add`、`enable`、`disable`、`remove`、`rescan` 在播放期间生效。命令只修改进程内来源，原图只读，持久配置与控制窗口按 P4 实施。
- [SourceScanner.cs](../src/PhotoMotion.P0/SourceScanner.cs) 规范化路径，跳过重解析点及不可读的子目录。按扩展名枚举 JPG/JPEG、PNG、BMP，重复目录会被识别，重叠来源中的同一规范化文件路径在混合队列中保留一次。每次发布队列快照时打乱，随后循环播放该顺序。已有显式照片参数仍使用传入顺序。
- [SourceCatalog.cs](../src/PhotoMotion.P0/SourceCatalog.cs) 后台串行扫描，文件系统通知采用约 350 毫秒去抖。无法监听或暂不可访问时约每 5 秒重试，正常监听时每 60 秒复查。禁用、移除来源会取消对应扫描并屏蔽失效结果，其他目录继续可用。
- [PhotoPlayback.cs](../src/PhotoMotion.P0/PhotoPlayback.cs) 接受只读队列快照，队列替换取消过期预加载并丢弃未开始过渡的旧候选。已经显示的图片或开始的转场继续显示；全部来源不可用时保留最后一帧，启动时无可用图片则保留原壁纸并等待来源。
- [SourceChecks.cs](../tests/PhotoMotion.MotionChecks/SourceChecks.cs) 增加独立测试目录、递归扫描、失联根目录、重叠去重、启停、移除保留原图和手动重扫的检查。12 个 C# 文件的基础词法、项目 XML、本地文档链接和来源移除代码的只读检查通过。WSL 没有 Linux `dotnet`，使用 Windows `dotnet.exe` 重试下列 `run` 与 `build` 命令仍因套接字限制未能启动。P2 C# 构建、检查执行与 Windows 目录监听待验证。

### Windows P2 验收

从项目根目录的 Windows PowerShell 执行。将路径换成两个真实目录，应用运行后把命令输入同一个终端。

```powershell
dotnet run --project .\tests\PhotoMotion.MotionChecks -c Release
dotnet build .\src\PhotoMotion.P0\PhotoMotion.P0.csproj -c Release
if ($LASTEXITCODE -eq 0) {
    .\src\PhotoMotion.P0\bin\Release\net10.0-windows\PhotoMotion.P0.exe --sources 'D:\照片\旅行' 'E:\照片\日常'
}
```

1. 输入 `list`，确认每个添加的根目录只有一个来源且包含子目录照片。用 `add` 重复添加同一目录或添加其中一个子目录，验证重复来源拒绝、重叠图片仅进入队列一次。
2. 用 `disable 1`、`enable 1`、`rescan 2`、`remove 2` 测试独立操作。观察当前图继续显示，后续图片符合启用来源，并确认原图仍在。
3. 在方便操作的测试目录中添加、改名和移除临时照片，对照 `event=source_scan` 与 `event=playlist`。测试坏图、不可访问目录及所有来源停用时的最后一帧。Ctrl+C 退出后确认原壁纸恢复。

## 2026-11-29 · P3 多屏播放原型

- 用户确认目前 P2 的双目录运行正常并指示进入下一阶段。尚未收到 P2 的自动重扫、权限失败和断盘等专项实测日志。
- [DisplayPlayback.cs](../src/PhotoMotion.P0/DisplayPlayback.cs) 复用原播放时钟。默认同步模式共用照片、时间和转场，每块屏幕单独裁剪。独立模式每块屏幕拥有独立队列、时钟和转场，可用来源 ID 指定一组目录。命令 `displays` 显示编号、当前物理像素区域、缩放比例和绑定。绑定可在同步模式下预设，随当前进程保留。
- 切换模式时冻结旧画面并取消已不需要的预加载，等目标播放器有画面再交接。来源不可用时保留已有画面；首次启动且无可用画面时，显示 Windows 原壁纸。`event=photo` 与 `event=transition` 带 `display` 字段，方便核对共享和独立时钟。
- [Native.cs](../src/PhotoMotion.P0/Native.cs) 读取显示器接口标识和缩放比例。在能取得接口标识时按它保留绑定，缺失或重复时采用 GDI 显示设备名。检测到显示拓扑变化时取消移除屏幕的解码、释放该屏位图和窗口，保留其他有效窗口。显示设置变化和热插拔后的实际行为待验收。[MONITORINFOEXW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-monitorinfoexw) · [EnumDisplayDevicesW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-enumdisplaydevicesw) · [GetScaleFactorForMonitor](https://learn.microsoft.com/en-us/windows/win32/api/shellscalingapi/nf-shellscalingapi-getscalefactorformonitor)
- [PhotoSizing.cs](../src/PhotoMotion.P0/PhotoSizing.cs) 按每种物理分辨率和最大运镜倍率分配位图。同分辨率在同步模式中共用位图，每个位图最高 1600 万像素且最长边 8192 像素，每张同步照片的所有位图总预算最高 3200 万像素。独立模式按屏保留当前图和下一张，全部显示器共用一个后台解码槽。分辨率变化时保留当前图并请求符合新尺寸的版本。最终画质和混合 DPI 下的合成待实测。
- 检查项目增加按来源选队列、停用来源过滤、按屏尺寸和位图预算测试。15 个 C# 文件的基础词法检查、检查项目引用、Win32 结构布局模型及 128 个独立尺寸模型采样通过。`dotnet run --project tests/PhotoMotion.MotionChecks -c Release` 在 WSL 提示 `dotnet: command not found`。用 Windows `dotnet.exe` 重试该命令和 Release 构建仍报 WSL 套接字错误。P3 构建、C# 检查执行及桌面测试待 Windows 验证。

### Windows P3 验收

在项目根目录运行 P2 章节的检查和构建命令，用原来的两个来源启动。然后在同一终端依次输入：

```text
list
displays
assign 1 2
assign 2 1
mode independent
```

先根据 `list` 和 `displays` 确定实际编号，再将竖屏和横屏分别绑定到对应来源。观察每屏仅继续播放其来源的新图，两屏可在不同时间换图。输入 `mode sync`，确认两屏恢复同一张照片、同一转场时间和各自裁剪。可用 `assign 1 all` 恢复该屏的全部启用来源。

经许可后再测试 Windows 显示设置中的分辨率、缩放、排列变化和硬件热插拔。检查保留屏继续显示、重新连接屏恢复对应来源、Ctrl+C 退出后原壁纸恢复。记录 Windows 构建号、各屏分辨率与缩放比例。

### P3 终端输入修订

- 用户提供 Windows PowerShell 日志，确认 P3 已启动，去重后两个来源分别有 84 和 173 张，合计 257 张。两屏已挂载并开始同步播放，观察到一次 `kind=Wipe` 转场。用户报告无法输入运行中的命令，日志无法确定输入流具体状态。
- 新增 [StartupOptions.cs](../src/PhotoMotion.P0/StartupOptions.cs)，允许在 `--sources` 之前加 `--independent --assign 1=2 --assign 2=1`。显示器枚举成功后先应用来源绑定，再启用独立模式。这条启动路径无需运行中输入。屏幕编号按窗口排列从左到右，来源编号按传入目录顺序。
- 当时的 `ConsoleCommands.cs` 在后台优先打开当前附着的 Windows 控制台输入句柄 `CONIN$`，以 `ReadConsoleW` 读取 Unicode 命令。没有控制台句柄时使用标准输入。日志增加输入模式和关闭原因。实际是否解决当前终端的交互输入待复测。[Windows 控制台句柄](https://learn.microsoft.com/en-us/windows/console/console-handles) · [ReadConsole](https://learn.microsoft.com/en-us/windows/console/readconsole)
- 17 个 C# 文件的词法及测试项目引用检查通过。增加启动参数解析、绑定顺序和旧用法兼容检查。WSL 没有 Linux `dotnet`，Windows `dotnet.exe` 仍因套接字限制无法启动。修订版编译、测试执行及输入修复待 Windows 验证。

### P3 可视化绑定及单屏幻灯片

- 用户反馈仍无法配置目录对应显示器，并提出单屏幻灯片需求。将配置窗口提前纳入 P3。本次保留原生 WinForms，复用现有显示器和来源服务。[PlaybackSettingsForm.cs](../src/PhotoMotion.P0/PlaybackSettingsForm.cs) 支持选择显示器、添加目录、勾选该屏来源并应用，指定目录后自动使用各屏独立模式。可切换回同步模式播放全局队列。
- [DisplaySelection.cs](../src/PhotoMotion.P0/DisplaySelection.cs) 管理每屏启停和单屏限制。点击“仅在此屏播放”会让所选屏幕继续播放，在其余屏幕撤掉应用的壁纸窗口，显示 Windows 原壁纸。点击“启用所有屏幕”可恢复多屏播放。单显示器机器可用同一界面。
- 设置窗口由 `--configure` 打开，允许从空目录列表开始，也可与 `--sources` 预载目录。关闭窗口后可通过托盘重新打开或退出。绑定和目录留在本次进程内，跨启动保存安排在 P4。
- 扩展检查覆盖无目录/预载目录两种启动方式、单屏限制忽略新接屏幕和恢复所有屏幕。19 个 C# 文件的基础词法和测试项目引用检查通过。Windows Desktop SDK 引用文档确认所用控件重载。重试 `dotnet run --project tests/PhotoMotion.MotionChecks -c Release` 与 Windows `dotnet.exe build`，WSL 仍无 Linux SDK且无法启动 Windows 工具。实际编译、单屏是否恢复原壁纸和窗口/托盘交互待 Windows 验收。

在 Windows PowerShell 重新构建后启动：

```powershell
dotnet build .\src\PhotoMotion.P0\PhotoMotion.P0.csproj -c Release
if ($LASTEXITCODE -eq 0) {
    .\src\PhotoMotion.P0\bin\Release\net10.0-windows\PhotoMotion.P0.exe --configure
}
```

在窗口中添加目录，按分辨率和坐标选中显示器。为每屏勾选目录并应用，也可点“仅在此屏播放”。测试另一块屏幕恢复原壁纸、托盘重新打开设置和退出后的壁纸恢复。

## 2026-11-29 · P4 控制窗口、持久配置与系统选项

- 用户确认 P3 功能正常并指示进入 P4。仍未收到显示设置更改及热插拔的专项实测记录。
- [PlaybackSettingsForm.cs](../src/PhotoMotion.P0/PlaybackSettingsForm.cs) 在同一窗口提供目录添加、移除、独立启停、重扫、屏幕绑定、3/4 秒间隔、顺序或随机播放和当前图片状态。窗口及托盘提供上一张、下一张和暂停/继续。关闭窗口隐藏到托盘，托盘退出释放窗口。`--configure` 和 `--background` 共享单实例；重复启动时提示使用已有托盘图标。
- [SettingsStore.cs](../src/PhotoMotion.P0/SettingsStore.cs) 在 `%LOCALAPPDATA%\PhotoMotion Wallpaper\settings.json` 保存版本 2 JSON，记录来源及启停、显示器绑定、单屏限制、播放模式和系统选项。图片来源以路径保存，进程中的临时来源编号变化时可重新匹配。保存使用同目录临时文件和原子替换，并保留上一版本备份。支持规格中的版本 1 结构、损坏配置恢复和保留未知较新版本。过往 P3 进程内设置没有持久化文件，首次运行 P4 需重新添加或用 `--configure --sources` 预载。
- [PlaybackClock.cs](../src/PhotoMotion.P0/PlaybackClock.cs) 结合单调时钟冻结暂停期。全屏检测使用前台窗口的 DWM 边界，排除当前程序及带标题栏的普通最大化窗口。当覆盖任一启用屏时暂停，退出全屏后继续原进度。暂停时可手动换图，暂停帧不持续请求重绘。全屏应用的兼容性仍需实测。[DWM 窗口属性](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute)
- [WindowsStartup.cs](../src/PhotoMotion.P0/WindowsStartup.cs) 仅在勾选后写入当前用户的 Run 项，取消勾选删除本程序的值。开机命令 `--background` 加载已保存设置、脱离控制台并仅显示托盘。WSL UNC 路径无法用于此注册；从 Windows 本地发布目录启动后可开启。本轮未改系统注册表。[Windows Run 键](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys) · [FreeConsole](https://learn.microsoft.com/en-us/windows/console/freeconsole)
- 新增 C# 检查覆盖配置往返、Unicode 路径、版本迁移、备份恢复、较新版本保护、隐藏启动和时钟暂停。23 个 C# 文件的词法与定界符检查、项目 XML 和 1,000 个独立暂停时钟模型采样通过。WSL `dotnet run --project tests/PhotoMotion.MotionChecks -c Release` 无 Linux SDK，Windows `dotnet.exe` 重试检查与 Release 构建仍因 WSL 套接字限制无法启动。C# 构建、检查执行和 GUI 待 Windows 验证。

### Windows P4 验收

在项目目录的 Windows PowerShell 运行：

```powershell
dotnet run --project .\tests\PhotoMotion.MotionChecks -c Release
dotnet build .\src\PhotoMotion.P0\PhotoMotion.P0.csproj -c Release
if ($LASTEXITCODE -eq 0) {
    .\src\PhotoMotion.P0\bin\Release\net10.0-windows\PhotoMotion.P0.exe --configure
}
```

1. 添加目录、设定独立播放和屏幕绑定，然后从托盘退出并重新启动 `--configure`。确认来源、启停、屏幕绑定、单屏选择及播放参数恢复。
2. 点击上一张、下一张、暂停/继续，确认图片切换正常且暂停后无时间跳跃。关闭窗口，从托盘重新打开并测试同样的操作。
3. 勾选“全屏时暂停”，用浏览器 F11 进入和离开全屏，确认暂停和恢复。普通最大化窗口也重复一次，核对其播放行为。
4. 如需实测开机启动，先从托盘退出当前实例，将应用发布到 Windows 本地目录，再运行本地副本并勾选。由用户在方便时重新登录验证。随后通过取消勾选确认移除本程序启动项。

```powershell
$photoMotionApp = Join-Path $env:LOCALAPPDATA 'PhotoMotion Wallpaper\App'
dotnet publish .\src\PhotoMotion.P0\PhotoMotion.P0.csproj -c Release -o $photoMotionApp
if ($LASTEXITCODE -eq 0) {
    & (Join-Path $photoMotionApp 'PhotoMotion.P0.exe') --configure
}
```

## 2026-11-29 · P5 安装与稳定性验证

- 用户反馈 P4 全屏暂停异常，其余功能正常，并要求继续。全屏暂停未纳入本轮修复或验收通过项。开机启动及其他功能没有另附逐项验收日志。
- [Build-WindowsPackage.ps1](../scripts/Build-WindowsPackage.ps1) 使用 .NET 10 SDK 生成 `0.5.0` 自包含 ZIP 和 SHA-256 文件，可指定 `win-x64`（默认）或 `win-arm64`。首次自包含发布可能需要下载对应运行时包。[.NET 发布模式](https://learn.microsoft.com/en-us/dotnet/core/deploying/)
- [Install-PhotoMotion.ps1](../scripts/Install-PhotoMotion.ps1) 为当前 Windows 用户安装到 `%LOCALAPPDATA%\Programs\PhotoMotion Wallpaper`，生成开始菜单快捷方式和「已安装的应用」注册。升级先复制到同卷临时目录，注册失败时尝试还原原安装及快捷方式。安装程序不会启用开机启动。
- [Uninstall-PhotoMotion.ps1](../scripts/Uninstall-PhotoMotion.ps1) 清理安装目录、对应快捷方式及应用列表记录，只移除指向本安装的启动项。设置、测量记录和原图保留。升级和卸载会核对安装目录文件清单，遇到手动放入的文件时停止，保留现场。本轮未在 Windows 写入注册表或安装目录。
- `--configure --metrics` 每约 5 秒输出一次每屏绘制次数、绘制 FPS 和平均绘制耗时。数据来自程序绘制过程。 [Measure-PhotoMotion.ps1](../scripts/Measure-PhotoMotion.ps1) 按 PID 与启动时间追踪同一进程，输出 CPU 占整机逻辑核心比例、私有内存、工作集、线程、句柄及 GDI/USER 计数到 CSV 和 JSON 摘要。支持短测和 24 小时长跑，并记录提前退出、PID 复用和采样间隔。[GetGuiResources](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getguiresources)
- 23 个 C# 文件与 5 个 PowerShell 脚本的词法检查、项目 XML、本地引用及独立 ZIP 结构模型通过。Linux 无 `dotnet` 或 `pwsh`，重试 Windows `dotnet.exe` 和 `powershell.exe` 报 WSL 套接字错误。真实自包含包、安装卸载、PowerShell 脚本执行和性能长跑待 Windows 验证，暂无基准结果。

### Windows P5 验收

从项目根目录的 Windows PowerShell 运行。首次取 x64 包时先执行检查及发布：

```powershell
dotnet run --project .\tests\PhotoMotion.MotionChecks -c Release
$projectPath = (Get-Location).ProviderPath
$builder = Join-Path $projectPath 'scripts\Build-WindowsPackage.ps1'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File $builder
```

关闭旧实例，核对 `artifacts` 中的 SHA-256，解压到独立目录后安装。此处的执行策略参数仅用于本次 PowerShell 调用。

```powershell
$zip = Join-Path $projectPath 'artifacts\PhotoMotion-Wallpaper-0.5.0-win-x64.zip'
$expected = ((Get-Content -LiteralPath ($zip + '.sha256') -Raw).Trim() -split '\s+')[0]
if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $expected) { throw 'SHA-256 mismatch' }
$extract = Join-Path $env:TEMP ('PhotoMotion-' + [Guid]::NewGuid().ToString('N'))
Expand-Archive -LiteralPath $zip -DestinationPath $extract
powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $extract 'Install-PhotoMotion.ps1')
```

1. 从开始菜单打开并确认之前保存的来源和显示器设置仍在。关闭设置窗口后从托盘重新打开，确认退出后原壁纸恢复。
2. 观察启动时只有设置窗口，关闭后托盘继续运行。需要查看资源使用时，可在任务管理器查看 CPU、内存和句柄。旧版的应用控制台采样入口已取消。
3. 结束测试并退出应用，再从 Windows「已安装的应用」卸载，确认快捷方式、程序和对应开机项已清理，设置及原图仍在。必要时运行解压目录中的 `Uninstall-PhotoMotion.ps1`。

### P5 打包命令复测

- 用户在 Windows PowerShell 通过 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File $builder` 启动打包脚本时，参数默认值中的 `$PSScriptRoot` 为空，导致 `Join-Path` 失败。此次未进入发布。
- 将默认输出目录的计算移到脚本正文，使用当前脚本路径确定项目根目录。省略参数仍输出到项目的 `artifacts`，也可继续使用 `-OutputDirectory`。其余脚本未在参数默认值中使用 `$PSScriptRoot`。
- PowerShell 词法和脚本结构检查通过。当前 WSL 重试 Windows PowerShell 仍报套接字错误，修订版打包待 Windows 复测。
- 用户在 Windows 再次运行打包命令，自包含发布在 6.2 秒内成功，并将 ZIP 复制到 `D:\`。通过 Python `zipfile` 检查全部 275 项的 CRC，确认 `App/PhotoMotion.P0.exe` 为 x64 Windows 程序，包内含 .NET 运行时和安装卸载脚本。项目内 ZIP 与 `D:\` 副本的 SHA-256 均与校验文件一致。
- 快速试跑时保留解压后的完整 `App` 目录，并执行 `App\PhotoMotion.P0.exe --configure`。正式安装时执行解压根目录的 `Install-PhotoMotion.ps1`。两项实际运行尚待反馈。

### Setup.exe 打包与验收

- 用户希望避免手动解压、执行脚本。新增 [Build-WindowsSetup.ps1](../scripts/Build-WindowsSetup.ps1) 和 [PhotoMotionSetup.nsi](../scripts/PhotoMotionSetup.nsi)。它们生成一个 Windows 安装向导，包含原自包含应用、运行时和安装脚本。向导将包解压到自己的临时目录，并调用已有的当前用户安装逻辑，完成页可打开设置。保留开始菜单、Windows「已安装的应用」和对原图、设置的保留行为。Setup.exe 无需外置 ZIP。
- 打包器采用 NSIS 3.11 或更新的 3.x，查阅了官方 3.12 发行版、`v312` 源码和许可。使用随编译器提供的 Modern UI、nsExec 及 zlib 压缩；NSIS 相关组件适用 zlib/libpng 许可，末端机器只需 Windows 及其 PowerShell。没有把第三方源码或编译器放入项目。未在此环境构建上游 NSIS 或执行其编译器。[NSIS 3.12](https://nsis.sourceforge.io/Download) · [固定源码版本](https://github.com/nsis-dev/nsis/tree/v312) · [许可证](https://nsis.sourceforge.io/License) · [WinGet 包](https://github.com/microsoft/winget-pkgs/tree/master/manifests/n/NSIS/NSIS/3.12)
- PowerShell 词法、NSIS 词法与结构、构建宏和实际 x64 ZIP 的 275 项完整性及运行时检查通过。WSL 无 NSIS 编译器，官方下载被套接字限制拦截，调用 Windows PowerShell 同样失败。Setup.exe 尚未生成，双击安装及 Windows 卸载待实机验证。

首次在构建机装 NSIS，然后从源码生成 EXE：

```powershell
winget install --id NSIS.NSIS --exact
$repoPath = (Get-Location).ProviderPath
$setupBuilder = Join-Path $repoPath 'scripts\Build-WindowsSetup.ps1'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File $setupBuilder
```

成功时输出 `artifacts\PhotoMotion-Wallpaper-0.5.0-win-x64-Setup.exe` 及 SHA-256 文件。默认将自包含发布目录直接交给 NSIS。`-PackagePath` 可选，用于复用已有 ZIP。验收时退出运行中的 PhotoMotion，双击 EXE，检查安装、打开设置、配置恢复和卸载。安装包目前未签名。

- 用户后续日志确认 Windows 已安装 NSIS v3.13。传入 `-PackagePath` 的一次运行因为指定的 D 盘 ZIP 不存在而提前退出。默认流程现通过 [WindowsPackage.Common.ps1](../scripts/WindowsPackage.Common.ps1) 将项目发布到临时目录，再由 NSIS 生成 EXE，取消中间 ZIP 的写入和解压。ZIP 构建入口复用同一发布函数。
- PowerShell 词法和分支结构检查通过。共享目录中已出现 `PhotoMotion-Wallpaper-0.5.0-win-x64-Setup.exe`，检测为 Windows GUI NSIS 安装程序，内嵌数据范围与文件长度一致。本轮 WSL 仍无法执行 Windows PowerShell，未运行该安装程序或重新测试改后的直出流程。

### Setup.exe 注册卸载入口修订

- 用户提供的 Windows 安装日志显示 NSIS 已成功解包，`Install-PhotoMotion.ps1` 在执行注册表 `SetValue` 时抛出 `UnauthorizedAccessException`。原脚本通过 PowerShell `Get-Item` 取得句柄后直接调用 .NET 写入方法，升级回退也走同一条写入路径。在共享目录确认待替换的 `Setup.exe` 与其 SHA-256 旁车文件一致。
- [WindowsInstall.Common.ps1](../scripts/WindowsInstall.Common.ps1) 新增显式可写的当前用户注册表句柄。首次安装创建可写键，升级和回退用 `OpenSubKey` 的可写重载打开已有键。读取旧值继续使用原来的路径。[OpenSubKey](https://learn.microsoft.com/en-us/dotnet/api/microsoft.win32.registrykey.opensubkey) · [CreateSubKey](https://learn.microsoft.com/en-us/dotnet/api/microsoft.win32.registrykey.createsubkey)
- 新增 [注册表回归检查](../tests/Test-WindowsInstallRegistry.ps1)，验证临时当前用户测试键的创建、DWORD 写入、重开、恢复和清理。8 个 PowerShell 文件的词法检查及两个可写句柄调用路径检查通过。尝试执行回归检查时，WSL 仍阻止 Windows PowerShell 启动。需重新运行 `Build-WindowsSetup.ps1` 后双击新文件，实测注册和卸载。

### 移除控制台与运行日志

- 用户反馈启动后附带控制台，要求放弃日志和日志保存。旧版应用项目以 `Exe` 明确禁用 WinForms 的 GUI 子系统推断。改为 `WinExe`，删除控制台读取、播放及扫描日志和 `--metrics` 采样入口。应用状态与启动错误通过窗口显示。之前独立的开发测量脚本不属于应用启动流程或安装包。
- 双击应用直接打开设置。`--background` 只进入托盘，旧壁纸探针可通过 `--probe` 启动并从托盘退出。`--sources` 仍可预载目录，运行时配置通过设置窗口完成。播放目录和显示器绑定仍按 P4 保存，本次停用的是运行日志保存。
- 22 个 C# 文件词法与定界符检查、WinExe 项目属性、应用代码中控制台和采样引用清理、设置保存入口及 NSIS 启动参数检查通过。本地 Windows SDK 目标文件确认 `WinExe` 会使用 GUI apphost。WSL 无 Linux .NET SDK，调用已安装的 Windows SDK 仍报套接字错误。新版 EXE 的 PE 子系统和双击启动待重新打包后实机验证。

### P5 收尾进度

- 用户确认新版启动正常。读取当前用户安装目录中的 `PhotoMotion.P0.exe`，其 PE 子系统值为 `2`（Windows GUI）。项目中最新的 `Setup.exe` 也与其 SHA-256 校验文件一致。
- 基础可用版还需完成安装生命周期回归，以及长时间稳定性检查。完整规格仍包含暂停异常修复、WebP、显示器热插拔与混合 DPI、锁屏及睡眠恢复等项目。更多转场按先前约定留待后续扩展。

## 2026-12-01 · 工程审查问题修复

从本地 v1.1.0 发布归档的提交 `acab271` 建立 Git 基线，保留工作区已有记录。审查项各自提交。

| 问题 | 提交 | 变更 |
|---|---|---|
| P1-001 | `a6017f9` | 独立播放只使用目标屏自己的播放器。重新绑定时立即撤下旧画面，首帧就绪前保留 Windows 原壁纸 |
| P1-002 | `f3e987f` | WorkerW 缺失时每 5 秒重试，找到通过校验的桌面层才结束请求 |
| P1-003 | `9cadedd` | 保留 NSIS SHA-256 校验，增加下载诊断、手动构建预演和发布前测试 |
| P2-001 | `43ad6ea` | 单屏挂载失败只重试该屏，Explorer 桌面层变化时仍采取整体清理 |
| P2-002 | `b475e5e` | 解码耗尽后每 30 秒限频重试，目录路径不变也能恢复 |
| P2-003 | `86c3817` | 接入离线 WebP 解码，增加 Windows 实图检查和安装包许可文件 |
| P2-004 | `feb5cc5` | 保护未知新版备份，覆盖主配置缺失、损坏和可读三种情形 |
| P2-005 | `32cd3dd` | 安装和卸载分别尝试各项补偿，保留原始错误 |
| P2-006 | `390de1b` | 静态及已结束运镜的画面停止定时重绘，保留切图、转场和系统重绘 |
| P2-007 | `043da1b` | 全屏判定容许两物理像素的边界差，排除 DWM 隐藏窗口。原始异常仍需现场复现 |
| P3-001 | `cb8b26a` | 新安装包记录 Git 来源、工作区状态、SDK、NSIS 和 SHA-256，发布要求来源可核验 |
| BUILD-001 | `49e7b0d` | NSIS 暂存输出使用完整产物名并添加版权元数据 |

WebP 使用 SkiaSharp 4.158.0，仅在识别为 WebP 的输入路径调用。核对了 NuGet 包的上游提交 `c332e46b6d5e127cc78a03807bd96300c3b6344e`、MIT 许可证、第三方声明及 x64/ARM64 资产。使用 Windows SDK 还原和构建消费项目。许可证及原生组件的声明随发布产物分发。[SkiaSharp v4.158.0](https://github.com/mono/SkiaSharp/releases/tag/v4.158.0)

已通过的验证：

- Windows .NET SDK 10.0.404 下的应用 Release 构建和 `dotnet run --project tests/PhotoMotion.MotionChecks -c Release`。通过 20,020 个裁剪样本、3,535 个转场样本和配置备份、全屏边界等检查。
- `dotnet run --project tests/PhotoMotion.ImageChecks -c Release` 通过 WebP 扫描、EXIF 方向、透明度、坏图跳过及 PNG 回退。临时 Windows 测试项目直接运行生产播放模块，验证独立屏绑定、静态重绘调度及无 watcher 时同路径坏图恢复。
- Windows PowerShell 注册表检查通过。使用临时目录、替身应用文件、独立 HKCU 测试键和故障注入执行首装、升级回退与卸载，核对目录、快捷方式和注册状态。PowerShell 解析器通过安装脚本和三个工作流步骤。
- NSIS 3.13 的三个官方下载端点在本机均返回匹配预期 SHA-256 的安装文件。临时目录中的 x64 Setup.exe 重新构建成功，两个 NSIS 警告已消失，SHA-256 与构建来源记录一致。ARM64 ZIP 交叉打包通过，核对了 CRC、SHA-256、应用和解码 DLL 的 ARM64 PE 类型以及第三方许可文件。ARM64 未做实机运行。

跳过或待验证：旧 1.1.1–1.1.3 本地产物缺少可核验的对应源码快照，无法补写历史映射。全屏暂停的原始异常缺少现场窗口样式及矩形，需实机复测。Explorer 重启、热插拔、混合 DPI、锁屏/睡眠、实际安装向导交互、GitHub runner 全链路和 24 小时性能仍待验收。
