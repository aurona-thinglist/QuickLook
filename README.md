# 快览（QuickLook）

版本 1.6.9 · 作者：极光 · [更新日志](CHANGELOG.md)

Windows 文件快览工具：在资源管理器或桌面上选中文件，按空格直接预览视频、音频、图片、Office 文档、PDF 和文本，不用打开对应软件，也不用离开当前文件夹。

## 使用

- 启动：安装后双击桌面 / 开始菜单里的「快览」，程序常驻托盘（Win11 可能在任务栏「^」隐藏区）。
- 托盘右键 → **首选项…**：开启 / 关闭显卡加速，选择自动 / NVIDIA NVENC / Intel QSV / AMD AMF，查看各编码器支持状态并重新检测；设置会自动保存。同一开关作用于视频旋转、视频转码 / 裁剪重编码和 mpv 视频硬解；普通 WPF 视频播放与 Word / PDF 页面渲染由系统、Office 和 WPF 处理，没有应用内 GPU 开关。关于 / 首选项窗口都可拖动，左上角 × 关闭。
- 资源管理器或桌面选中文件后，**按住空格**预览、**松开**关闭；**点按空格**保持预览，再按 `空格` 或 `Esc` 关闭。
- 支持格式：
  - 视频：mp4 / mkv / mov / avi / webm 等（取决于系统解码器）
  - 音频：mp3 / wav / m4a / aac / flac / wma / ogg / opus 等（取决于系统解码器）
  - 图片：jpg / png / gif / bmp / tif / webp / RAW（DNG / CR3 / CR2 / NEF / ARW / ORF / RW2 / RAF 等）
  - 文本：txt / text / log / md / csv / tsv / json / xml / ini / cfg / conf / yaml / yml / toml / srt / vtt / properties / nfo（UTF-8 / UTF-16 / GBK 自动识别）
  - Office：.docx / .xlsx / .pptx（简单版式内置解析，无需 Office；表格、页眉页脚、列表等复杂 Word 版式会调用本机 Word 导出 XPS 后预览，需要安装 Microsoft Word，转换结果会缓存）、.pdf、.doc / .xls / .ppt（需本机安装 Microsoft Office，直接调用 Office 预览组件）
  - AV1 等 WPF 播放器不支持的视频编码：用自带 libmpv 直接硬解播放（1080p 不转码）；仍打不开时自动用 ffmpeg 转 720p H.264 预览（首次约 10 秒，缓存后秒开）
- 预览窗口：
  - 左上角 × 关闭；右上角全屏、裁剪（视频）、旋转、用默认应用打开
  - 视频：底部快退 10 秒 / 播放 / 快进 10 秒、进度条、音量
  - 音频：窗口中间显示专辑封面（没有封面时显示音符图标）与时长，透明磨砂质感的纯色渐变背景（不截取桌面）；底部播放条与视频一致，支持后退/前进 15 秒、播放暂停、进度、时间与音量；默认窗口 800×430，封面区更紧凑
  - 文本：白底显示（参照 Word 预览），按窗口宽度自动换行、可滚动、可选中复制；超过 4 MB 只显示前 4 MB
  - Word：页面竖向连续滚动、页与页之间有分隔条，Ctrl+滚轮或触控板捏合缩放；简单版式按文档的页面设置、边距、首行缩进、行距（文档网格）和字体排版，分页与 Word 一致；表格、页眉页脚、列表等复杂版式用本机 Word 导出 XPS 后整页显示，缩放顺滑，并叠透明文字层，可直接拖选文字并按 Ctrl+C 复制（不再显示拖动手掌）；首次处理复杂版式需要本机安装 Microsoft Word；触控板 / 滚轮按滚动幅度上下滚动，放大后双指左右滑动或 Shift+滚轮可横向移动
  - 图片：放大后普通滚轮 / 触控板滑动平移，Ctrl+滚轮才缩放，Shift+滚轮 / 触控板横向滑动可横向平移；未放大时滚轮不缩放；右上角「还原」复位
  - PDF / PPT：页面竖向连续滚动、页与页之间有分隔条，Ctrl+滚轮或触控板捏合缩放；PPT 默认窗口按幻灯片实际比例适配；PDF 文本型文件可拖选文字并按 Ctrl+C 复制（扫描件 / 纯图片 PDF 没有文本层），PDF/PPT 放大后可拖动平移
  - 竖屏视频：底部自动隐藏快退 / 快进按钮，给进度条留更多宽度（参考 macOS 速览）
  - 窗口边缘和四角可拖动改变大小：图片 / 视频拉伸时锁定当前内容宽高比，不露背景；其他模式内容按比例自适应
  - 界面字体：全局使用苹方（安装包自带 fonts\pingfang.ttf）
  - 视频旋转：连续点击旋转以最后一次角度为准，停约 0.7 秒后弹出风格一致的确认框；确认后才会把视频写回原文件，处理期间显示进度条；旋转预览时保持窗口大小与位置不变（允许黑边），写回完成重新打开后按新比例显示；按空格关闭预览不再自动旋转文件；旋转处理中点击窗口外不会自动关闭预览。旋转优先使用显卡编码（NVENC / QSV / AMF），不可用时自动回退 CPU
  - 图片旋转：点旋转后自动写回原图，不弹确认框；窗口仍按旋转后的图片比例调整；旋转后立即关闭预览，写回会在后台继续完成
  - 锁定预览时在资源管理器点击 / 框选其他文件会自动切换到新文件
