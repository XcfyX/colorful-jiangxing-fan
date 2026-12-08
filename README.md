# X15 Control · Nako Edition

基于开源项目 [zzyzc233/colorful-jiangxing-fan](https://github.com/zzyzc233/colorful-jiangxing-fan) 深度魔改的 **七彩虹将星 X15（蓝天 / Insyde EC）性能与风扇联动控制中心**。

专为 **夜间静音不卡顿**、**风扇与 CPU 性能同步调度** 以及 **低干扰深色硬件仪表界面** 打造。


![X15 Control · Nako Edition v7.1](docs/screenshots/v7-overview.png)

---

## 核心特性（v7.1）

### 1. 性能与风扇同步联动（`powercfg` + `InsydeDCHU.dll`）
- 独立托管电源方案 **`Nako X15 联动方案`**，一键同步切换 CPU 睿频策略、频率上限、EPP 能效偏好与双风扇 EC 占空比曲线：
  - **夜间极静 (`Ctrl+Alt+1`)**：`0 MHz` 不封顶 + `Efficient Boost`（节能睿频）+ `EPP 25`，日常切窗与轻中度办公流畅不卡；风扇锁定在 **29%–48%** 轻音区（`50°:29% → 72°:32% → 82°:36% → 89°:40% → 95°:44% → 99°:48%`）。
  - **日间均衡 (`Ctrl+Alt+2`)**：不限频 + 节能睿频 + 均衡散热曲线，兼顾响应与温控。
  - **满血性能 (`Ctrl+Alt+3`)**：不限频 + 激进睿频 + 高风量散热曲线，适合游戏、编译与渲染。
  - **一键 60s 强冷排热 (`Ctrl+Alt+0`)**：瞬时拉高风扇快速排走积热，倒计时结束后自动回落原方案。
- 支持自定义 **CPU 频率上限**（不限频 / 4.0 / 3.5 / 3.0 / 2.5 / 2.0 GHz）与 **睿频调度策略**（关闭睿频 / 节能睿频 / 激进睿频），实时生效。

### 2. 彻底告别风扇抽风与误满转
- **移除 97°C 软件强制全速覆盖**：不再因瞬时温度毛刺把风扇猛拉到 100% 起飞（主板硬件 EC / Intel TJMax 物理保护依然完整保留）。
- **5 帧中位数滤波 + 4% 死区防抖**：平滑温度采样，避免风扇在临界温度反复拉锯。
- **10 秒 EC 心跳重申 + 原厂冲突守卫**：自动压制 `FanSpeedSetting.exe` 抢占控制权，确保自定义曲线持续生效。
- **零 dGPU 唤醒**：应用内绝不轮询 `nvidia-smi`，避免误唤醒休眠中的独立显卡（RTX 3060）导致空载功耗飙升。

### 3. 全新深色侧边栏硬件仪表 UI（v7.0–v7.1）
- `920 × 560` 深色精工布局，Win11 DWM 沉浸暗色标题栏，左侧固定导航栏（`仪表总览`、`风扇曲线`、`实时监控`、`智能与工具`）。
- 全自绘控件体系：**240° 环形风扇仪表盘**（CPU/GPU 温度、EC 温度、占空比、实时 RPM）、**分段选择器**、**可拖拽双风扇曲线编辑器**（带实时温度十字准星）、**60 秒实时遥测折线图**、**暗色进程雷达表**（内联占用条与单行结束进程）。
- 支持 **极简悬浮窗（Mini HUD）**，随时置顶查看温度与转速。

### 4. 自动化、场景感知与本地 API / Web 控制台
- **昼夜自动定时调度**：默认 `23:00–07:00` 自动切入夜间极静，白天自动恢复日间均衡。
- **应用感知自动切换 + 夜间静音锁**：检测前台游戏/重负载进程自动提档；开启夜间静音锁后，夜间强制保持低噪。
- **插电 / 电池供电感知**：拔电/插电状态实时识别。
- **内置本地 HTTP API 与暗色 Web 控制台**（`http://127.0.0.1:18737/`）：
  - `GET /`：打开嵌入式暗色 Web 监控与遥控面板
  - `GET /status`：获取实时 JSON 遥测（版本、当前模式、CPU/GPU 温度与 RPM、内存占用、供电状态等）
- **内置系统工具箱**：一键 `EmptyWorkingSet` 释放闲置内存、清理临时缓存、高占用进程雷达、开机自启与还原原厂默认。

---

## 快速使用

1. 前往 [Releases](https://github.com/XcfyX/colorful-jiangxing-fan/releases) 下载最新版 `X15-FanSilencer-Nako-v7.1.zip`。
2. 解压至任意目录，并确保同目录下包含原厂控制中心的 **`InsydeDCHU.dll`**（用于蓝天/Insyde EC 通信）。
3. 确保系统已安装 **.NET 8 Desktop Runtime (x64)**。
4. 以管理员权限运行 **`FanSilencer.exe`**。

---

## 从源码构建

项目通过 GitHub Actions（`windows-latest` + `.NET 8`）自动构建并发布单文件包：

```powershell
dotnet publish src/FanSilencer/FanSilencer.csproj -c Release -r win-x64 `
  --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish_out
```

---

## 致谢与许可

- 上游原项目：[zzyzc233/colorful-jiangxing-fan](https://github.com/zzyzc233/colorful-jiangxing-fan)
- 遵循原仓库开源许可证（详见 [LICENSE](LICENSE)）。
