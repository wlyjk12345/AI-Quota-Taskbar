# AI Quota Taskbar

Windows 任务栏左侧的 Codex + Antigravity 剩余额度显示器。默认每 5 分钟刷新；悬停可查看重置时间。组件优先贴在任务栏内；若任务栏图标设为左对齐、屏幕宽度不足，或 Windows 不允许组件显示在任务栏前面，组件才会移到任务栏左侧上方。

![界面概念图](docs/concept.png)

## 运行

在 Windows 10/11 上运行 `AI-Quota-Taskbar.exe`。程序使用系统自带的 .NET Framework 4.x 运行时，无须输入账号或 API 密钥。

- 双击组件立即刷新；拖动组件调整位置。
- 右键系统托盘的 Q 图标，可以选择 Antigravity 的 Gemini 或 Claude/GPT 分组、重置位置、设置开机启动或退出。
- 若显示 `--`，悬停可查看读取失败的原因。带 `*` 的百分比代表上次成功读取的数据。
- `AI-Quota-Taskbar.exe --demo` 显示示例界面，不读取账号数据。

### 数据来源

- Codex：调用本机已安装的 `codex app-server` 的 `account/rateLimits/read`，不读取或保存登录令牌，也不发送模型请求。
- Antigravity：优先调用已安装并登录的 `agy usage --json`。查询进程使用独立工作目录，并关闭 CLI 后台自动更新；手动运行 CLI 不受影响。若没有 CLI，尝试正在运行的 Antigravity IDE 本地额度服务。桌面 App 的某些版本不提供这个本地服务，因此推荐安装 [官方 Antigravity CLI](https://antigravity.google/docs/getting-started/?tab=cli) 并登录同一个 Google 账号。
- 除供应商 CLI 自身的额度查询外，本程序不向第三方服务器发送数据，不包含遥测或自动更新。

## 从源码构建

在 PowerShell 中运行 `./build.ps1`。脚本调用 Windows 自带的 .NET Framework C# 编译器；不下载依赖。源码位于 `src/`，构建后在项目根目录生成 EXE。

## 已知限制

- Antigravity IDE 的本地额度接口并非稳定公开接口，版本变化可能让该回退方式失效；`agy usage --json` 是优先方式。
- 若 360 安全卫士在定时查询时提示“创建文件链接”，先选择“阻止本次操作”。如果之后反重力额度继续更新，且百分比后没有 `*`、悬停详情也未提示数据过期，可在下次同类提示中勾选“不再提醒”，同时保持“阻止本次操作”。不要为消除提示而关闭防护或放行整个目录。该提示的具体链接目标尚未确认。
- 任务栏没有供第三方小组件使用的固定左侧插槽。程序用独立窗口贴合任务栏；Windows 更新、第三方任务栏工具或特殊显示设置可能影响位置。
- 当一项额度没有被供应商返回时，程序显示 `--`，不会猜测为 100%。

## 许可

MIT。项目与 OpenAI、Google 无隶属关系。