- 键盘：空格 / Esc 关闭；图片模式方向键切换相邻图片；Word 模式方向键切换资源管理器选中的文件（只选一个时按同目录支持文件切换并同步选中），PageUp / PageDown 翻页；视频模式方向键前后 10 秒、音频模式前后 15 秒；全屏时 Esc 退出。

## 安装与卸载

- 安装包下载：项目 [Releases](https://github.com/aurona-thinglist/QuickLook/releases/latest) 页面里的 `快览1.6.9.exe`（单文件安装器，无需管理员权限，默认安装到 `%LOCALAPPDATA%\QuickLook`）。
- 安装界面可以修改安装目录，选择是否创建桌面快捷方式、添加到开始菜单、安装完成后启动快览 / 查看使用说明。
- 卸载：开始菜单「快览」里的「卸载快览」，或 Windows「应用和功能」里的「快览」。
- 使用说明：安装目录下的 `使用说明.html`（开始菜单里也有快捷方式）。

## 从源码编译

```powershell
# 编译主程序 -> dist\QuickLook.exe
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1

# 编译安装器 -> 快览.exe（内嵌 dist 程序包、图标、卸载程序；发布包命名为 快览<版本>.exe）
powershell -NoProfile -ExecutionPolicy Bypass -File build_installer.ps1
```

- 源码在 `src\`：`Program.cs`（入口 / 托盘 / 单实例）、`KeyboardController.cs`（空格状态机）、`ShellContext.cs`（资源管理器选中读取）、`PreviewWindow.cs`（预览窗口）、`OfficePreview.cs`（Office / PDF 渲染）、`WordXps.cs`（复杂 Word 的 XPS 导出、缓存与显示）、`XpsTextLayer.cs`（XPS 透明可选文字层）、`LegacyPreview.cs`（旧版 Office 预览组件宿主）、`AboutDialog.cs`、`Theme.cs`、`Glass.cs`、`AppInfo.cs`、`Native.cs` 等。
- 安装器源码在 `installer\`：`InstallerProgram.cs`、`InstallerCore.cs`、`InstallerWindow.cs`。
- 主程序使用 .NET Framework 4.8 + csc（C# 5）编译，不依赖第三方 .NET 库；AV1 等 WPF 播放器不支持的编码用 `dist\tools\libmpv-2.dll`（mpv，GPLv2+，源码：https://github.com/mpv-player/mpv ）直接播放；裁剪 / 旋转写回视频以及转码兜底依赖 `dist\tools\ffmpeg.exe`；PDF 文字层依赖 `dist\tools\pdfium.dll`（PDFium，BSD-3-Clause，许可文件 `dist\tools\pdfium-LICENSE.txt`）。

### 调试参数

```powershell
QuickLook.exe --preview "D:\path\video.mp4"      # 直接打开视频预览
QuickLook.exe --preview "D:\path\doc.docx"       # 直接预览 Office / PDF
QuickLook.exe --preview "D:\path\note.txt"        # 直接预览文本
QuickLook.exe --preview "D:\path\old.doc"        # 旧版 Office（需本机 Office）
QuickLook.exe --about                            # 打开关于窗口
QuickLook.exe --describe-foreground              # 打印前台窗口 / 焦点控件
QuickLook.exe --read-selection [hwnd]            # 读取某个资源管理器窗口的选中媒体
```

日志：`%LOCALAPPDATA%\QuickLook\quicklook.log`，不可写时落在 exe 同目录。

---

## 请作者喝咖啡

如果快览帮到了你，可以微信扫码请作者喝杯咖啡。赞助纯属自愿，不影响快览的免费使用。

<img src="assets/donate.jpg" alt="微信扫码请作者喝咖啡" width="280">


