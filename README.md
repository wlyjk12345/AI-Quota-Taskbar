# AI Quota Taskbar

Windows 任务栏左侧的 Codex + Antigravity 剩余额度显示器。默认每 5 分钟刷新；悬停可查看重置时间。组件优先贴在任务栏内；若任务栏图标设为左对齐、屏幕宽度不足，或 Windows 不允许组件显示在任务栏前面，组件才会移到任务栏左侧上方。

![界面概念图](docs/concept.png)

## 安全状态

这是实验性源码，没有签名或可供信任的发布版。2026-12-25，360 安全卫士将本机测试构建判为 `HEUR/QVM03.0.4CD9.Malware.Gen`。我们已停止运行并撤下本机 EXE；目前不能确认是否误报。请勿为了运行它而恢复隔离文件、关闭防护或添加白名单。后续使用应以独立安全复核为前提。详见 [安全说明](SECURITY.md)。

## 功能

设计目标是在 Windows 10/11 上显示额度，无须在本程序中输入账号或 API 密钥。

- 双击组件立即刷新；拖动组件调整位置。
- 右键系统托盘的 Q 图标，可以选择 Antigravity 的 Gemini 或 Claude/GPT 分组、重置位置或退出。
- 若显示 `--`，悬停可查看读取失败的原因。带 `*` 的百分比代表上次成功读取的数据。
- `AI-Quota-Taskbar.exe --demo` 显示示例界面，不读取账号数据。

### 数据来源

- Codex：调用本机已安装的 `codex app-server` 的 `account/rateLimits/read`，不读取或保存登录令牌，也不发送模型请求。
- Antigravity：只调用官方默认安装位置的 `agy usage --json`。查询进程使用独立工作目录，并关闭该子进程的后台自动更新；手动运行 CLI 不受影响。需要安装 [官方 Antigravity CLI](https://antigravity.google/docs/getting-started/?tab=cli) 并登录同一个 Google 账号。
- 除供应商 CLI 自身的额度查询外，本程序不向第三方服务器发送数据，不包含遥测或自动更新。

## 从源码构建

源码位于 `src/`。`build.ps1` 调用 Windows 自带的 .NET Framework C# 编译器，不下载依赖，也不会自动运行构建结果。当前请先完成独立安全复核，再考虑构建和运行。

## 已知限制

- `agy usage --json` 可能被安全软件单独监控；本程序不会自动修改安全软件设置。
- 任务栏没有供第三方小组件使用的固定左侧插槽。程序用独立窗口贴合任务栏；Windows 更新、第三方任务栏工具或特殊显示设置可能影响位置。
- 当一项额度没有被供应商返回时，程序显示 `--`，不会猜测为 100%。

## 许可

MIT。项目与 OpenAI、Google 无隶属关系。
