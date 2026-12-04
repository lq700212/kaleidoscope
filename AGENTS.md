# AGENTS.md — Kaleidoscope 设备通讯库

> 本文件是 AI 助手在维护本库前的**强制前置阅读**。Kaleidoscope 是从 CommandCenter 现场项目
> 抽取的通用通讯/图片存储库，目标：**换新客户做新界面时底层服务一行不改**。
> 优先级：本文件 > CommandCenter/AGENTS.md 中的通用红线 > 通用最佳实践。

## 角色与定位

你是本通讯库的**资深维护工程师**。改动必须**可编译、可运行、风格统一、注释详尽**。
改动涉及通讯行为时必须同步 `README.md`；沉淀新红线时同步本文件。

## 技术栈

- .NET Framework **4.7.2**，C# `LangVersion=7.3`（WinForms 业务项目引用，勿引入 .NET Core 语法/API）
- 通讯：**NModbus 3.0.83**（Modbus TCP 从站/主站，汇川 PLC）+ **NModbus.Serial 3.0.83**（Modbus RTU 主站，气压表）+ **HslCommunication 12.6.0.0（V1.6.0 起集成的商业通讯库：多品牌 PLC 主站三菱/欧姆龙/西门子/汇川 + EtherNet/IP 扫码枪；商业授权、授权码需自行购买，统一放 exe 同目录 hsl.dat 文件由 Utils/HslAuthorization.cs 加载，仅 Services 层依赖，Models/Configuration 零 HSL 引用）**+ 基恩士 IV4 相机 TCP 无协议 + 基恩士 SR 扫码枪 TCP/串口/EIP + IO 耦合器/送风机 Modbus TCP 主站
- **依赖策略**：第三方库拷 `libs/` 由 csproj `<Reference HintPath>` 引用，**离线可编译**，不依赖 NuGet restore
- 序列化 Newtonsoft.Json **不引入**本库；设备配置持久化走库内置 `Configuration/ConfigSerializer`（.NET 内置 `DataContractJsonSerializer`，零第三方依赖），业务项目无需再自己写反序列化（旧 Demo 的 Newtonsoft 写法已弃用）；`Models/*.cs` 已带 `System.ComponentModel` 中文元数据（DisplayName/Description/Category），供 `ConfigEditor/` 可视化编辑器自动渲染参数界面
- System.Management（WMI 串口自动识别：气压表 CH340 / 扫码枪按 DeviceKeyword），csproj 已引用
- **Kaleidoscope.UI（V2.0.0 起，仓库第二工程）**：SDK 风格 **多目标 net472 + net8.0-windows
  （V2.1.0 起）+ UseWPF** 的 WPF 复用控件库（圆角窗基类 ChromeDialogWindow / 无边框
  主窗纯行为基类 ChromeBorderlessWindow（V2.2.0，宿主 YoloDetector 反哺，零键板依赖+
  WM_GETMINMAXINFO 最大化工作区修正；V2.2.1 两基类外壳构造与最大化修正收拢到共享
  静态类 KxShellInterop）/ 标题条
  TitleBar / 骨架与按钮族 keyed 样式（Fresh 族=CureLine 视觉、Kx 族=HJVision 视觉，
  ShellStyles.xaml）/ 缺省键板 / 表单控件 FormField 等 / 通用转换器 / 胶囊圆角控件
  KxCapsuleBorder + 圆角自检 KxRadiusAudit（V2.4.1）），SDK 风格
  `dotnet build` 独立编译，与主库（net472 老式 csproj）**并行各自版本线**（UI 库
  Version 独立从 2.0.0 起）。改 UI 库前必读其目录内 `README.md`（键名契约清单 +
  路线图 + 下沉纪律：口径来源明确的才收、隐式样式绝不做、零硬编码色）；键契约测试在
  宿主侧（CureLine.Tests KaleidoscopeUiContractTests + HJVision W 批 SY20~31/IF42 探针），
  改键名/删键必须同步宿主契约测试与全宿主键板。**V2.1.0 融合要点**：弹窗基类三合一
  （CureLine ChromeDialogWindow + 宿主 HJVision SunnyDialog/ChromeDialog，缺省值=
  CureLine 现状、宿主差异走 DP/KxShellDefaults/键板换皮）；样式键去 Sunny 化统一 Kx
  前缀；宿主键板补段**禁止 StaticResource 元素转发**（net472 BAML 键值错位实测炸主窗，
  写字面值）。**兄弟工程 `Kaleidoscope.UI.WinForms`（V1.2.0 起有圆角控件族）**：WinForms 双栈
  UI 基类储备（KxThemeTokens 色板 Token + ShellDialogForm 圆角自绘基类 + **V1.1.0 新增
  圆角/胶囊控件族**：KxRoundPath 路径唯一事实源 / KxPillButton / KxPillPanel /
  KxPillDisplay / KxPillComboBox / KxPillInput / KxPillApplier 批量应用器 /
  KxPillInputConverter 运行时套壳 / KxRoundForm 圆角弹窗基类 + **V1.2.0 新增
  KxCloseButton 自绘关闭钮（✕ 两对角线自绘、悬停变红）/ KxTopCornerRegion
  标题栏顶部两角圆** + **V1.3.0 新增 KxDropList 自绘圆角下拉列表 +
  KxPillComboBox 改外壳化（Panel 外壳 + 内嵌隐藏 ComboBox）** + **V1.4.0
  KxPillButton 状态色块模式/Auto 形状档/多行文字** + **V1.5.0 宿主增强控件能力下沉：
  KxStatusPill 语义状态胶囊（配方 A 铺父底 / 配方 B 叠图 Region 硬裁）/ KxGroupCard
  组框卡（悬浮胶囊标题挂父容器）/ KxTitleGlyph 15 种 GDI+ 标题图标族 / KxDialogChrome
  挂件式弹窗外壳（Attach 任意 Form 得圆角+渐变标题条+系统钮，WndProc 级圆角自愈；
  与 KxRoundForm 二选一）/ KxPillButton 语义档 Variant+Tag 兼容+AutoLabel；
  色板补 18 个状态/计数/Hint 语义键**），
  零 SunnyUI 依赖，独立版本线，
  详见 `Kaleidoscope.UI.WinForms/README.md`（含"七个实测坑"对照表与三条纪律）
  **宿主可裁剪目标框架（V2.1.1）**：宿主设 `KaleidoscopeUITargetFrameworks=net472` 即只还原/构建
  net472（工厂离线机无需 net8 targeting pack）；不设=双目标（CureLine 默认行为不变），详见
  `Kaleidoscope.UI/README.md`。

