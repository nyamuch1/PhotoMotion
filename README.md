<div align="center">
  <img src="src/PhotoMotion.P0/Assets/PhotoMotion.svg" width="80" height="80" alt="PhotoMotion Wallpaper 图标">
  <h1>PhotoMotion Wallpaper</h1>
  <p>让本地照片和视频在 Windows 桌面图标后方自动轮播。</p>
  <p><a href="https://github.com/nyamuch1/PhotoMotion/releases/latest"><strong>下载 Windows x64 安装包</strong></a> · <a href="docs/RELEASE_NOTES.md">版本说明</a></p>
</div>

## 界面预览

![PhotoMotion 深色设置窗口，左侧显示横竖屏排列与实时预览，右侧显示带四宫格封面的图片来源](docs/screenshots/settings-overview.png)

**多屏总览**。点击屏幕预览即可配置该屏的壁纸来源、画面布局和运镜。

<table>
  <tr>
    <th align="left">目录图集</th>
    <th align="left">窄窗布局</th>
  </tr>
  <tr>
    <td width="68%" valign="top"><img src="docs/screenshots/source-gallery.png" alt="浅色主题下的应用内图片图集"><br>点击目录封面，在应用内浏览图片。</td>
    <td width="32%" valign="top"><img src="docs/screenshots/compact-layout.png" alt="窄窗口下的来源库和顶部页面切换"><br>显示器、来源库和播放设置可分开查看。</td>
  </tr>
</table>

截图使用演示图片和模拟的双屏排列。

## 快速开始

1. 从 [GitHub Releases](https://github.com/nyamuch1/PhotoMotion/releases/latest) 下载 Windows x64 的 `Setup.exe` 并运行。安装包自带 .NET 运行时，Windows 11 优先支持。
2. 在「来源库」添加图片目录、视频目录或单个视频。每个添加的目录是一个来源，默认包含其子目录。
3. 在来源卡片上点「分配到屏幕」，选择目标显示器。切到该屏的「已分配来源」，把需要轮播的来源设为「播放目录」。
4. 要按风格切换，在该屏「新建分组」。在该组内打开所需目录的「设为播放目录」开关，首次可点「使用此分组播放」。以后从「播放分组」下拉框选择即可切换。每个分组独立保存自己的播放目录。
5. 关闭设置窗口后，壁纸继续播放。右键系统托盘中的 PhotoMotion 图标，可以打开设置、一键启用或禁用壁纸、暂停、切换内容或退出。

## 播放与显示

| 功能 | 用法 |
| --- | --- |
| 图片与视频混播 | 本地图片和视频可放进同一队列，默认随机播放。图片默认每 4 秒切换，视频静音播完后切换。 |
| 横竖屏适配 | 图片支持自动适配、居中、适应、填充裁切和拉伸。自动布局会在横图遇竖屏或竖图遇横屏时保留完整原图，用虚化背景填满剩余区域。 |
| 运镜与转场 | 可按屏幕启用 Ken Burns 缩放和平移。图片间轮换七种转场，混播切换在下一项首帧就绪后淡入淡出。 |
| 逐屏设置 | 独立模式支持按单屏或物理分辨率覆盖照片间隔，单屏设置优先。同步模式使用默认间隔，可在高级设置启用跨屏拼接。 |
| 后台运行 | 支持开机启动、全屏应用时暂停，以及浅色和深色主题。来源和设置保存在本机，移除来源或卸载应用时原始媒体文件仍会保留。 |

图片支持 JPG、JPEG、PNG、BMP 和 WebP。视频格式取决于本机的 Windows 媒体组件，建议使用 MP4（H.264）。

需要使用旧版设置界面时，从托盘退出后运行 `PhotoMotion.exe --legacy-settings`。全屏自动暂停的部分场景、混合 DPI 热插拔和长时间运行的验证记录见 [开发进度](docs/STATUS.md)。

<details>
<summary>从源码构建</summary>

在 Windows 上准备 .NET 10 SDK 和 NSIS 3.11 或更新的 3.x 版本。以下命令在仓库根目录运行。

```powershell
dotnet build .\src\PhotoMotion.P0\PhotoMotion.P0.csproj -c Release
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-WindowsSetup.ps1 -Runtime win-x64
```

安装程序、SHA-256 校验文件和构建记录输出到 `artifacts/`。

```powershell
dotnet run --project .\tests\PhotoMotion.MotionChecks -c Release
dotnet run --project .\tests\PhotoMotion.ImageChecks -c Release
```

参见 [项目规格](docs/PROJECT_SPEC.md) 和 [开发进度](docs/STATUS.md)。

</details>

## 许可证

项目源码和图标采用 [MIT 许可证](LICENSE)。
