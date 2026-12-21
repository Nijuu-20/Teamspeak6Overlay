# Teamspeak6Overlay

**Windows 上的 TeamSpeak 6 游戏覆盖层** · [English](README.en.md) · [下载安装程序](https://github.com/Nijuu-20/Teamspeak6Overlay/releases/latest/download/Teamspeak6Overlay-Setup.exe) · [版本与校验值](https://github.com/Nijuu-20/Teamspeak6Overlay/releases/latest)

看清谁在说话，留意频道成员进出，直接在游戏画面里查看频道文字。程序通过本机 TeamSpeak 6 的 Remote Apps 接口读取事件。桌面覆盖可以让鼠标点击穿透，不抢游戏焦点。

![同一演示频道在两种发言模式下的显示效果](docs/modes.png)

| 模式 | 语音区显示内容 |
| --- | --- |
| **1 · 仅说话者** | 正在发言的成员和最近 5 秒的进出提醒。支持同时发言。无人说话且提醒已过期时，语音区自动隐藏。 |
| **2 · 全频道** | 常驻同频道成员。静默时默认 37% 不透明度，可在 15% 到 80% 间调整。发言时全亮并用薄荷绿标记。 |

文字和进出提醒可分别关闭。成员太多时自动分列，空间不足时优先显示发言者。以上图片使用虚构频道和成员。

## 快速开始

1. 准备 **Windows 11 x64**、[TeamSpeak 6](https://www.teamspeak.com/en/downloads/) 和 [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)。运行程序只需桌面运行时，开发才需要 SDK。
2. 下载并运行 `Teamspeak6Overlay-Setup.exe`，按需勾选「随 TeamSpeak 6 启动」。安装位置为当前用户的 `%LOCALAPPDATA%\Teamspeak6Overlay\app`。此社区项目的发行文件未签名，可在发行页核对 SHA-256。
3. 打开 TeamSpeak，在「设置 → 远程应用」启用接口，首次出现连接请求时允许 **Teamspeak6Overlay**。默认地址为 `127.0.0.1:5899`。自定义端口请在「连接与启动」同步修改。
4. 加入语音频道。按 **Ctrl + Shift + F7** 可随时显示 8 秒演示数据。左键点击托盘声波图标或按 **Ctrl + Shift + F11** 打开设置。

安装后可在右下角切换 **简体中文、繁體中文、English、Deutsch、Español、Français、Português (BR)、Русский、한국어**。选择「跟随系统」时，未支持的系统语言使用英语。安装程序也支持语言切换。

![全频道模式和位置设置](docs/everyone.png)

## 独占全屏

在「进阶 → 游戏显示方式」选择输出。游戏规则、渲染接口与宿主支持会影响能否显示。先用 **Ctrl + Shift + F7** 在游戏处于前台时检查，避免把当前频道安静误判为显示故障。

| 输出 | 使用场景 | 前置条件 |
| --- | --- | --- |
| **桌面**，默认 | 窗口、无边框全屏、允许桌面合成的全屏 | 无额外组件。真正独占全屏时普通置顶窗口可能不可见。 |
| **RTSS** | 允许 RTSS 的游戏，包括兼容的独占全屏 | 单独安装并运行 [RivaTuner Statistics Server](https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download/)，启用 OSD。使用图形面板显示语音和文字。 |
| **Steam** | 已支持 Steam 游戏内叠加界面、浏览器和窗口固定的游戏 | 允许浏览器访问本机页面。用固定窗口显示完整图形版。 |

### RTSS

1. 确认游戏允许 RTSS。建议先启动 RTSS 7.3.7，打开 **Show On-Screen Display** 和游戏配置中的 OSD，保留 **Raster 3D**、左上角原点与默认缩放。无需更改游戏保护设置。
2. 在「进阶」选择 **RTSS**。可选「随覆盖层启动 RTSS」，仅在此模式下尝试启动系统默认安装目录中的 RTSS。关闭覆盖层时，RTSS 可以继续运行。本项目不捆绑 RTSS，也不修改它的全局配置。
3. 切回游戏，按 **Ctrl + Shift + F7**。程序查找 RTSS 识别的前台进程，根据实际渲染分辨率和 OSD 缩放绘制两块面板，共用一个空闲显示槽。中文昵称和消息由 Windows 字体绘制。其他同时运行的 RTSS 客户端或自定义布局可能影响显示。
4. 如果 RTSS 未启动、没有空闲槽或前台应用未被识别，程序会回到桌面覆盖。旧接口或图形文件不可用时使用紧凑文字，部分字符可能缺失。RTSS 已收到数据时仍需在游戏中检查最终效果。

![RTSS 联动与位置微调](docs/rtss.png)

**全屏验证**　使用 RTSS 7.3.7 和独立的 Direct3D 9 测试场景，交换链返回 [`Windowed = FALSE`](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dpresent-parameters)，2560 × 1440、300 Hz。使用虚构成员和消息，在最终绘制的画面中验证了两种模式、频道文字、进出提示区域和独立位置。Windows 全屏优化仍可能影响实际呈现路径。此结果只覆盖测试场景。

[查看全频道截图](docs/fullscreen-everyone.png) · [查看仅说话者截图](docs/fullscreen-speakers.png)

### Steam 浏览器

1. 选择「Steam」，点击「复制本机链接」。这个链接可在本机读取显示画面，**请勿公开或发送给其他人**。
2. 在支持的游戏中按 **Shift + Tab**，打开浏览器并粘贴链接。调整窗口大小、位置、透明度，点击图钉，再收起 Steam 界面。缩小浏览器窗口可以减少遮挡。
3. 页面连接后接管显示。关闭页面后约 3 秒恢复桌面覆盖。切换输出或重置链接后需重新复制。部分游戏或客户端会限制本机地址、固定窗口或透明背景。

![进阶页中的浏览器输出与位置微调](docs/steam.png)

### 为什么普通置顶窗口有时不显示

[DirectDraw FSWindow 示例](https://blog.csdn.net/pizi0475/article/details/6269884)在应用自己控制主表面和后备缓冲区时有条件成立。一条路径使用 [FlipToGDISurface](https://learn.microsoft.com/en-us/windows/win32/api/ddraw/nf-ddraw-idirectdraw7-fliptogdisurface) 和[裁剪器](https://learn.microsoft.com/en-us/windows/win32/api/ddraw/nf-ddraw-idirectdrawsurface7-setclipper)，另一条路径由全屏应用把窗口像素复制到自己的后备缓冲区。外部 WPF 窗口无法据此通用覆盖其他程序的独占交换链。

[微软对全屏优化的说明](https://devblogs.microsoft.com/directx/demystifying-full-screen-optimizations/)区分了独占模式和仍能合成其他窗口的全屏模式。RTSS 和 [Steam 的固定窗口](https://store.steampowered.com/news/posts/?enddate=1687195871&feed=mygames)依赖相应宿主在游戏中完成最后的绘制。本程序不会向游戏注入代码、修改游戏文件或更改反作弊配置。第三方宿主有自己的工作机制，请遵守游戏规则。

## 位置微调

先在「覆盖层」选择显示器、语音和文字的角落、缩放及边距。再进入「进阶」开启 **位置微调**，拖动预览中的虚线框，或者分别编辑语音与文字的 X、Y 坐标。

- 偏移量相对于所选角落。正 X 向右，正 Y 向下。输入数值后按回车，Esc 撤销未提交的编辑。
- 上下键或加减按钮每次改 1，按住 Shift 每次改 10。可用范围为 ±16384。程序会限制越界，并在重叠时优先保留语音位置。
- 桌面以 Windows 逻辑像素计，RTSS 优先使用实际渲染像素，缺少分辨率时采用游戏客户区，Steam 以浏览器内容区域的 CSS 像素计。Steam 窗口本身的位置由 Steam 控制。
- 关闭微调会保留四个数值。「偏移归零」只清空偏移。「恢复默认布局」还会恢复角落、显示器、缩放、边距和静默不透明度。
- 「仅在全屏时显示」根据前台窗口是否铺满所选屏幕判断，包括无边框全屏。它无法判断游戏是否拥有真正的独占交换链。

## 快捷键

| 组合键 | 操作 |
| --- | --- |
| Ctrl + Shift + F7 | 用示例数据预览 8 秒 |
| Ctrl + Shift + F8 | 隐藏或显示整个覆盖层 |
| Ctrl + Shift + F9 | 切换发言模式 |
| Ctrl + Shift + F10 | 回看最近 8 条频道消息，再按收起，25 秒后自动收起。此操作会打开覆盖和频道文字。 |
| Ctrl + Shift + F11 | 打开或关闭设置 |

若组合键被占用，设置中会提示冲突。可关闭全局快捷键，改用托盘右键菜单。

## 频道与隐私

- 只处理已加入语音频道的服务器文字消息，排除私聊、全服广播及目标不明的消息。多服务器时可在「连接与启动」指定当前连接。重连后自动选择。
- 常规提示最多 4 条，默认停留 14 秒，可调 4 至 60 秒。回看和文字显示受可用空间限制。设置页保留最近 100 条消息，单条约 2048 字符。换频道、断开连接或关闭文字后清空内存历史。
- 依据本机 TeamSpeak 6.0.0-beta5.3 随附的 Remote Apps 文档，文字回复采用草稿功能。「复制并打开 TS6」会替换剪贴板内容。请在 TeamSpeak 中确认频道后粘贴并发送。程序不会自动发送。
- 本机授权前会检查回环连接的目标进程。授权密钥和浏览器显示凭据独立，均使用当前 Windows 用户的 DPAPI 加密。仅 Steam 模式监听 `127.0.0.1:58993`，授权后提供只读图层。浏览器可能保存链接历史。其他本机程序可能读取 RTSS 共享输出。
- RTSS 图形模式会在 `%LOCALAPPDATA%\Teamspeak6Overlay\rtss` 临时写入当前面板 PNG，其中可能包含昵称和文字。换帧、隐藏、退出时删除，异常退出后的残留在下次启动或卸载时清理。共享槽对其他启用 RTSS 的应用也可见。请在需要保密时切换到桌面模式或关闭文字。
- 本程序不读取麦克风，不保存聊天日志或原始数据包。设置位于 `%LOCALAPPDATA%\Teamspeak6Overlay\settings.json`。异常诊断文件仅含时间、异常类型与调用栈。

## 启动、更新和卸载

安装器在当前用户的 Windows 启动文件夹创建助手快捷方式。助手会等候 TeamSpeak 6 启动，完全退出客户端后关闭覆盖层。客户端最小化到托盘时仍在运行。「退出本次覆盖」会暂停到下次启动客户端，也可从开始菜单手动打开。可在设置里关闭随启动。

升级旧版 Channel HUD 会迁移当前用户的设置和加密授权，移除目标匹配的旧快捷方式，保留旧程序文件。再次运行安装器可更新或卸载，并选择是否保留数据。卸载不会更改 TeamSpeak。

## 构建与验证

在 Windows x64 上使用 PowerShell 和 .NET 10 SDK。没有额外的第三方 NuGet 依赖。没有 SDK 时可使用 `-FetchSdk` 下载并校验固定版本的微软 SDK，缓存在当前用户目录。

```powershell
.\build.ps1
.\build.ps1 -Live -Windows
.\build.ps1 -Install
```

默认构建会执行离线协议、RTSS 共享内存、HTTP 访问控制、语言完整性、界面渲染和布局测试，输出到 `dist`。可选的 `-Live` 需要本机已授权并运行 TeamSpeak。可选的 `-Windows` 会短暂显示测试窗口，检查多屏位置、鼠标穿透和焦点。`-Install` 会安装并按字节校验程序文件。测试截图位于 `artifacts`。

默认测试只使用模拟 RTSS 映射。若要复查实际显示，先运行 RTSS 和已安装的覆盖层，选择 RTSS 模式，再从项目目录运行以下任一命令。测试会触发 8 秒的演示预览，打开独立测试窗口约 5 秒，按 Esc 可提前退出。它读取自己绘制的后备缓冲区并统计颜色，不截取桌面或保存图像。部分驱动在呈现后丢弃缓冲区，未读到像素时请目视检查。

```powershell
dotnet run --project tests -c Release -- --game-window
dotnet run --project tests -c Release -- --game-fullscreen
```

独立社区项目，与 TeamSpeak、Valve 和 RTSS 无隶属关系。