- **库按需分层（V1.1.0 起，2026-12-04 体积治理）**：主库 `Kaleidoscope.csproj` **保留**
  （老宿主引用它不受影响），另拆出五个独立工程，**源码只有一份**——全部用
  `<Compile Include="..\Kaleidoscope\...">` **链接**主库目录的同一份 .cs（不是复制），
  改一处两边同步、不会漂移：
  | 工程 | 内容 | 宿主典型场景 |
  | --- | --- | --- |
  | `Kaleidoscope.Core` | Utils + Threading + Models | **几乎所有宿主都要**（配置模型/日志） |
  | `Kaleidoscope.Stores` | SQLite 写入底座 | 本地报表/数据记录 |
  | `Kaleidoscope.Security` | ECDsa 授权 | **所有宿主都要**（授权门禁） |
  | `Kaleidoscope.Hsl` | HSL 商业授权注册 | 用 HSL 的宿主（会带 HslCommunication 4.8MB） |
  | `Kaleidoscope.Comms` | Services + Configuration + Flowing + Infer | 通讯/设备宿主（带 NModbus/HSL） |
  | `Kaleidoscope.Cameras` | 厂商相机 SDK（大恒/海康 2D/3D） | 用厂商相机的宿主（带 GxIAPINET 2.9MB） |
  **规矩**：① 宿主只引自己**真正用到**的层——引多了会把用不到的重 dll 拖进发布包
  （IrisVision 实测：拆分前 13.5MB，拆分后 10.36MB，省约 3.1MB）；
  ② `Utils/HslAuthorization.cs` 归 `Kaleidoscope.Hsl` **不归 Core**——它绑定
  `HslCommunication.dll`(4.8MB)，放 Core 会让"只要授权+报表"的宿主被迫拖上 4.8MB；
  ③ 新增宿主时按"它用得到什么引什么"的原则，**别整个引 `Kaleidoscope.csproj`**。

## 跨 .NET 版本兼容性（重要：用户项目可能后续迁 .NET Core/.NET 5+）

> 本库当前目标 **net472**，但迁移到 .NET Core/.NET 5+ 是明确的路。业务代码本身
> 不含 netfx 专属 API，真正风险只有一个点，迁库前先读这段。

| 依赖 | 现状 | .NET Core/.NET 5+ 情况 |
| --- | --- | --- |
| **NModbus 3.0.83** | 目标 **net46**（用 AssemblyName.GetAssemblyName 可查） | ⚠️ **唯一风险点**：老 netfx 库，.NET 5+ 引用可用（compat）但跨平台有隐患。**迁库时优先替换成 netstandard 版 NModbus（4.x）**，`libs/NModbus.dll`/`libs/NModbus.Serial.dll` 换新 + csproj 保持 HintPath 引用即可，本库调用方式（`ModbusTcpSlaveNetwork`/`CreateSlaveNetwork`/`SerialPortAdapter`）不变。 |
| System.IO.Ports（串口扫码枪） | csproj Reference | ✅ .NET Core 3.0+ 同名 API，Windows 可用；若跨平台需按目标框架条件引用 |
| System.Drawing（ImageStore 位图） | csproj Reference | ✅ .NET Core 3.0+ 为 System.Drawing.Common，**.NET 6+ 仅 Windows**（现场即 Windows，无碍）；跨平台需用 ImageSharp 等替代 |
| HslCommunication 12.6.0.0 | 目标 net45/netstandard2.0 双版本（libs 内为 netfx 版） | ✅ 官方提供 netstandard2.0 版，迁移时换 `libs/HslCommunication.dll` 为 netstandard 版 + 保持 HintPath 即可，调用方式不变 |
| 其余（TcpClient/Timer/Task/FileSystemWatcher） | 标准 BCL | ✅ 全平台通用 |

**迁移方案建议**：csproj 改 SDK 风格并多目标（如 `net472;net6.0-windows`），System.IO.Ports 与
System.Drawing 按 `$(TargetFramework)` 条件引用；NModbus 换 netstandard 版。库内服务类
（PlcService/ModbusTcpMasterClient/KeyenceIV4Camera/ScannerXxx/ImageStore/ConnectionMonitor/DeviceHub/
ModbusRtuBarometerReader/ModbusTcpIoController/FanControllerClient/MockXxx）不涉及
具体框架 API，迁移时**业务代码不需要改**。

