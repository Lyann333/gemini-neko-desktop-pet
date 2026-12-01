<div align="center">

<img src="assets/logo.png" width="96" alt="GeminiNekoPet Logo" />

# ✦ Gemini 娘桌宠（GeminiNekoPet）

**原生 Windows WPF (.NET 10) 高清逐帧透明桌面宠物 · 18 套 `480×518` 丝滑手绘动画 · 轻量化流式渲染引擎**

[![.NET 10](https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D6?logo=windows&logoColor=white)](#快速开始)
[![Animations](https://img.shields.io/badge/HD%20Animations-18%20Sets%20(480×518)-FF7EB3)](#18-套高清逐帧动作一览)
[![License](https://img.shields.io/badge/License-MIT-22C55E)](./LICENSE)

<br/>

<img src="docs/preview/demo_showcase.gif" width="720" alt="GeminiNekoPet Live Demo" />

*左至右：`heart`（双手比心） · `coding`（一起敲代码） · `drink`（捧杯喝茶） · `sleep`（坐下打盹）*

</div>

---

## ✨ 核心特性

### 1. 18 套 `480×518` 高清透明逐帧动画 + 丝滑交叉溶解
- **全手绘一致性**：基于统一绿幕基准图（`assets/reference/gemini_greenscreen_16x9.png`）与 Google Flow (Veo 3.1) 1080p 重抽抠图制作，每一帧的发丝、异瞳、猫耳、四角星发饰与猫尾都在同一原画图层内自然运动；
- **数学级无缝循环**：
  - `idle`（待机呼吸）：对称往返呼吸循环 + 0.25 秒清脆自然眨眼，93%+ 时间大眼清醒；
  - `walk`（桌面散步）：精裁零接缝 24 帧步态周期，到站前 42px 平滑减速并在直立并脚帧自然停步；
  - `lifted`（拎起挣扎）：精裁 14 帧零倒放正向踢腿循环 + 拖动速度阻尼倾角；
- **零分配预乘 Alpha 交叉溶解**：任意动作切入、播完切回待机、停步或落地均在单张 `WriteableBitmap` 内自动执行 4~5 帧（~180ms）平滑光学溶解，告别切帧跳变。

### 2. 极轻量化游戏级渲染架构
- **单一 `WriteableBitmap` 表面**：全局永远仅占用 **1 张**非托管 GPU/MIL 纹理，彻底消除 WPF 透明窗播放多帧序列导致的数百 MB 非托管显存泄漏；
- **核心常驻 + 8 槽流式环形缓冲**：日常高频动作（`idle`/`walk`/`lifted`）后台预解码并按 SHA256 自动去重，其余 15 套演出动画共用固定 8 槽复用环形缓冲区在后台流式解码，连点时毫秒级 `CancellationToken` 取消旧任务，**UI 线程 0 阻塞、连点 0 卡顿**；
- **DPI × 缩放 1:1 高清自适应**：自动按屏幕 DPI 与当前缩放比例（60%~180%）匹配渲染分辨率（最高原生 `480×518` + `Fant` 重采样），放大到 180% 依然锐利；
- **精确帧率定时驱动**：18~22Hz `DispatcherTimer` 替代 60~165Hz `CompositionTarget.Rendering`，全屏隐藏时 0Hz 挂起，稳态待机 CPU 占用 `< 1%`。

### 3. 丰富互动体验 & 前台场景智能陪伴
- **DPI 精确 1:1 跟手拖动**：Win32 `GetCursorPos` + `VisualTreeHelper.GetDpi` 换算，高分屏（125%/150%/200%）拖拽绝不跑偏；
- **摸头连击彩蛋 & 好感度系统**：单戳 / 3 连摸头（比心/开心）/ 5 连气鼓鼓（💢）/ 7 连被戳晕（💫），支持投喂小鱼干升级好感度（Lv.1 ~ Lv.7）；
- **140+ 条防重复情景台词 + 奶油色逐字气泡**：自动感知前台窗口（编程 / 终端 / 视频 / 游戏 / 聊天 / 写作 / 冲浪 / 桌面）与早午晚/下午茶/深夜时段，键鼠停顿间隙自然冒泡陪伴；
- **实时天气 & 科技新闻**：内置 `wttr.in` 实时天气播报与 IT之家科技新闻速递（触发 `read` 翻小本本动画）；
- **可选 AI 大脑接入**：默认离线零配置畅玩；也可在 `⚙️ 设置` 接入 **Ollama 本地模型 / OpenAI 兼容接口（原生兼容普通 JSON 与强制 SSE 流式网关，自动过滤 `<think>` 标签）/ Google Gemini API**，内置 **「🔌 测试 AI 连接」** 一键诊断；
- **贴心系统守护**：Windows 11 防误判真全屏自动躲避（区分无边框最大化窗口 vs 真全屏游戏/视频）+ 笔记本离电自动暂停 AI 推理。

---

## 🎬 18 套高清逐帧动作一览

<div align="center">
<img src="docs/preview/showcase_grid.png" width="900" alt="18 HD Animations Showcase" />
</div>

| 动作名 | 中文名 | 帧数 / 帧率 | 触发方式 |
| :--- | :--- | :--- | :--- |
| `idle` | 待机呼吸眨眼 | 80 帧 · 20fps（无缝循环） | 常态待机（对称呼吸 + 0.25s 清脆眨眼） |
| `walk` | 桌面散步 | 24 帧 · 22fps（无缝循环） | 自主散步 / 右键「🚶 桌面散步一圈」 |
| `lifted` | 拎起挣扎 | 14 帧 · 22fps（无缝循环） | 鼠标按住桌宠拖拽 |
| `bow` | 优雅行礼 | 139 帧 · 18fps | 开机问候 / 温柔道别 / 右键表演 |
| `wave` | 元气挥手 | 138 帧 · 18fps | 戳戳互动 / 桌面随机 / 右键表演 |
| `heart` | 双手比心 | 138 帧 · 18fps | **好感度升级** / 3 连摸头 / 聊天互动 |
| `eat` | 干饭鲷鱼烧 | 138 帧 · 18fps | 喂小鱼干 / 午晚饭点提醒 / 右键表演 |
| `drink` | 捧杯喝茶 | 139 帧 · 18fps | 早安喝水 / 下午 3 点饮茶提醒 / 右键表演 |
| `read` | 翻看笔记 | 139 帧 · 18fps | **科技新闻速递** / 写文档与浏览网页陪伴 |
| `coding` | 一起敲代码 | 139 帧 · 18fps | **IDE / 终端前台感知** / 自主动作 |
| `think` | 托腮思考 | 139 帧 · 18fps | 编程与写作陪伴 / 自主动作 |
| `stretch` | 伸个懒腰 | 139 帧 · 18fps | 桌面闲置 / 久坐提醒 |
| `xd` | 歪头开心笑 | 138 帧 · 18fps | 戳戳互动 / 3 连暴击 / 视频游戏陪伴 |
| `celebrate` | 欢呼跳跃 | 138 帧 · 18fps | 播报天气 / 戳戳连击 / 节日问候 |
| `shy` | 害羞捂脸 | 139 帧 · 18fps | 戳戳随机 / 情人节彩蛋 / 右键表演 |
| `angry` | 气鼓鼓叉腰 | 138 帧 · 18fps | **5 连戳彩蛋** / 右键表演 |
| `sleep` | 坐下打盹 | 139 帧 · 18fps | 深夜时段（23:00~05:00）自动触发 / 右键表演 |
| `dizzy` | 被戳晕 | 139 帧 · 18fps | **7 连戳终极彩蛋** / 右键表演 |

---

## 🚀 快速开始

> **说明**：为保持 Git 仓库轻量与克隆速度，约 500 MB 的 18 套 `480×518` 高清序列帧已随编译产物统一打包至 **GitHub Releases**，不在 Git 源码历史中存放原始帧图。

### 方式一：下载开箱即用绿色包（推荐）
1. 前往本仓库右侧 [**Releases**](../../releases) 页面，下载最新版的 `GeminiNekoPet-v1.0-win-x64.zip`；
2. 解压到任意目录（需安装 [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0)）；
3. 直接双击 **`GeminiNekoPet.exe`** 即可启动！右键点击桌宠可调节缩放、喂小鱼干、表演动作、聊天或打开设置。

### 方式二：从源码编译（开发者）
1. 克隆仓库并下载 Releases 中的完整素材包，将 `assets/animations/*` 序列帧解压放回项目 `assets/animations/` 目录（或使用下方的自定义导入工具放入你自己的动画帧）；
2. 使用 .NET 10 SDK 编译运行：
```powershell
dotnet build -c Release
.\启动Gemini娘桌宠.bat
```

---

## 🎨 自定义与新增动画素材

项目自带免重启热更新与一键绿幕抽帧脚本（需要本机安装 `ffmpeg`）：
1. 基于参考图 `assets/reference/gemini_greenscreen_16x9.png` 用 Google Flow (Veo 3.1) / 可灵 / 即梦生成纯绿幕（`#00FF00`）视频；
2. 将 `.mp4` 拖到根目录的 `导入Flow视频素材.bat` 上，输入动作名即可自动抠图导出 `480×518` 透明序列帧；
3. 右键桌宠点击 **`🎬 逐帧动画素材 → 🔄 重载动画帧（免重启热更新）`** 立刻生效！

更多制作规范见 [docs/逐帧动画制作指南.md](./docs/逐帧动画制作指南.md)。

---

## 📂 项目结构

```text
gemini-neko-desktop-pet/
├── MainWindow.xaml(.cs)           # 透明置顶主窗体、DPI 1:1 拖拽、连击互动、托盘与菜单
├── SettingsWindow.xaml(.cs)       # 缩放/气泡/全屏躲避/AI 接口配置与「测试连接」
├── ChatWindow.xaml(.cs)           # 独立对话窗口
├── Controls/
│   └── FrameSequencePlayer.*      # 单 WriteableBitmap 精确帧率播放器 + 预乘 Alpha 交叉溶解
├── Services/
│   ├── AnimationManager.cs        # DPI 自适应高清解码、SHA256 帧去重、8 槽流式环形缓冲
│   ├── GeminiPersonaEngine.cs     # 140+ 情景台词库 + OpenAI(JSON/SSE)/Ollama/Gemini 客户端
│   ├── SystemAwarenessService.cs  # Win32 光标取点、前台窗口分类、Win11 防误判全屏检测
│   └── WeatherAndNewsService.cs   # wttr.in 天气缓存 + IT之家科技新闻速递
├── Models/PetConfig.cs            # 持久化配置 + 后台防抖异步写盘（存 %AppData%\GeminiNekoPet）
├── tools/                         # FFmpeg 绿幕一键抽帧与精灵图切分脚本
└── assets/
    ├── animations/animations.json # 18 套动作帧率与循环配置清单
    ├── reference/                 # 绿幕角色参考基准图
    ├── sounds/                    # 互动音效 WAV
    └── logo.png                   # 托盘与项目图标
```

---

## 🙏 致谢与声明

- 桌宠架构、前台感知与冒泡陪伴交互灵感参考自开源项目 [`Bai-Cute/big-blue-fish-desktop-pet`](https://github.com/Bai-Cute/big-blue-fish-desktop-pet)；
- 角色视觉灵感源自社区画师 **ZipZipPipe** 创作的 Gemini 娘（四角星猫耳娘）形象设定；
- 本项目为开源非商业性质的同人技术学习与桌面陪伴作品，代码采用 [MIT License](./LICENSE) 开源，角色形象版权归原作者所有，请勿用于任何商业用途。
