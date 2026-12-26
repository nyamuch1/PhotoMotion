# PhotoMotion Wallpaper

<img src="src/PhotoMotion.P0/Assets/PhotoMotion.svg" width="80" height="80" alt="PhotoMotion Wallpaper 图标">

Windows 本地照片和视频动态壁纸。照片在桌面图标后方播放，支持多个图片目录、Ken Burns 运镜，以及多屏同步或独立播放。

## 安装和使用

1. 从 [GitHub Releases](https://github.com/nyamuch1/PhotoMotion/releases) 下载 Windows x64 的 Setup.exe，运行安装向导。安装包已包含 .NET 运行时。
2. 从开始菜单打开 PhotoMotion Wallpaper，在「来源库」添加图片目录、视频目录或单个视频。目录默认递归扫描。点击显示器预览，选择「自定义来源」，再在来源库为当前屏幕分配所需来源。改动会自动保存。
3. 关闭设置窗口后，壁纸会继续播放。用托盘图标重新打开设置、暂停或退出。目录和屏幕绑定会保存。移除来源或卸载应用都不会删除照片。

默认每 4 秒换图，支持秒和分钟。同步模式使用默认间隔。独立模式可通过下方的适用范围选择默认间隔、物理分辨率间隔或当前显示器间隔。单屏设置优先于分辨率设置和默认间隔。数值在按 Enter 或离开输入框时保存。

支持 JPG、JPEG、PNG、BMP 和 WebP。WebP 使用随应用发布的 SkiaSharp 解码，安装目录包含对应许可和第三方声明。

横图显示在竖屏上时，清晰原图上下居中，模糊背景铺满屏幕。竖图显示在横屏上时左右居中。其他画面使用覆盖式裁剪和连续运镜。七种 0.6 秒转场随机轮换，相邻效果不会重复。

关闭「运镜」后可直接选择自动、居中、适应、填充裁切或拉伸，改动即时生效。同步和独立模式都支持按显示器保存效果，换图和转场继续运行。居中时小图保持原尺寸，适应会等比显示全图，未占满区域用同图虚化填充。

首版已知问题包括全屏自动暂停在部分场景下异常。显示器热插拔、混合 DPI 和长时间稳定性尚未完成实机验证。

## 图片和视频混合播放

图片目录、视频目录和手动指定的视频文件可同时加入一个循环队列。图片使用换图间隔，视频按自身时长播完再切换。「随机播放」默认开启，适用于整个混合队列。只想循环一个视频时，添加该文件并仅勾选这个来源。

各显示器可从同一来源列表中勾选不同组合，也可以共用某个目录。多屏同步模式使用全部启用来源，同步切换内容。独立模式下，设置窗口和托盘的上一项、下一项只操作选中的显示器。

视频默认静音，并按各屏比例裁剪铺满。同步模式下可在高级设置启用跨屏拼接，将活动显示器视为一张画布。实际格式支持取决于 Windows 媒体组件和解码器，建议使用 MP4（H.264）。

右上角可以切换浅色和深色主题。如需打开旧设置界面，从托盘退出应用后，以 `PhotoMotion.exe --legacy-settings` 重新启动。

## 从源码构建

在 Windows 上安装 .NET 10 SDK 和 NSIS 3.11 或更新的 3.x 版本。在项目根目录执行：

```powershell
winget install --id NSIS.NSIS --exact
$builder = Join-Path (Get-Location).ProviderPath 'scripts\Build-WindowsSetup.ps1'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File $builder
```

安装向导、SHA-256 校验文件及 `.build.json` 构建记录生成在 `artifacts/`。构建记录包含工具版本和可取得的 Git 提交，也会标记构建时是否存在工作区改动。应用源码在 `src/`，安装和构建脚本在 `scripts/`，验证工具在 `tests/`。开发规范、产品规格和验证记录见 [项目文档](docs/PROJECT_SPEC.md) 与 [开发进度](docs/STATUS.md)。

## 开源许可证

项目源码和图标采用 [MIT 许可证](LICENSE)。