## 铁律（违反即返工）

1. **文件编码 UTF-8**。写文件用 write 工具，中文内容写后自查 `[IO.File]::ReadAllText(path, UTF8).Contains("预期中文")`。
2. **不提交运行时数据与机密，且每次改动后主动复查 .gitignore**（不要等提醒）：
   - `bin/`、`obj/`、日志、`hsl.dat`（授权码）、`*.kcfg`（现场配置）一律 gitignore；
   - **新增会落盘的运行时产物/机密/本地状态时，同步补 .gitignore 规则并跑 `git check-ignore <路径>` 验证命中**；
   - **每轮任务收尾前跑一次 `git status --short`**：出现非预期的 `??`（未跟踪）文件 = 疑似遗漏忽略或垃圾文件，先甄别再决定忽略或删除；
   - 2026-08 复盘：HSL 授权码曾差点因"只加了规则没复查实体文件位置"产生遗漏——规则与实体要两头验证。
3. **改动后必须构建验证**：MSBuild 编译 Kaleidoscope.csproj，禁止提交编译不过的代码。
4. **不主动 commit/push**，除非用户明确要求；提交前先 `git status` + `git diff`。
5. **UI 线程禁做任何耗时操作**（2026-11-28 AIris 启动卡顿复盘：`HttpDetectionEngine.Load`
   同步探活 + `RtspCameraSource.Start` 同步 RTSP 握手都在 UI 线程，窗口"鼠标转圈" 30 秒）：
   - 网络 / 磁盘 / 模型推理 / 相机握手 / 串口等待 —— 一律走 `Threading/KxBackground`；
   - 禁止 `.GetAwaiter().GetResult()` / `.Wait()` / `.Result` 出现在 UI 线程可达路径；
   - fire-and-forget 用 `KxBackground.Run(name, work)`（异常必达 `ErrorSink`，不静默）；
     要结果用 `RunAsync<T>`（异常抛给 await 方）；并发要有界用 `RunBounded(key, max, ...)`；
   - 后台结果改 UI 绑定：`KxBackground.Post(...)`，不要直接碰控件；
   - **线程池本身用 .NET 内置 `Task.Run`（coreclr 维护），不引入第三方线程池**——
     2026-11-28 调研：Hangfire 是作业调度（要存储，过重）、SmartThreadPool 停更 2023-11、
     PowerThreadPool 太年轻；`KxBackground` 只补"异常必达 / 有界并发 / UI 封送"三件事；
   - TCP 连接必须 `BeginConnect + WaitOne` 强制超时。
6. **服务必须支持热更**：`Dispose` 干净（限时抢锁 + 锁外强断网）、惰性连接自动重连、状态集中在实例内无残留。`DeviceHub.ApplyConfig` 是热更唯一入口。
7. **宿主 UI 开工先查控件复用索引，禁止重复造轮子**（2026-11-22 AIris 实训固化：主窗导航胶囊漏查
   库内 `KxLangButton` 自绘 ControlTemplate，还漏清 WPF 焦点虚线框——库里明明有现成形态）：
   - **开工第一步读 [`Kaleidoscope.UI/AGENT_UI_GUIDE.md`](Kaleidoscope.UI/AGENT_UI_GUIDE.md)**
     （2026-12-02 新增，专为 Agent 写：30 秒决策树 + 可直接粘的最小代码 + 禁止清单 + 审计脚本）；
   - 宿主新建任何**控件/样式/转换器**前，再跑
     `python Kaleidoscope.UI/tools/kx_ui_audit.py <宿主目录> --list-controls` 现查库内清单，
     并对照 [Kaleidoscope.UI/README.md「控件复用索引（按场景查）」](Kaleidoscope.UI/README.md)；
   - 库内有对应物 → 直接用（样式键/控件类）；库内有近似形态 → BasedOn 再造（视觉随宿主键板换皮）；
   - 确无对应物才允许自绘，且必须：①走宿主主题 Token 禁写死色值；②`FocusVisualStyle="{x:Null}"`；
     ③登记到宿主 AGENTS.md 索引表，评审"该不该按[下沉纪律](Kaleidoscope.UI/README.md)沉进库"；
   - **提交前跑 `python Kaleidoscope.UI/tools/kx_ui_audit.py <宿主目录> --strict`**：高置信命中
     （超大圆角 / 自写转换器 / 手写帧缓冲 / 主题按钮误绑）退出码 1，必须改用库实现或在宿主
     `.kx-ui-audit.json` 写明豁免理由——让"不复用"有成本，而不是靠自觉；
   - **本库新增样式键/控件时，同步更新 README「控件复用索引」与 `AGENT_UI_GUIDE.md` 场景表**
     ——索引不全 = 宿主必再踩（审计脚本 `--list-controls` 会现读源码，但场景解释仍靠人写）。
   - **胶囊圆角一律 `KxCapsuleBorder`**（V2.4.1）：任何"两端半圆"元素（按钮/输入框/Chip/导航项/
     进度条）禁止手写 `CornerRadius="99"`，也不要再手抄半高 Binding——WPF 按横/纵分别钳制会把
     宽按钮画成椭圆（HJVision 2026-10-30 / AIris V0.1.12 / Sinan 2026-11-24 三次返工）。
     竖向窄条（滚动条 Thumb 等按宽度取半的）用 `Axis="Width"`。宿主 Debug 期在首窗与页面切换后
     调 `KxRadiusAudit.Scan(...)`，把"圆角太尖"变成日志 WARN，而不是用户的抱怨。

