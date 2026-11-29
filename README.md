# PhotoMotion Wallpaper

<img src="src/PhotoMotion.P0/Assets/PhotoMotion.svg" width="80" height="80" alt="PhotoMotion Wallpaper 图标">

Windows 本地照片动态壁纸。照片在桌面图标后方播放，支持多个图片目录、Ken Burns 运镜，以及多屏同步或独立播放。

## 安装和使用

1. 从 [GitHub Releases](https://github.com/nyamuch1/PhotoMotion/releases) 下载 Windows x64 的 `PhotoMotion-Wallpaper-1.0.0-win-x64-Setup.exe`，运行安装向导。安装包已包含 .NET 运行时。
2. 从开始菜单打开 PhotoMotion Wallpaper，添加照片目录。每个目录作为一个来源，默认递归扫描。多屏独立模式下，可以为每个屏幕选择来源，也可以只在指定屏幕播放。
3. 关闭设置窗口后，壁纸会继续播放。用托盘图标重新打开设置、暂停或退出。目录和屏幕绑定会保存。移除来源或卸载应用都不会删除照片。

软件默认每 4 秒换图，可设为 3 秒。连续运镜使用覆盖式裁剪。七种 0.6 秒转场随机轮换，相邻效果不会重复。

首版已知问题包括全屏自动暂停在部分场景下异常。显示器热插拔、混合 DPI 和长时间稳定性尚未完成实机验证。

## 从源码构建

在 Windows 上安装 .NET 10 SDK 和 NSIS 3.11 或更新的 3.x 版本。在项目根目录执行：

```powershell
winget install --id NSIS.NSIS --exact
$builder = Join-Path (Get-Location).ProviderPath 'scripts\Build-WindowsSetup.ps1'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File $builder
```

安装向导和 SHA-256 校验文件生成在 `artifacts/`。应用源码在 `src/`，安装和构建脚本在 `scripts/`，验证工具在 `tests/`。开发规范、产品规格和验证记录见 [项目文档](docs/PROJECT_SPEC.md) 与 [开发进度](docs/STATUS.md)。

## 开源许可证

项目源码和图标采用 [MIT 许可证](LICENSE)。
