# 剪贴板（ClipboardWin）

一个界面仿 Windows 剪贴板历史的**本地离线**剪贴板管理器，适用于 **Windows 10 / 11**。
纯 .NET Framework + WPF 实现，**不联网、不上传、不含任何网络代码**，所有记录只保存在本机。

![界面预览](assets/preview.png)

## 功能

- **多格式历史**：纯文本、富文本（RTF/HTML）、图片、文件（资源管理器多选复制）
- **卡片式主界面**：分类色卡片（文本 / 富文本 / 图片 / 文件）、来源应用图标、时间、大小或字符数
- **底部停靠与全屏宽**：面板紧贴任务栏上方，默认横向铺满整个屏幕宽度（可覆盖左侧第三方侧边栏，也可在菜单切换）；点面板外任意位置立即隐藏
- **三种历史复制顺位模式**：支持「保留原位」「移到最前」「原位保留 + 顶部快捷显示（默认）」自由切换；内部复制保持当前浏览位置，外部新复制自动跳回开头
- **高度可调**：拖动面板顶部边缘即可调整高度，拖动时红色虚线会标出默认高度；双击顶部或菜单「恢复默认面板高度」可复位；自定义高度按屏幕比例保存，换电脑或分辨率也能保持相近比例
- **分类筛选**：全部 / 文本 / 图片 / 文件 / 收藏
- **搜索**：按内容、文件名、来源应用名实时过滤
- **列表视图**：右上角第一个图标可在卡片视图与紧凑列表视图之间切换
- **收藏**：Ctrl+D 收藏，收藏项不会被上限清理掉
- **全局热键唤起**：自动尝试 `Win+V`，其次是 `Ctrl+Shift+V`（必要时回退 `Ctrl+Alt+V`）
- **托盘常驻**：双击托盘图标打开，右键菜单可打开 / 退出
- **回车复制**：可直接回车复制到系统剪贴板；可选「回车后直接粘贴」到原来的窗口
- **本地持久化**：记录存于 `%APPDATA%\ClipboardWin`，图片单独存为 PNG
- **开机自启**（可选，托盘菜单里开启）
- **隐私保护**：自动跳过带「Clipboard Viewer Ignore / 不进入剪贴板历史」标记的内容（多数密码管理器）

## 快捷键

| 按键 | 功能 |
| --- | --- |
| `Ctrl+Shift+V` 或 `Win+V` | 显示 / 隐藏剪贴板面板 |
| `←` `→` `↑` `↓` | 切换选中项（搜索框有文字时 ← → 用于移动光标） |
| `PgUp` / `PgDn` | 上下翻 5 项 |
| `Home` / `End` | 跳到第一项 / 最后一项 |
| `Enter` | 复制选中项并关闭 |
| `Shift+Enter` / `Ctrl+Enter` | 复制并粘贴回原窗口 |
| `Alt+1` ~ `Alt+9` | 直接复制第 1~9 项 |
| `Ctrl+D` | 收藏 / 取消收藏 |
| `Delete` | 删除选中项（`Ctrl+Delete` 在搜索时也可删除） |
| `Ctrl+F` | 定位到搜索框 |
| `Esc` | 清空搜索 / 关闭面板 |
| 鼠标滚轮 | 卡片视图横向滚动、列表视图纵向滚动 |
| 拖动面板顶部边缘 | 调整面板高度（拖动时显示默认高度虚线） |
| 双击面板顶部边缘 | 恢复默认高度 |
| 卡片右下角复制图标 | 复制该项并关闭 |

> 单击卡片只选中，双击卡片或点右下角复制图标则复制。

## 关于 `Win+V`

Windows 10/11 自带「剪贴板历史」默认占用了 `Win+V`。
- 如果系统剪贴板历史已关闭：本程序可以直接注册 `Win+V`。
- 如果系统历史已开启：本程序会自动改用 `Ctrl+Shift+V`（托盘提示会显示当前可用的热键）。
- 想固定使用 `Win+V`：打开「设置 → 系统 → 剪贴板」，关闭「剪贴板历史记录」。

## 数据与隐私

- 数据目录：`%APPDATA%\ClipboardWin`
  - `data.json`：历史记录（文本内容与元信息）
  - `images\*.png`：图片内容
  - `error.log`：仅在程序发生未捕获异常时生成
  - `debug.log`：在菜单开启「开启诊断日志」后生成（自动限制 2 MB 上限）