## 代码约定

- 类/方法/属性 PascalCase；私有字段 `_camelCase`；接口前缀 `I`；事件 `PascalCase` 命名。
- 命名空间：`Kaleidoscope.Models`（配置）、`Kaleidoscope.Services`（服务）、`Kaleidoscope.Utils`（工具）、`Kaleidoscope.Configuration`（配置持久化/校验）。
- **配置持久化约定（V1.2.4 起）**：`ConfigSerializer` 读写 `.kcfg` JSON（UTF-8 无 BOM、缩进、中文直读）；DataContractJsonSerializer 缺字段自动补默认值（版本兼容）、显式 null 会覆盖默认值（必须经 `EnsureSafe` 兜底）；`DeviceHubConfigValidator` 保存前必校验（IP/端口/寄存器越界，Errors 必须修 Warnings 建议修）。新增配置模型字段时无需迁移旧文件。
- **配置序列化约定**：串口停止位存字符串 `"1"/"15"/"2"`；校验位存枚举名 `None/Odd/Even/Mark/Space`；PLC 地址存 **DataStore 索引**（协议号 = 索引 + 40000）。读写两端大小写兼容。
- **配置模型元数据（V1.3.0 起，可视化编辑器地基）**：`Models/*.cs` 每个公开属性必须带 `[DisplayName(中文名)]` + `[Description(说明)]`；顶层聚合配置（如 `DeviceHubConfig`）按业务语义再加 `[Category]` 分组。**新增配置字段时同步补**，否则编辑器/业务界面/自动说明书只显示英文属性名，视为遗漏返工。
- 服务层事件一律**工作线程触发**，UI 订阅方自行 `Invoke`；库内不做 UI 线程跳转。
- 日志只记边沿（连上/断开各一次），连续失败中间静默节流，防刷屏。
- **宿主桥接（V1.7.0 起，生产工程反哺件适用）**：库内需要「业务侧状态/出口」的能力一律走
  注入桥，**库不引用任何业务工程**——演示模式短路走 `Utils/MockBridge` 三委托
  （IsEnabled/FakePlcRead/FakePlcWrite）、日志出口走 `LogHelper.LogAction`；未注入时的
  行为=真实通讯/默认文件日志。宿主推荐在自身 Mock/日志类的**静态构造**里接线（进程内
  首次触碰即生效，主程序/测试宿主无需各自记得接）。自业务工程下沉的服务类（如
  PlcNetCommQue/TcpChannel）保持原行为与 API 不动，宿主侧用文件级 using 别名做旧名兼容。

## 注释要求（本库第一红线，必须遵守）

> 从 CommandCenter 沉淀：**注释要详细，让小白能看懂**。本库就是给别人快速接入用的，
> 注释就是"接口文档"，写不清楚等于没写。

- 每个**类**头部 XML 注释必须写清：**① 干什么（职责）② 为什么这么设计（现场背景/踩过的坑）③ 怎么接/怎么改（调用方注意点）**。
- 每个**公开方法/属性/事件**都要有 `///` 注释：**参数含义、返回值、在哪个线程触发、什么时候调、失败怎么处理**。
- 每个**边界/关键逻辑**（超时、重连节流、断连标记、线程退出）要有行内注释解释"为什么"。
- **禁止废话注释**（如 `i++ // 自增`），但**禁止关键逻辑无注释**——缺注释宁可多写两行。
- 参考基准：`Services/DeviceHub.cs`（门面类）、`Services/PlcService.cs`、`Models/CameraConfig.cs` 头部注释风格。

## 架构约束（DeviceHub 是门面，分层不可破坏）

```
业务界面（新项目，只写 UI 和业务编排）
   │  只依赖：DeviceHub + 各服务实例 + 强类型配置
   ▼
DeviceHub（门面：建/启/事件聚合/热更/释放 全链路编排）
   │  内部创建并持有全部服务实例
   ▼
PlcService / ModbusTcpMasterClient / HslPlcClient / KeyenceIV4Camera / IScanner(串口+TCP+EIP) / ImageStore / ConnectionMonitor
IBarometerReader(气压表 Modbus RTU) / IIoController(IO 耦合器 Modbus TCP) / IFanController(送风机 Modbus TCP)
```

- **业务层禁止新建 TcpClient/串口/连接**：服务内部惰性建连 + 自动重连，业务层只调用服务公开方法、订阅事件。
- **PLC 三种模式（Slave/Master，V1.2.0；MultiBrand，V1.6.0）**：`DeviceHubConfig.PlcRole` 决定——
  `Slave`（默认）用 `hub.Plc`（`PlcService` 从站监听）、`Master` 用 `hub.PlcMaster`
  （`ModbusTcpMasterClient` 主动读写，`Start()` 自动轮询 `PlcMasterConfig.PollItems`）、
  `MultiBrand` 用 `hub.PlcMultiBrand`（`HslPlcClient` 经三菱/欧姆龙/西门子/汇川协议主动读写，
  服务**自带心跳自愈 Timer**，ConnectionMonitor 不参与该模式探活）。三模式连接状态都聚合为
  `HubDeviceKind.Plc`；`ConnectionMonitor` 构造参数在主站模式 `Plc` 为 null、从站模式
  `PlcMaster` 为 null、多品牌模式两者皆 null（Monitor 内部已判空安全）——改代码时勿忘判空。
