# DeskFocus（摸鱼助手）

一款面向 Windows 10/11 的超轻量级桌面工具（编译后单文件约 **118 KB**，零第三方依赖，高 DPI 原生办公风界面），支持一键隐藏/收纳正在运行的游戏及游戏平台（如 Steam 及正在玩的 Steam 游戏）并自动静音，再次触发即可无损恢复原状。

## 核心特点

- **低调隐晦的办公风格**：窗口标题为 `DeskFocus - 工作区窗口管理`，原生浅色紧凑界面（`520×400`），托盘、进程名与界面文案完全贴近常规系统/办公工具。
- **一键无痕隐藏与无损恢复**：默认全局快捷键 **`Alt + ~`**（支持自定义任意组合键或 `F1`–`F12`），隐藏后同步从屏幕、任务栏及 `Alt+Tab` 切换列表中消失；再次按下即刻还原窗口位置、最大化/最小化状态与焦点。
- **Steam 及多平台自动识别**：
  - 默认自动识别 **Steam 客户端及其正在运行的游戏**（同时结合注册表、`libraryfolders.vdf` 多磁盘游戏库路径与进程树追踪，并内置安全白名单防止误伤从 Steam 链接打开的浏览器或办公软件）。
  - 支持在「规则」页一键开启 **Epic、WeGame、Battle.net、HoYoverse、Riot** 分组联动，也支持自定义进程名（`*` 通配符）与窗口标题关键词。
- **WASAPI 独立进程静音**：仅静音被隐藏的游戏/关联进程，不影响工作会议或其他软件音频；恢复时自动还原原静音状态。
- **自动切回工作窗口**：隐藏目标后自动将焦点切回最近可见的工作窗口。
- **防丢失与零侵入**：
  - 正常退出或系统关机时自动恢复全部已隐藏窗口；异常崩溃后重启自动检测并还原状态。
  - 纯 Win32 窗口管理 + 官方 WASAPI 音频接口，零内存读写、零 DLL 注入（默认关闭「暂停本地进程」，联机/强反作弊游戏请保持关闭）。

## 快速使用

1. 前往本仓库 [Releases](https://github.com/papersee/DeskFocus/releases) 下载最新 `DeskFocus.exe`（便携单文件，无需安装，双击即用）。
2. 默认已勾选 `Steam` 自动分组，也可在「窗口」列表中手动勾选任意其他窗口。
3. 按 **`Alt + ~`**（或点击右上角 **专注收纳**）一键隐藏并静音；再按一次即刻恢复。
4. 若某程序以管理员身份运行导致无法隐藏，点击工具栏 **提权** 以管理员重启即可。

## 从源码构建与测试

无需安装 Visual Studio 或额外 SDK，直接使用 Windows 内置 `.NET Framework 4.x` 编译器即可编译：

```powershell
# 编译生成 dist\DeskFocus.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 运行全部 32 项单元测试与真实窗口隐藏/恢复/崩溃恢复集成测试
powershell -ExecutionPolicy Bypass -File .\tests\run_tests.ps1
```

## 项目结构

```text
DeskFocus/
├── src/
│   ├── Program.cs             # 入口、单实例互斥锁、PerMonitorV2 高 DPI 初始化
│   ├── AssemblyInfo.cs        # 程序集元信息
│   ├── Core/
│   │   ├── NativeMethods.cs   # Win32 / DWM / NTDLL P/Invoke 封装
│   │   ├── Models.cs          # 配置与隐藏会话数据模型
│   │   ├── SteamDetector.cs   # Steam 注册表与 libraryfolders.vdf 多盘库解析
│   │   ├── ProcessDetector.cs # 进程树快照与智能分组/自定义规则引擎
│   │   ├── AudioController.cs # WASAPI 进程级独立静音与还原
│   │   ├── WindowHider.cs     # 窗口隐藏/恢复/切回工作窗/崩溃恢复核心
│   │   ├── HotkeyManager.cs   # 全局热键管理
│   │   └── StateStore.cs      # JSON 便携持久化与开机自启
│   └── UI/
│       ├── Theme.cs           # 轻量原生浅色办公风控件与托盘图标生成
│       ├── HotkeyBox.cs       # 交互式快捷键录制控件
│       └── MainForm.cs        # 紧凑主界面与系统托盘管理
├── assets/
│   ├── app.manifest           # PerMonitorV2 高 DPI 清单
│   ├── generate_icon.py       # 多分辨率图标生成脚本
│   └── deskfocus.ico          # 应用图标
├── tests/
│   ├── DummyWindow.cs         # 实时集成测试模拟窗口
│   ├── RunTests.cs            # 32 项单元测试与集成测试
│   └── run_tests.ps1          # 一键测试脚本
└── build.ps1                  # 一键编译脚本
```

## License

[MIT](LICENSE)