- 程序不发起任何网络请求；可断网使用。
- 在托盘菜单或主菜单中可「清空全部记录 / 删除未收藏项 / 打开数据文件夹」。

## 使用

1. 运行 `dist\ClipboardWin.exe`（绿色便携，首次运行会直接显示面板）；也可以运行安装版 `dist\Setup-ClipboardWin.exe`。
2. 平时在后台常驻，按热键或双击托盘图标唤出。
3. 复制内容后会自动进入历史（最多条数默认 200，可在菜单里改为 100 / 200 / 500 / 1000）。

命令行参数：

- `--silent`：启动时不显示面板（开机自启使用此参数）。

## 分发（便携版 / 安装版）

- **便携版**：直接复制 `dist\ClipboardWin.exe` 到任意 Windows 10 / 11 电脑，双击运行即可；不需要安装，也没有额外的 DLL 依赖。
- **便携压缩包**：`dist\ClipboardWin-portable.zip`（exe + 使用说明 + README）。
- **安装版**：运行 `dist\Setup-ClipboardWin.exe`，会安装到当前用户目录并创建桌面 / 开始菜单快捷方式；可在「设置 → 应用」中卸载，无需管理员权限。
- **运行环境**：Windows 10 / 11 自带 .NET Framework 4.x，程序不联网，不需要安装 .NET SDK 或 Visual Studio。
- 如果 Windows 提示「已保护你的电脑」：点「更多信息」→「仍要运行」；或右键 exe → 属性 → 勾选「解除锁定」。
- 数据保存在 `%APPDATA%\ClipboardWin`，卸载或删除程序不会删除历史记录。

## 构建

无需安装 .NET SDK 或 Visual Studio，使用 Windows 自带的 .NET Framework 4.x 编译器即可：

```bat
build.bat
```

或

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

产物：`dist\ClipboardWin.exe`（单文件，无需安装，直接双击运行）。

构建安装包和便携压缩包（会同时重新编译主程序，构建前请先在托盘退出正在运行的剪贴板）：

```powershell
powershell -ExecutionPolicy Bypass -File package.ps1
```

产物：`dist\Setup-ClipboardWin.exe`、`dist\ClipboardWin-portable.zip`。

如需重新生成图标（可选）：

```powershell
powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
```

## 项目结构

```
src\Program.cs           程序入口、单实例、托盘、全局异常捕获
src\Logger.cs            线程安全错误日志与可选诊断日志（带文件大小轮转）
src\MainWindow.cs        主窗口：顶栏 / 卡片区 / 状态栏、筛选、搜索、菜单、快捷键
src\ClipCard.cs          卡片视图单项
src\ClipRow.cs           列表视图单项
src\ClipboardService.cs  剪贴板监听、读取/写回各种格式、来源应用识别
src\HistoryStore.cs      历史记录、去重、上限清理、JSON 持久化
src\AppIcons.cs          从 exe 提取应用图标、图片缩略图缓存
src\Theme.cs             配色、字体、圆角与阴影、通用控件工厂
src\Native.cs            Win32 互操作（剪贴板监听、全局热键、模拟粘贴等）
src\Models.cs            数据模型
build.ps1 / build.bat    构建脚本
build-installer.ps1      构建 Setup-ClipboardWin.exe（安装包）
package.ps1              构建并打包便携版 ZIP
installer\Setup.cs       安装/卸载程序源码
使用说明.txt              便携版使用说明
app.manifest             DPI 感知与系统兼容性声明
tools\make-icon.ps1      生成多尺寸 ICO
```

## 常见问题

- **热键没反应**：可能被其它软件占用。查看托盘图标提示确认当前热键；也可以直接双击托盘图标打开。
- **复制后自动粘贴无效**：目标窗口以管理员权限运行时，普通权限程序无法向它发送按键。可尝试以相同权限运行本程序。
- **图片记录占用空间**：图片按原尺寸保存（最长边超过 3000 像素会等比缩小），可在菜单里「清空全部记录」或直接删除 `images` 目录。
- **面板一失去焦点就隐藏**：这是刻意设计（类似系统剪贴板面板）。面板停靠在当前屏幕任务栏正上方并铺满屏幕宽度；点击面板以外的任何位置也会立即隐藏，打开菜单或对话框时不会隐藏。

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