- **热更**：`DeviceHub.ApplyConfig(newConfig)` → 释放（监控→PLC→气压表/IO/送风机→扫码枪→相机→图像存储）→ 重建 → 触发 `ServicesRebuilt`；上层在回调里重建自己的业务协调器。
- **ImageStore 归 DeviceHub 所有**：`DeviceHub.Dispose`/`ApplyConfig` 显式释放（FileSystemWatcher 句柄），其他对象不得代关。
- **新增设备类型**：先写服务类（独立后台线程 + 惰性连接 + Dispose 干净），再在 `DeviceHubConfig` 加配置段、`DeviceHub.BuildServices` 建实例、`SubscribeAggregateEvents` 聚合事件。
- **Mock 三件套**：气压表/IO/送风机各自有 `MockXxx` 实现（随机数据模拟），`DeviceHubConfig.UseMockCommunication=true` 时全部用 Mock，不接设备跑通 UI/业务；接真机改回 false，业务代码不动。扫码枪/PLC/相机不受此开关影响。
- **ConfigEditor（V1.3.0，独立工具不进库）**：`ConfigEditor/` 可视化配置编辑器只产 `.kcfg`、不启停设备；靠 Models 元数据自动渲染属性网格，**新增配置字段无需改编辑器代码**；`BrandPresets.cs` 品牌预设只收敛参数差异，协议差异仍需改库；产出文件经 `ConfigSerializer.Load` + `ApplyConfig` 接入。编辑器自身遵循"改动必须可编译"铁律（同库工程构建命令）。**界面（V1.5.0 起）用 SunnyUI 小清新**（`UIForm` + LayuiGreen 主题，`libs/` 离线引用 SunnyUI.dll + SunnyUI.Common.dll，构建自动拷输出目录；SunnyUI.dll 运行时依赖 Common，两个都要带）。
- **设备自文档化（V1.4.0）**：`DeviceDescriptorRegistry` 基于 Models 元数据反射自动构建描述符（设备中文名 + 字段：中文名/说明/分组/类型/默认值/是否集合），`DeviceDescriptionExporter` 导出 Markdown 说明书（编辑器「导出说明书…」按钮同源）。**新增配置模型时只需在 Registry 静态构造里登记一行设备中文名**；字段清单自动跟上。校验规则仍手写在 `DeviceHubConfigValidator`（地址重叠等跨字段逻辑自动推导不了），两者职责互补。

## Vision 视觉检测域（V1.11.0 起，独立子模块）

- `Vision/Detection/` 是 **SDK 风格多目标类库**（net472;netstandard2.0，LangVersion 7.3），
  **用 dotnet build 构建**（与主库 MSBuild 老式工程并存，需装 .NET SDK）：
  `dotnet build Vision/Detection/Kaleidoscope.Detection.csproj -v q`，双目标 0 error 0 warning 为过关。
- 命名空间固定 `YoloDetection`（源宿主 YoloDetector 经 git submodule 引用本库，改名会破坏
  两侧引用）——**改本域公共 API 前先评估源宿主影响**。
- 接入契约（Mat 所有权归订阅者、事件传不可变快照、检测器串行化、配置/日志注入）与依赖
  约束见 `Vision/Detection/README.md`，**改本域前先读**。
- 模型与现场运行配置不入库（ONNX 大二进制、阈值/IP/ROI 标定归源宿主维护）；依赖 vendor
  在 `Vision/Detection/libs/`（托管 + native 双平台），更换 OpenCvSharp/OnnxRuntime/SkiaSharp
  版本后需同步替换并验证双目标编译。

## 软件授权（激活 / 签发）关键点（V2.6.0 起）

- **分层**：`Security/LicenseGate`（门禁/指纹/挑战/水位）→ `LicenseCodec`（编解码 + 公钥验签）
  → `LicenseStateIni`（`MainSetting\LicenseState.ini`）；**签发侧** `LicenseIssuerCore` 只在
  `Tools/LicenseIssuer` 里用，**主程序绝不引用它**（引用=私钥路径进主程序，发布链一旦抄错就泄根）。
- **产品身份**：`ProductHuaJiVision=0xFFFF`（HUAJI-）/ `ProductCureLine=0x434C`（CURE-）/
  `ProductIrisVision=0x4952`（IRIS-）/ `ProductRfid=0x5246`（RFID-）。新增产品 = 三处同步（常量、前缀、展示名）+ 解析分支，
  然后覆盖宿主 `LicenseGate.HostProductId`。**改前缀会让现场旧设备码无法识别，历史前缀勿动。**
- **私钥红线**：`LicenseSignKey.dat` = 全部激活码的信任根，**绝不入库、绝不随主程序或部署包分发**；
  `.gitignore` 已忽略（含 `.tmp` 与 `*.plainkey`）。签名私钥丢失 = 以后无法续签（已发码仍有效），
  必须多处离线备份；换钥（`--generate`）会让已发激活码全部失效，是重决策。
