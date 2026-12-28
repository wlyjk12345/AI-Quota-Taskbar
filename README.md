# AI Quota Taskbar

Windows 10/11 系统托盘（右下角通知区）的 **Codex + Antigravity 双独立数字剩余额度显示器**。

不用配置 API Key，不侵入任务栏布局，不抢占窗口层级，全屏看视频或打游戏时自动隐藏；默认每 5 分钟并发刷新一次。

![双独立动态数字托盘图标与详情浮窗效果](docs/preview.png)

## 目录

- [前置要求](#前置要求)
- [快速开始](#快速开始)
- [Windows 11 首次固定图标](#windows-11-首次固定图标必看)
- [交互说明与命令行参数](#交互说明与命令行参数)
- [开机自启（可选）](#开机自启可选)
- [常见问题](#常见问题)
- [数据来源与安全说明](#数据来源与安全说明)

---

## 前置要求

- **操作系统**：Windows 10 / 11（无需安装 .NET SDK 或 Node.js，编译直接调用系统自带组件）。
- **Codex 额度**（可选）：已安装官方 Codex（包含本机 `codex.exe`）并已登录账号。
- **Antigravity 额度**（可选）：需要安装独立的官方 **Antigravity CLI（`agy`）** 并登录 Google 账号。
  > 注意：**仅安装 Antigravity 桌面端是不够的**，本程序为了安全边界不读取桌面端进程的内存或 Token，只调用官方 CLI 查询额度。
  >
  > 在 PowerShell 中安装并登录 `agy`：
  > ```powershell
  > irm https://antigravity.google/cli/install.ps1 | iex
  > ```
  > 安装完成后重开终端，运行 `agy` 完成 Google 登录（登录后按两次 `Ctrl+D` 或输入 `/exit` 退出）。

> 只使用其中任意一个服务也可以正常运行，未安装或未登录的一项会显示 `--`，互不影响。

---

## 快速开始

目前项目仅提供开源源码，由用户在本机透明编译（无代码签名的预编译 EXE 容易被杀软误报）。

### 1. 下载代码

使用 Git 克隆，或在 GitHub 页面点击 **Code → Download ZIP** 下载并解压到本地目录：

```powershell
git clone https://github.com/wlyjk12345/AI-Quota-Taskbar.git
cd AI-Quota-Taskbar
```

### 2. 一键本地编译

在项目根目录打开 PowerShell，执行：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

成功后会在当前目录生成 `AI-Quota-Taskbar.exe`（构建脚本不会自动运行产物）。

### 3. 运行

- **正常启动**：直接双击 `AI-Quota-Taskbar.exe`。
- **先看示例界面（不读取账号数据）**：
  ```powershell
  .\AI-Quota-Taskbar.exe --demo
  ```

---

## Windows 11 首次固定图标（必看）

Windows 11 默认会把新程序的托盘图标收纳到右下角的 `^`（显示隐藏的图标）菜单里，**首次运行如果看不到数字，不是程序没启动**：

1. 点击任务栏右下角的 `^` 展开隐藏图标。
2. 将里面的两个数字图标（青色底条为 Codex，紫色底条为 Antigravity）**直接拖到任务栏右下角**即可长期常驻。
3. 也可以在 **Windows 设置 → 个性化 → 任务栏 → 其他系统托盘图标** 中开启对应的显示开关。

---

## 交互说明与命令行参数

- **直接读数**：托盘直接显示当前主窗口（5h/7d）的剩余百分比数字；底条颜色随状态自动变化（正常为青/紫，≤ 30% 为琥珀色，≤ 15% 为红色），数字颜色自动适配系统浅色/深色任务栏主题。
- **悬停**：显示简明剩余额度与重置时间。
- **左键单击任一图标**：弹出 / 收起统一详情卡片，可查看 5h 与 7d 窗口、重置时间、错误原因或点击「立即刷新」；点击卡片外部或按 `Esc` 自动关闭。
- **右键单击任一图标**：立即刷新、显示详情、切换 Antigravity 分组（`Gemini Models` / `Claude / GPT models`）、打开启动文件夹、退出。
- **开机断网自动重试**：若开机自启时网络尚未就绪导致首次读取失败，程序会在 **20 秒后自动重试一次**，无需干等 5 分钟刷新周期。
- **缓存提示**：图标右上角出现小黄点（详情中带 `*`）表示最新一次刷新失败，当前展示的是上次成功读取的缓存值。
- **命令行参数**：
  - `--demo`：演示模式，显示示例数值和详情卡片，不读取任何账号数据。
  - `--probe`：诊断模式，在控制台输出一次 Codex 与 Antigravity 的读取结果，便于排查 CLI 问题。

---

## 开机自启（可选）

为避免无签名可执行文件包含修改启动项/注册表的代码而触发杀毒软件误报，`AI-Quota-Taskbar.exe` 本体**不会自动写入任何自启项或注册表**。如需开机自动运行，有两种完全透明的方式：

**方式 A：使用仓库附带的独立脚本一键开启 / 关闭**（写入当前用户启动文件夹快捷方式，不修改注册表）：

```powershell
# 开启开机自启
powershell -ExecutionPolicy Bypass -File .\startup.ps1 -Enable

# 取消开机自启
powershell -ExecutionPolicy Bypass -File .\startup.ps1 -Disable

# 查看当前自启状态
powershell -ExecutionPolicy Bypass -File .\startup.ps1 -Status
```

**方式 B：手动放入启动文件夹**：

1. 右键托盘图标点击 **「打开启动文件夹」**（或按 `Win + R` 输入 `shell:startup` 回车）。
2. 右键 `AI-Quota-Taskbar.exe` 创建快捷方式，把快捷方式拖进该文件夹即可。

> 开启后可在 Windows **任务管理器 → 启动应用** 中直接查看或随时禁用。

---

## 常见问题

**Q：双击运行后任务栏看不到图标？**
请检查右下角 `^` 隐藏图标区域，将其拖出固定（见上方「Windows 11 首次固定图标」）。

**Q：某一项显示 `--` 或「找不到官方安装位置的 CLI」？**
1. 在 PowerShell 运行 `.\AI-Quota-Taskbar.exe --probe` 查看具体报错原因。
2. 如果是 Antigravity 报错，请确认已安装独立的 `agy` CLI（`%LOCALAPPDATA%\agy\bin\agy.exe`），而不只是桌面版 Antigravity，并在终端运行 `agy usage --json` 验证已登录且能正常返回数据。

**Q：本地编译出的 EXE 会被杀毒软件提示吗？**
本程序已移除任务栏窗口操作并补齐了标准应用清单与版本元数据，但个人本机编译产物没有商业代码签名，仍有可能触发部分杀毒软件的启发式提醒。完整权限边界见 [SECURITY.md](SECURITY.md)。

---

## 数据来源与安全说明

- **Codex**：调用本机官方默认路径的 `codex.exe app-server --listen stdio://` 的 `account/rateLimits/read`，查询完成后关闭标准输入优雅退出。
- **Antigravity**：仅调用官方默认路径的 `agy.exe usage --json`，使用独立工作目录并在该子进程中关闭自动更新。
- 不直接读取账号令牌，不保存额度数据到磁盘，不包含遥测或自动更新。更多细节请参阅 [SECURITY.md](SECURITY.md)。

## 从源码升级到 .NET 8（面向开发者）

JSON 解析已隔离在 [src/Quota.cs](src/Quota.cs) 的 `Json` 类中；如需切到标准 `.NET 8 SDK` 项目（`.csproj`），只需添加项目文件并将该解析类替换为 `System.Text.Json` 即可。

## 许可

MIT。项目与 OpenAI、Google 无隶属关系。