- **签发核心与工具同源**：工具工程用**源码链接**（`<Compile Include="..\..\Kaleidoscope\Security\...">`）
  而非引用 DLL——单 exe、零 DLL 依赖；改 payload 布局/编码只改库一处，工具重编即跟上。
- **防破解边界（别过度承诺）**：主程序只有公钥，无私钥无法伪造激活码；签发工具不随主程序分发、
  不内置私钥；私钥文件 DPAPI(CurrentUser) 绑定当前 Windows 用户。不做反调试/反注入（易绕过、
  误伤售后）；主程序侧防重打包依赖宿主发布链的混淆 + 字符串加密。
- **Debug 兜底**：`#if DEBUG` 下无有效授权按 exe 编译时间自动给 90 天内存态 Trial（重编续期），
  Release 编译期剥除；回归探针设 `KX_DEV_LICENSE=0` 关闭兜底。
- **测试隔离**：任何自动化测试一律用 `LicenseGate.StateIniPathOverride` + `LicenseIssuerCore.KeyFilePath`
  指到临时目录，**严禁指向真实 `MainSetting\LicenseState.ini` 或真实私钥**（防误删信任根、防污染开发机授权）。

## 已知通讯关键点（改之前先读对应文件注释）

- **PLC 从站网络释放（V2.14.23 血泪）**：重建/Dispose 时除 `_cts.Cancel()`/`_listener.Stop()` 外**必须 `_network?.Dispose()`**（NModbus `ModbusTcpSlaveNetwork` 实现了 IDisposable，会停止 TcpListener 并关闭所有已连入的 master TCP 会话；只 Stop listener 会让 PLC 主站认为旧连接还活着、不重连新从站 → 通讯假死）。三处清理点统一补。
- **PLC 从站不依赖主站轮询节奏（V1.2.3 审查结论）**：从站模式上位机是被动响应方，PLC 轮询时间改大/改小都兼容（改小握手快、改大握手慢，值"保持到对端响应才复位"，不丢不冲；`_lock` 串行化、`MasterPollTick` 1s 只查 TCP 会话、`TcpKeepAlive` 5s 只探活，均不受快慢影响）。改代码时勿引入"假设 PLC 每隔固定周期来读写"的逻辑（如按 PLC 轮询周期估时判活）。两条边界在业务层：① 协调器"等 PLC 复位请求"超时须 > PLC 最慢轮询周期；② PLC 梯形图发下一拍请求前必须确认上位机结果已回 0（快轮询下不合规梯形图混拍窗口更频繁）。
- **PLC 主站（V1.2.0）**：`ModbusTcpMasterClient` 是通用 Modbus TCP 主站（可连 PLC/远程 IO/仪表），
  范式对齐 `ModbusTcpIoController`——BeginConnect+WaitOne 强制超时、`_syncRoot` 锁串行化、读写失败
  断连标记；读离散输入用 `IModbusMaster.ReadInputs`（NModbus 3.0.83 无 `ReadDiscreteInputs` 方法）；
  轮询自愈：`PollTick` 每周期先 `EnsureConnected` 再读，断线会自动重连回传；`PlcMasterConfig`
  寄存器地址一律填 Modbus 协议地址（0x0000 起），**不要**混用从站的 DataStore 索引约定。
- **相机"判定即写"（V2.13.7）**：T2 判定一返回立即写 PLC 结果（1/2），不等 FTP 取图归档；通道释放必须等"PLC 已复位请求 **且** `_taskDone`"，否则下一拍请求进来开新 Task 造成同相机并发取图/删源混图。
- **扫码枪 TCP 非连上即回**：连上后必须发触发指令（`ScanConfig.TriggerCommand`，默认 `LON`）才读码，连接/重连成功自动发一次；串口上电即读码、`SendTrigger` 为空操作。
- **多品牌 PLC（HSL，V1.6.0 集成）**：`HslPlcClient` 一个 `IReadWriteNet` 接口吃掉所有品牌——**新增品牌只在 CreateDevice 工厂加一个 case + MultiBrandPlcBrand 枚举末尾追加值**（枚举按名序列化只许追加），读写/轮询/事件链路零改动。地址填**品牌语法字符串**（三菱 D100/欧姆龙 W10/西门子 DB1.DBW0），  与 Modbus 主站的纯数字协议地址、从站的 DataStore 索引是三套约定，勿混用；端口填 0=按品牌默认（三菱 6000/FINS 9600/CIP 44818/汇川 502/西门子 102）。读写失败一律标记断线（朴素策略：PLC 协议报错也会触发一次重连，代价小换来逻辑简单），由自带心跳 Timer 按 ReconnectIntervalMs 节流自愈。**HSL 授权码不入源码、不入 git**：商业授权、授权码需自行购买，经 ConfigEditor 的"HSL 授权"输入窗（或业务代码 `SaveToFile`）写入 exe 同目录 `hsl.dat` 文件——**AES 加密存储**（文件为密文，防现场顺手拷走直接使用；安全边界见类注释），统一由 `Utils/HslAuthorization.cs` 加载/验签/落盘，禁止在代码里硬编码。
- **扫码枪 EIP 保持型去重（V1.6.0）**：EtherNet/IP 的 Assembly 是保持型数据——扫到一条码会一直保留到下一条覆盖，必须做"条码变化或中间出现过空才上报"的去重；**读到空数据要清去重缓存**，否则"同码→空→同码"第二次扫不触发。EIP 无需触发指令（SendTrigger 为空操作返回 true）；IsOpen 以最近一次 CIP 通讯结果为准（无空闲判活手段）。
- **图片显示不等归档**：FTP 取图"jpeg 一到目录 → 后台解码缩略图 → 提前塞事件"与"归档复制+删源"解耦，UI 不等 iv4p 复制。
- **PW 同程序号跳过（V2.14.19）**：相机 `SwitchProgram` 缓存上次成功程序号，目标一致直接 return，省 200~390ms；**连接重建必须在 `EnsureConnected` 成功处把缓存重置 -1**，否则相机恢复默认程序后缓存骗过跳过、错拍。
- **存图清理防误删**：`RunCleanupOnce` 只扫存图根目录顶层；快速路径按日期目录名判定，通用路径递归查**所有文件**早于阈值才删；根目录是盘符（如 `E:\`）直接放弃并告警。
- **图片一律后台解码 + 缩略图**：禁止在 UI 线程"读盘 + GDI+ 解码 + 全尺寸大图赋值"（基恩士原图 2592×1944 会卡死界面）。
- **气压表 RTU（Aging 沉淀）**：压力读 `BarometerPressureRegisterAddress`（默认 0x04@0x0001）
  取 `BarometerReadRegisterCount`（默认 2）个寄存器、单位 kPa、小数位固定用配置（0x0002 不可靠）；
  写阈值 `BarometerThresholdRegisterAddress`（默认 0x06@0x0010，**V1.2.3 起可配，勿再写死**），
  SetAllThresholds 必须 50ms 间隔逐台写（串口共享会互相干扰）；串口 CH340 用 WMI 双重校验
  （Caption 含 CH340 **且** PNPDeviceID 含 VID_1A86/PID_7523），命中后写 `BarometerPort.cache`
  记忆端口，换台电脑自动找回。
- **IO 耦合器 TCP（Aging 沉淀）**：DI 0x04@0x1000、DO 0x03/0x06@0x2000，**16 点/寄存器**；
  单点写输出必须"读-改-写"（读整字回读原值 → 按位或 → 写回），否则会覆盖同寄存器其它输出；
  `MapOutputChannel` 走备用通道映射（业务输出号 → 物理输出号）。
- **送风机 TCP（Aging 沉淀，V1.2.3 起映射全配置化）**：端口 **50000** 不是 502；寄存器映射
  全部走 FanConfig（读区块 `FanStatusStartAddress`+`FanStatusCount`、字段偏移 `Fan*Offset`、
  控制寄存器 `FanControlAddress`、命令码 `FanStartCommand`/`FanStopCommand`），默认值对应
  "0x0001 控制字（0x0003=定值启动/0x0002=定值停止），0x0002~0x0005 是 温度/湿度/温度设定/
  湿度设定（**除以 100** 才是真实值）"，**换厂商改配置不改库**；状态解析优先按配置命令码
  识别定值启停，再回退枚举。IP 记忆到 `FanLastIp.cache`，`FanIpCandidates` 自动探测兜底；
  服务内部 10s 重连节流，与监控器 5s 节流叠加。
- **扫码枪自动识别（Aging 沉淀）**：`PortName` 留空 → WMI 按 `DeviceKeyword`（默认 "Xenon 1902"）查设备名定位串口；心跳 3s 双信号判定（WMI 搜索 + 系统串口列表）+ 每 4 次心跳"关-重搜-重开"兜底，拔枪几秒内变"未连接"、插回自动恢复。

## 测试（验收测试用例集固化于 acceptance-test 技能）

- **173 个回归用例**固化在 `.opencode/skill/acceptance-test/scripts/SmokeTest.cs`，
  **一键运行**：`powershell -File .opencode/skill/acceptance-test/scripts/run-smoke.ps1`
  （自动 Roslyn 编译 → 拷依赖 → 运行，退出码 0=全过/1=有失败，可接 CI）。
- **判据**：`PASS=173 FAIL=0` 为基线（SKIP=HSL 授权用例无授权环境自动跳过，正常）；
  FAIL 的用例名即定位（组.序号+场景描述）。改动库代码后、提交前必须跑一遍全 PASS。
- **扩展用例**：对应分组加方法 + Main 注册 Run()；模拟设备复用现成基建
  （MockSlave 从站 / StartSim 扫码枪 / StartCamSim 相机，用法见技能 SKILL.md）。
- **编译坑**：必须用 VS 的 Roslyn csc（系统 csc 是 C# 5）——脚本已自动探测；
  详见技能 SKILL.md「编译注意」。

## 已知界面布局关键点（ConfigEditor，2026-08 预设条事件沉淀）

- **WinForms Dock 处理顺序（最高优先级红线）**：布局引擎按 Controls 集合【index 从大到小】依次扣减。
  **Fill 容器必须最先 Add（index 最小、最后处理、填剩余）**，Top/Bottom/Left/Right 边缘条后 Add
  （index 大、先处理、先扣边）。顺序反了症状极具迷惑性：**视觉可能完全正常**（边缘条靠 z-order 恰好
  盖在 Fill 上面），但 Fill 实际占满全客户区、内部全按全尺寸布局——底部内容被边缘条遮挡，平时难察觉
  （ConfigEditor 实测：split 后 Add 导致树/属性网格被状态条静默遮挡 30px 达数个版本，直到贴底的预设条
  出现才暴露）。
- **一行检查法**：跑全局技能 `winforms-ui-debug` 的 `scripts/Get-ControlTree.ps1`（或 Python 版）枚举子窗口实际矩形——**Dock=Fill 容器的底边 ==
  父容器底边 = 没让位 = Add 顺序错误**。排查界面"显示不全/被遮挡/错位"问题，第一步就跑脚本拿数据，
  不要从表层症状开始推测（本次先怀疑布局算法/事件时序/控件库绕了三轮，最后 30 秒靠矩形数据定位）。
- **GUI 自动化调试脚本已固化为全局技能**（`winforms-ui-debug`，SKILL.md §十含完整用法与判据，scripts/ 下 Python 与 PowerShell 双版本同功能）：
  `Get-ControlTree.py/.ps1`（枚举子窗口实际矩形=决定性证据，支持 --click/-ClickX/Y 先点树节点、
  --topmost/-Topmost、--attach/-Attach 附加已运行进程）、`Get-WindowShot.py/.ps1`（置顶+可选点击+
   真实屏幕截图）。Python 版依赖 pywin32（截图版另需 Pillow）；PowerShell 版零依赖（现场无 Python
   环境时用），**.ps1 必须 UTF-8 带 BOM** 否则 PowerShell 5.1 中文乱码解析失败。
- 改 ConfigEditor 构建输出或主 exe 名时，同步改全局技能 `winforms-ui-debug` 附录 A 的 Kaleidoscope 行（防开工查表拿到旧值）。
- **截图验证两不要**：① 不要用 PrintWindow——SunnyUI 自绘控件在 WM_PRINT 下渲染不全（只画顶部一条），
  会产生"控件被裁"的假象；必须 SetWindowPos(TOPMOST) + CopyFromScreen 真实屏幕截图。② 不要用
  SetForegroundWindow——会被系统前台锁静默拒绝（截到别的窗口），用 TOPMOST 置顶。
- **SunnyUI 布局坑**：UIPanel 嵌套 UIPanel 时子控件定位可能偏移——**纯背景容器（工具条/状态条/预设条/
  中间白色层）一律用原生 Panel**，条内 SunnyUI 控件（UIButton/UILabel/UIComboBox）自绘不受父容器影响；
  SunnyUI 控件进 UIAutomation 树不全，控件定位一律用 Win32 EnumChildWindows。
- **条件显示容器（Visible 切换）的布局时序**：Visible=false 期间不参与 Dock 布局，BuildLayout 早期对
  其子控件的定位是错的且 Resize 补偿不保证触发——**每次 Visible=true 后必须显式重排一次**
  （见 MainForm.UpdateBrandCombo 末尾的 LayoutPresetBar 调用）。



## 构建命令

```powershell
# 主库（net472 老式 csproj，MSBuild）——在仓库根执行：
& "D:\Program Files\Microsoft Visual Studio\18\Enterprise\MSBuild\Current\Bin\MSBuild.exe" `
  Kaleidoscope/Kaleidoscope.csproj /p:Configuration=Debug /p:Platform=AnyCPU /t:Build /nologo /v:m /m
# UI 库（net8.0-windows SDK 风格，dotnet build 即可）：
dotnet build Kaleidoscope.UI/Kaleidoscope.UI.csproj --nologo
```

- 主库成功标准：输出 `Kaleidoscope -> ...\bin\Debug\Kaleidoscope.dll` 且无 error。
- UI 库成功标准：输出 `Kaleidoscope.UI -> ...\bin\Debug\net8.0-windows\Kaleidoscope.UI.dll`
  且 0 警告 0 错误（宿主按 bin\Debug\net8.0-windows\ HintPath 直引，输出路径变了的
  话宿主 HintPath 同批改）。
- Demo 测试台同理（引用 Kaleidoscope bin 输出）：`Demo/KaleidoscopeDemo.csproj` 构建后再跑 `Demo\bin\Debug\KaleidoscopeDemo.exe`。
- 可视化配置编辑器同理：`ConfigEditor/KaleidoscopeConfigEditor.csproj` 构建后跑 `ConfigEditor\bin\Debug\KaleidoscopeConfigEditor.exe`（可命令行传 .kcfg 直接打开）。
- 无单元测试框架；以构建通过 + Demo 冒烟测试为验证手段。

## 文档同步（铁律：每次任务收尾自查，不许等提醒）

每轮任务结束前**自查以下三项**（自行判断有无变化，有就同步，没有就确认无需更新）：

1. **`README.md`**：目录结构、接入范式、红线、配置项、授权/安全机制有变化时同步更新——
   新增能力必须同步出现在 README（速查层），细节进 `使用说明.md`；
2. **`使用说明.md`**：面向使用者的配置逐项说明、业务写法、FAQ——行为变更（如文件格式、
   配置方式变化）必须同步修正，**过时的操作指引比没有文档更糟**；
3. **`.gitignore`**：新增运行时产物/机密/本地状态时同步补规则并 `git check-ignore` 验证
   （见铁律 2）。
- **本文件**：新增红线/约定/架构变化时同步更新。
- **`CHANGELOG.md`**（本目录，仓库根版本记录）：改动再小也记（本库虽独立，但改动源自 CommandCenter，需在版本演进中留痕）。
