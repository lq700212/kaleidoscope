<div align="center">

# Kaleidoscope

**工业上位机 .NET 设备通讯通用库——换新客户、做新界面时,底层服务一行不改,只写 UI 和业务编排**

![.NET Framework 4.7.2](https://img.shields.io/badge/.NET_Framework-4.7.2-5C2D91?logo=dotnet)
![C# 7.3](https://img.shields.io/badge/C%23-7.3-239120?logo=csharp)
![v1.11.0](https://img.shields.io/badge/版本-v1.11.0-2E7DD1)
![tests 173 passing](https://img.shields.io/badge/测试-173用例回归-3FB950)

从生产级 WinForms 上位机工程持续反哺沉淀的通讯库:PLC(三种模式)+ 基恩士 IV4 相机 + 扫码枪三通道
+ 图片存储 + 九类实验室/产线仪器,一台 `DeviceHub` 门面接完;PLC 三拍握手、半开连接根治、
相机判定即写、存图清理防误删等上百条现场踩坑经验已经内置在库代码里,接入即受益。

</div>

---

## 宿主项目 UI 接入必读（人 + AI Agent 通用）

> **宿主项目写任何界面控件/样式/窗之前，先读 [`Kaleidoscope.UI/README.md`](Kaleidoscope.UI/README.md)
> 的「控件复用索引（按场景查）」节——库内大概率有现成封装，禁止重复造轮子。**
>
> **一条命令先查有没有**（中文需求 → 控件名 + 匹配分 + 卡片路径）：
> `python Kaleidoscope.UI/WPF/tools/kx_ui_index.py --find "<中文需求>"`
> 返回「无命中」才是库里真的没有。全部控件与中文别名见
> [`Kaleidoscope.UI/agent-index/UI_INDEX.md`](Kaleidoscope.UI/agent-index/UI_INDEX.md)，
> 命中后读 `agent-index/cards/<wpf|winforms>/<名字>.md` 拿最小用法。
>
> **先看长相**：[`Kaleidoscope.UI/GALLERY.md`](Kaleidoscope.UI/GALLERY.md) —— 17 张实拍图，
> 弹窗/按钮/状态/输入/卡片/表格/导航/环形图/日期时间/取像舞台，按场景分组。

- 弹窗壳/标题条/三窗钮/导航胶囊/Tab/按钮六档/表单输入/状态胶囊/卡片/KPI/表格/标签/开关/转换器
  全有现成控件与样式键；**库内有对应物直接用，近似形态 `BasedOn` 再造，确无对应物才允许自绘**；
- 自绘纪律：颜色走宿主语义键板（禁写死色值）+ `FocusVisualStyle="{x:Null}"` 清 WPF 默认焦点
  虚线框（自绘观感"很奇怪"的头号元凶）+ 在宿主 AGENTS.md 登记评审是否沉库；
- 本节与库内各文件中的同类路标是给**任何 AI Agent 工具**（Claude Code / Codex / Cursor / ZCode …）
  与人共同看的触发器——工具记忆和宿主仓库文档会随项目/工具更替失效，只有随库走的锚点永远可达。

---

## 快速开始

```powershell
# ① 构建类库（仓库根执行；MSBuild 路径随本机 VS 安装位置调整，
#    依赖在 Kaleidoscope/libs/ 内本地引用，无需 NuGet restore，离线可编译）
msbuild Kaleidoscope/Kaleidoscope.csproj /p:Configuration=Debug /p:Platform=AnyCPU /t:Build /nologo /v:m /m

# ①b 发版构建（/p:Configuration=Release）：自动执行 Tools\obfuscate-release.ps1 用 Obfuscar 2.2.50
#    混淆 Kaleidoscope.Security 并产出 bin\Release\Kaleidoscope.dll（V2.10.12 起，详见“软件授权”节）。
#    首次需联网下载 Obfuscar 到 Tools\obfuscar\（已 gitignore），离线可用 -ObfuscarExe 指定现成工具。
msbuild Kaleidoscope/Kaleidoscope.csproj /p:Configuration=Release /p:Platform=AnyCPU /t:Build /nologo /v:m /m

# ② 构建后运行 Demo 测试台（引用库的 bin 输出；同样是 msbuild 构建 Demo/KaleidoscopeDemo.csproj）
Demo\bin\Debug\KaleidoscopeDemo.exe

# ③ 跑 173 用例一键回归（改任何库代码后、提交前必须全 PASS：PASS=173 FAIL=0）
powershell -File .opencode/skill/acceptance-test/scripts/run-smoke.ps1
```

## 它能做什么

- **七类设备整包（`DeviceHub` 门面）**：PLC、相机、扫码枪、图片存储、气压表、IO 耦合器、送风机，
  一个门面建好、启动、聚合事件、热更、释放全链路封装，新项目只写 UI 和业务编排；
- **PLC 三种模式**：Modbus TCP 从站（被动响应 PLC 主站轮询）、Modbus TCP 主站（主动读写+自动轮询）、
  多品牌主站（三菱/欧姆龙/西门子/汇川协议），配置里一个字段切换，业务代码不变；
- **九类生产工程反哺件**：统一读写队列、TCP/EIP 通用通道、耐压绝缘、气密、柔性供料震动盘、
  激光打码、串口光源、IDMVS 读码器、统一读码抽象——在真实产线多轮迭代验证过的独立服务族；
- **业务流编排（`Flowing`，V1.9.0 起）**：处理线程组调度器 `FlowGroupRunner`——按"硬件独占资源"
  把轮询站拆组并发（同相机/同 ToolBlock 拆两组启动即 fail-fast，绝不带病上线静默串台），
  专属命名线程 + 圈异常隔离 + 健康报告，轮询纪律代码化；
- **状态机引擎原语（`Flowing`，V1.10.0 起）**：实体发号器 `EntityTracker<TKey>`（发号/回收/
  掉电续号三件套 + 外部给号登记 + 值域回绕）、轮询信号源 `PollingSignalSource`（**先整拍换
  快照再统一发边沿**顺序契约的库级固化）、去重执行器 `DedupEffectSink`（期望值去重 + 失败
  不记账下轮补写）、政策源 `PolicySource<T>`（每拍现取勿缓存）——上位机状态机四个通用件
  开箱即用，业务图留在宿主；
- **视觉检测核心（`Vision/Detection`，V1.11.0 起）**：自 YoloDetector 项目沉淀的 YOLO 检测域
  ——ONNX 推理检测器（目标检测 + 姿态 17 点）、RTSP 帧源（断流两层自愈）、检测域接口契约、
  Mat↔SKBitmap 高性能互转、可视化绘制、ROI 框选与 Zoom 坐标换算、日志门面；多目标
  net472/netstandard2.0 跨平台，依赖 vendor 离线编译（详见 `Vision/Detection/README.md`）；
- **配置即数据的工程化体验**：强类型配置 + 内置 `.kcfg` 序列化（零第三方依赖）+ 保存前校验
  + 配置自文档化（新增字段自动出现在说明书里）；
- **配套工具箱**：`Demo/` 接入骨架测试台、`ConfigEditor/` 可视化配置编辑器（自动渲染参数界面
  + 品牌预设一键填充）、`ConnectionMonitor/` 全设备心跳与自动重连；
- **离线可编译**：第三方依赖 DLL 全部随 `libs/` 引用，现场无网络也能构建；
- **模拟通讯**：不接任何真设备也能把 UI 和业务流程跑通（气压表/IO/送风机自动换 Mock 实现，
  随机数据模拟），接真机改回一个布尔开关即可。

## 架构

```mermaid
graph TD
    subgraph Host["业务工程（新客户 / 新界面只写这一层）"]
        UI["业务界面"]
        BIZ["业务协调器"]
    end
    subgraph Lib["Kaleidoscope 库"]
        HUB["DeviceHub 门面：建 / 启 / 事件聚合 / 热更 / 释放"]
        subgraph Svc["Services 层：自持后台线程 + 惰性连接 + 自动重连"]
            PLC["PLC 三模式（从站 / Modbus 主站 / 多品牌）"]
            DEV["相机 / 扫码枪×3 / 气压表 / IO / 送风机"]
            IMG["ImageStore 存图（FTP 监听 + 归档 + 清理）"]
            MON["ConnectionMonitor 心跳探活"]
        end
        CFG["Configuration（.kcfg 序列化 / 校验 / 自文档化）"]
        EXT["生产工程反哺件（独立服务族，不经门面）"]
    end
    BIZ -->|"new DeviceHub + 订阅聚合事件"| HUB
    HUB --> Svc
    CFG -->|"强类型 DeviceHubConfig"| HUB
    BIZ -->|"高频读写 / 仪器编排直接 new"| EXT
```

- **分层不可破坏**：业务层禁止新建 `TcpClient`/串口/连接（服务内部惰性建连 + 自动重连），
  UI 线程禁做网络 IO，事件一律在工作线程触发；
- **统一真相源**：三种 PLC 模式连接状态都聚合为同一指示灯，热更/释放行为一致。

## 仓库结构

```text
kaleidoscope/
├── Kaleidoscope/          # ★ 类库工程（net472；libs/ 本地引用，离线编译）
│   ├── Models/            #   强类型配置模型（每个字段带中文说明元数据）
│   ├── Configuration/     #   .kcfg 序列化 + 保存前校验 + 设备说明书自动导出
│   ├── Services/          #   全部设备通讯服务（含生产工程反哺件）
│   ├── Stores/            #   SQLite 落库引擎（V1.12.0：单写线程/批量事务/WAL/坏库自愈/保险丝/DbMeta kv）
│   ├── Cameras/           #   三品牌工业相机层（V1.12.0：中性帧 KxCamFrame/发现/改IP/大恒+海康2D+海康3D）
│   ├── Flowing/           #   业务流编排（V1.9.0 流组调度 + V1.10.0 状态机原语 EntityTracker 等）
│   ├── Utils/             #   日志出口 / Mock 桥 / 串口识别 / TCP KeepAlive
│   ├── Security/          #   授权体系（V1.8.9 沉库：LicenseCodec/LicenseGate/LicenseBridges；
│   │                      #   V2.11.0 起 KxNative 薄封装 + V2.11.5 增 IntegrityGuard 托管独立验签；LicenseStateIni 已删）
│   └── libs/              #   NModbus / NModbus.Serial / NModbus4 / HslCommunication / System.Data.SQLite(+x64\x86 interop) / 三相机 SDK wrapper
├── Tools/LicenseIssuer/   # 授权签发工具（厂商内部，不随主程序分发；GUI + CLI，单 exe 零 DLL）
├── Vision/                # 视觉检测域（V1.11.0 自 YoloDetector 沉淀）
│   └── Detection/         #   YOLO 检测核心库（多目标 net472/netstandard2.0，dotnet build；
│                          #   检测器/帧源/接口/互转/可视化/ROI/日志，命名空间 YoloDetection）
├── Kaleidoscope.UI/       # ★ 跨平台 UI 控件库总目录（V1.6.0 起按平台拆分，接入见其 README.md）
│   ├── WPF/               #   WPF 复用控件库（V2.0.0 起独立版本线；圆角窗基类 / 骨架与按钮族样式 / 缺省键板）
│   └── WinForms/          #   WinForms 圆角控件族（胶囊按钮/输入框/下拉框/状态胶囊/圆角弹窗）
├── Demo/                  # WinForms 测试台（按标准接入方式写的最小界面，可直接抄骨架）
├── ConfigEditor/          # 可视化配置编辑器（不进库、不启停设备，只产 .kcfg）
├── docs/                  # 设备协议文档（寄存器映射 / 坑点 / 排障）
├── 使用说明.md            # 完整接入手册（配置逐项 / 业务写法 / FAQ）
├── AGENTS.md              # AI / 维护约定（架构约束、注释红线、已知通讯关键点）
└── CHANGELOG.md           # 版本记录（V1.0.0 起全部改动留痕）
```

## 快速接入（DeviceHub · 四步）

```csharp
// ① 构造：传入聚合配置即建好全部服务（惰性连接，不碰网络）
var hub = new DeviceHub(LoadDeviceConfig());

// ② 启动：扫码枪连接 + 心跳监控 + 存图定期清理 + PLC 主站轮询
hub.Start();

// ③ 订阅聚合事件（可选，事件在工作线程触发，UI 订阅方需 Invoke 回 UI 线程）
hub.SerialNumberScanned     += (s, code) => UpdateUi(code);
hub.DeviceConnectionChanged += (s, e) => UpdateStatusLamp(e);
hub.ServicesRebuilt         += (s, e) => RebuildBusinessLayer(hub);

// ④ 关窗释放（固定顺序，各步异常不中断）
hub.Dispose();
```

业务层使用 `hub.Plc` / `hub.PlcMaster` / `hub.PlcMultiBrand` / `hub.Cameras` / `hub.Scanners`
/ `hub.Barometer` / `hub.Io` / `hub.Fan` / `hub.ImageStore`，**不要**自己新建连接。

### 配置读写（库内置，零第三方依赖）

```csharp
var cfg = ConfigSerializer.Load(path);   // 读：文件不存在自动回缺省；缺新版字段自动补默认值
ConfigSerializer.Save(cfg, path);        // 写：UTF-8 无 BOM，中文可直读、可手工编辑
DeviceHubConfigValidator.Validate(cfg);  // 保存前校验：错误必须修、警告建议修
hub.ApplyConfig(cfg);                    // 转手给 DeviceHub
```

没配置文件也不怕：`ConfigSerializer.Load` 读的对象自动回退全部缺省值（开箱即用免手工初始化），
逐项配置说明见 [`使用说明.md`](./使用说明.md)。

### PLC 三种模式

配置里 `DeviceHubConfig.PlcRole` 一个字段决定上位机与 PLC 的关系（默认 `Slave` 兼容老项目）：

| PlcRole | 角色 | 业务层入口 | 关键点 |
| --- | --- | --- | --- |
| `Slave`（默认） | Modbus TCP **从站**，被动响应 PLC 主站轮询 | `hub.Plc` | "请求-结果-复位"三段式握手 |
| `Master` | Modbus TCP **主站**，主动读写 PLC | `hub.PlcMaster` | 启动即自动轮询，断线自愈回传 |
| `MultiBrand` | **多品牌主站**：三菱/欧姆龙/西门子/汇川协议 | `hub.PlcMultiBrand` | 地址填品牌语法，心跳自愈定时器 |

多品牌模式使用 HslCommunication（**商业授权，授权码需自行购买**，经编辑器弹窗输入后
AES 加密存放于 exe 同目录 `hsl.dat`，支持查看/复制/多机共用）；不使用该模式则完全无授权依赖。

### 模拟通讯（无设备也能跑）

配置 `UseMockCommunication = true`：气压表 / IO 耦合器 / 送风机自动换 Mock 实现（随机数据模拟），
UI、业务流程、界面布局全部跑通；接真机改回 `false`，业务代码一行不动。

### 热更（改配置免重启）

```csharp
hub.ApplyConfig(newConfig);
```

库内自动按固定顺序释放旧服务 → 全量重建 → 重新订阅聚合事件 → 触发 `ServicesRebuilt`；
业务方只需在该回调里重建自己的业务协调器。

## 生产工程反哺件（独立服务族）

> 这些服务**不经 `DeviceHub` 门面**——门面专注"换新客户，七类设备整包"；反哺件
> 是在真实生产工程中多轮迭代验证过的能力，适合"生产节拍高频读写 / 仪器测试编排"类业务，
> 宿主工程直接 new 并自管生命周期。

| 服务 | 作用 | 关键设计 |
| --- | --- | --- |
| `PlcNetCommQue` | 多品牌 PLC + 裸 TCP 统一读写队列：常驻消费线程串行执行，读请求结果槽+句柄唤醒（永不死等） | 适合生产节拍高频、多来源、严格顺序；另有静态 `IsPlcConnectedAt(index)` 连接态查询 |
| `TcpChannel` | 通用 TCP / EtherNet-IP 通道（裸收发 / 周期读） | 禁自重连：断线只报事件，重连策略归上层统一管 |
| `DeviceServiceBase` | 全族仪器服务基类（停止旗 / 日志注入 / 节流 / 限时退出 / Mock 短路） | 新仪器服务一律继承它 |
| `HipottestService` | 耐压绝缘/微电阻（SCPI 协议）：完成边沿状态机 + 指纹变化判批 | 经现有连接测试、按需读批 |
| `AirtightService` | 气密测试：IO 经 PLC 或 Modbus 直连双分支、结果邮箱 | 延时通知 + 序号认领 |
| `VibFeederController` | 柔性供料震动盘（Modbus TCP）：断连自愈冷却、纯时长制补料 | 停必验证 |
| `LaserMarkService` + `MarkContentHub` | 激光打码（TCP/串口双传输 + 完成信号判定）+ 打码内容交接中心 | 串口名动态识别 |
| `LedControl` | 串口光源驱动（通道 + 亮度指令） | —— |
| `CodeReaderClient` + `ICodeReader` | 读码器统一抽象：不同品牌读码器归一为"现在给我读一次码" | 换读码设备不改业务代码 |
| `KxSqliteStore` + `KxDbAction` | SQLite 单写线程落库引擎（V1.12.0）：队列/批量事务/WAL/坏库自愈/保险丝/DbMeta kv/补列迁移 | 宿主只注入建表 SQL 与委托动作，公开面壳化零改动 |
| `KxCameraDeviceBase` 三适配器 + `KxCameraDiscovery` + `KxGigEIpAdmin` | 三品牌工业相机层（V1.12.0）：大恒/海康2D/海康3D 采集骨架，帧以中性 DTO `KxCamFrame` 上抛 | 库零 VisionPro 依赖；图像容器包装归宿主桥；全部真机血泪注释随行 |

**宿主桥接**：演示模式短路、日志出口全部走注入桥（`MockBridge` 三委托 / `LogHelper.LogAction`
/ `DeviceServiceBase.LogSink`）——库不依赖任何业务工程；推荐在宿主日志与 Mock 类的静态构造里接线，
进程内首次触碰即生效。

## 软件授权（激活 + 签发，`Security/`，V2.6.0 扩面）

> 一套 ECDsa P-256 签名授权，多产品共用同一把密钥、靠 payload 产品 ID 隔离。
> 主程序侧只有**公钥**（`LicenseCodec.PubKeyB64`）——没有私钥在数学上无法伪造激活码。

| 位置 | 职责 | 随主程序分发 |
| --- | --- | --- |
| `LicenseGate` | 主程序门禁：多因子指纹、era 挑战、验签、防重放、防时钟回拨、五态状态机 | ✅ |
| `LicenseCodec` | 编解码：产品 ID / 设备码 / payload 布局 / Base32 / 公钥验签 | ✅ |
| `IntegrityGuard` | 托管侧独立完整性校验（V2.11.5）：内置完整性公钥验 `integrity.dat` 的 ECDSA P-256 签名 + 文件哈希 + `VERSION`；`VerifyFull`（`Refresh`）与 `VerifyFast`（`CheckFeature`/`IsProductionAllowed`/`TryActivate`，1s 缓存）；Release 缺清单直接失败，Debug 无清单跳过 | ✅ |
| `LicenseIssuerCore` | **签发核心**：设备码 → payload → ECDsa 签名 → 激活码；私钥 DPAPI 保护 | ❌ 厂商内部 |
| `Tools/LicenseIssuer` | 签发工具（GUI + CLI，源码链接上面两个文件，单 exe 零 DLL） | ❌ 厂商内部 |
| `native/KxSecurityNative` | 原生授权核（纯 C++ x64 DLL，序号 1..24：授权/指纹/验签/状态机/水位/完整性/反调试 + 协议核心与令牌消费） | ✅ 运行时必须 |
| `Tools/{build-native,obfuscate-host,confuse-host,make-integrity,harden-release,IntegritySigner}` | 宿主加固工具链：native 构建 / Obfuscar / ConfuserEx 第二层 / 完整性清单（支持独立公钥与 VERSION 行）/ 一键加固与 `IntegritySigner keygen` 独立密钥生成 | ❌ 构建期工具 |

### 主程序接入（四步）

```csharp
// ① 指定产品身份（多产品共库必做，否则默认按 HuaJiVision 判定）
LicenseGate.HostProductId = LicenseCodec.ProductIrisVision;    // 0x4952，设备码前缀 IRIS-
LicenseGate.RegRootOverride = @"Software\你的产品\License";     // 防回拨水位注册表根
LicenseGate.BuiltOnOverride = "2026-12-01 00:00";              // 构建日期水位下限

// ② 启动：后台预热指纹（WMI 几百毫秒），再重算一次状态
Task.Run(() => LicenseGate.Warmup());
LicenseGate.Refresh();

// ③ 生产路径一律只认这一个判据（Mock 短路已内置）
if (!LicenseGate.IsProductionAllowed()) { /* 置灰需授权的入口，勿自己读 ini 判断 */ }

// ④ 激活窗：展示设备码 → 收码激活
string fp8, err;
LicenseGate.TryGetFingerprint(out fp8, out err);
string deviceCode = LicenseCodec.BuildDeviceCode(fp8, LicenseGate.NewChallenge());
string failReason = LicenseGate.TryActivate(userInputCode, LicenseGate.NewChallenge());  // null=成功
```

- **设备码在同一个 30 天档内恒定**（era 挑战）：窗口重开 / 软件重启不用重新抄码；跨档后旧激活码
  自动失效，提示客户重新抄码。设备码同时是防重放凭据，别在公开渠道贴。
- **授权状态独立文件**：部署升级后需重新激活一次；测试时用 `LicenseGate.StateIniPathOverride`
  指到沙箱临时目录，不碰真机授权记录。
- **Debug 构建兜底**：`#if DEBUG` 下无有效授权时按 exe 编译时间自动给内存态试用（重编即续期），
  Release 编译期整段剥除；回归探针用 `KX_DEV_LICENSE=0` 关闭兜底跑真实状态机。
- 换宿主接入只需覆盖上面几个字段 + 回填公钥，判定链/状态机零改动。

### 签发工具（厂商内部）

```text
ThirdParty/kaleidoscope/Tools/LicenseIssuer/
  LicenseIssuer.csproj      # 源码链接库内 LicenseCodec + LicenseIssuerCore（单 exe、零 DLL、零 SunnyUI）
  Program.cs                # GUI / --issue / --generate / --status / --protect / --export-key / --import-key
  IssuerForm.cs             # 粘贴设备码 → 实时解析 → 选永久/试用 → 生成/复制激活码
```

- **私钥文件 `LicenseSignKey.dat`** = 全部激活码的信任根：**绝不入库、绝不随部署包分发**；
  丢失 = 无法再续签（已发出的码仍有效）。`.gitignore` 已忽略。
- 默认 **DPAPI(CurrentUser) 保护**：文件拷到别的 Windows 用户/机器解不开；旧明文私钥可用
  `--protect` 原地升级。备份/迁移用 `--export-key`（明文导出，须离线保管、用完即删）。
- **防破解边界（诚实声明）**：主程序只有公钥，无私钥无法伪造激活码；签发工具不随主程序分发、
  不内置私钥。主程序侧防"重打包绕过验签"由 native 授权核（`integrity.dat` 自校验 + 反调试 + 全导出入口守卫 + 整段 `.text` 比对）、
  托管 `IntegrityGuard` 独立验签（Release 缺清单拒绝）与库 Release 自带 Obfuscar 混淆（下节）+ 宿主可选整包二次混淆/ConfuserEx 共同承担。

### Release 自动混淆（V2.10.12 起，库内自带，宿主免配）

- **触发方式**：`Kaleidoscope` 的 `Release` 构建在 `Build` 完成后自动调
  `Tools\obfuscate-release.ps1`，按 `Tools\obfuscate.xml` 模板用 **Obfuscar 2.2.50** 处理
  `obj\Release\Kaleidoscope.dll` 并写出 `bin\Release\Kaleidoscope.dll`；宿主直接引用
  `bin\$(Configuration)\Kaleidoscope.dll` 即可，无需各自再配混淆。`Debug` 构建**不混淆**
  （保留可读 IL/pdb 与 `#if DEBUG` 开发授权兜底，便于排障）。
- **混淆范围与边界**：
  - 只处理 **`Kaleidoscope.Security`** 命名空间；其余命名空间（Cameras/Configuration/Flowing/
    Infer/Models/Reporting/Services/Stores/Threading/Utils）全部 `SkipNamespace` 原样保留
    （设备/配置/视觉/数据契约涉及反射或序列化，改名会坏宿主行为）。
  - `KeepPublicApi=true` + `HidePrivateApi=true`：**保留 public 类型/成员名**（`LicenseGate`、
    `LicenseCodec`、`LicenseBridges` 等宿主按名引用的 API 不变），隐藏并重命名内部/私有类型、
    方法、属性、事件、字段（如 `KxNative` → `A.a`）；`HideStrings=true` 加密字符串常量
    （`KxSecurityNative.dll`、注册表根、错误提示等不再以明文出现在 IL 里）；`SkipEnums=true`
    避免枚举 `ToString` 破坏；`ReuseNames=false` 不跨类型复用短名。
  - 宿主若需要连 public API 名也隐藏，可在自己的发布链里把 `Kaleidoscope.dll` 与宿主程序集
    放进同一批 Obfuscar 全量改名（如 RFIDPostPro 的整包混淆），与本层混淆可叠加，已实测兼容。
- **工具获取与离线**：脚本优先用 `Tools\obfuscar\2.2.50\Obfuscar.Console.exe`（已 gitignore），
  缺失时从 nuget.org 自动下载 `obfuscar.2.2.50.nupkg` 解压到该目录；离线环境可手工运行
  `powershell -NoProfile -ExecutionPolicy Bypass -File Tools\obfuscate-release.ps1 -ObfuscarExe <路径>`
  （或直接放置工具缓存后正常构建）。需要本机装有 .NET Framework 4.7.2 Targeting Pack
  （引用程序集目录）。
- **幂等与安全阀**：`obj\Release\obfuscate-release.stamp` 记录「plain 输入哈希 + 模板哈希 +
  输出哈希」，三项吻合则增量构建直接跳过、不刷新 `bin` 时间戳（不引发宿主无谓重编译）；
  `-Force` 可强制重混淆，`Clean/Rebuild` 会正常清掉混淆产物并重新生成。混淆产物先在临时目录
  校验通过才覆盖 `bin`——失败（如配置写错把 Security 跳过）直接令构建失败且不污染 `bin`。校验项：
  产物中 `KxSecurityNative.dll`（ASCII + UTF-16LE 双偏移）与 `KxNative` 必须消失；
  `LicenseGate`/`IsProductionAllowed` 公开名必须存在；Release 产物不得含 `KX_DEV_LICENSE`。

```powershell
# 首次初始化（仅全新产品 / 确认泄漏必须换钥时执行；会让已发激活码全部失效）
LicenseIssuer.exe --generate
# 日常签发
LicenseIssuer.exe --issue IRIS-XXXXXXXX-XXXXXXXX-XXXX P          # 永久
LicenseIssuer.exe --issue IRIS-XXXXXXXX-XXXXXXXX-XXXX T 30       # 30 天试用
# 私钥维护
LicenseIssuer.exe --status
LicenseIssuer.exe --protect
LicenseIssuer.exe --export-key D:\backup\signkey.plain           # 离线备份，用完即删
```

产品 ID 现登记：`HuaJiVision=0xFFFF`（HUAJI-）/ `CureLine=0x434C`（CURE-）/ `IrisVision=0x4952`（IRIS-）/
`Rfid=0x5246`（RFID-）/ `AgingTestSystem=0x4154`（AGING-）。新增产品 = `LicenseCodec` 加一个常量 + 前缀 + 展示名，验签链路零改动。

### 本地加固基础设施（V2.11.0 起，库内沉淀，宿主免配）

> 授权核源码、反调试/完整性签名链与配套脚本全部收进本库；宿主只提供自身受保护文件清单和私钥路径。

| 位置 | 作用 |
| --- | --- |
| `Kaleidoscope/Security/IntegrityGuard.cs` | 托管侧独立完整性验签（V2.11.5；**V2.11.7 起 header 与验签公钥改为构建期注入**：宿主 csproj 传 `KxIntegrityHeader`/`KxIntegrityPubKeyB64`/`KxIntegrityInjected=true` → 库 csproj 生成 `KxIntegrityConfig.cs` 并编进本程序集；**不注入时走 `#else` 回落分支**（header = `RFIDPOSTPRO-INTEGRITY-V1`、公钥 = 历史完整性公钥），其它宿主零改动零行为变化），验 `integrity.dat` 签名 + 文件哈希 + `VERSION`；`VerifyFull`（`Refresh`，成功缓存 15~60s 随机窗口）与 `VerifyFast`（`CheckFeature`/`IsProductionAllowed`/`TryActivate`，验签 + 版本 + native 哈希，1s 缓存） |
| `native/KxSecurityNative/` | 通用原生授权核（多产品共用，已含 AgingTestSystem）；常量去明文（编译期 XOR 滚动密钥 + 算术表），`/O2 /GL /LTCG /MT /guard:cf` 无 pdb |
| `Tools/build-native.ps1` | native 三档构建：`-Configuration Debug\|Release`（plain）加 `-ReleaseGuard`（guard 档，启用 `KX_RELEASE_GUARD`：反调试 + `integrity.dat` 验签 + 24 导出入口 `KX_GUARD_CHECK` + 整段 `.text` 比对）；缺省输出 `bin/<Configuration>` 与 `bin/<Configuration>-guard`，互斥锁 + stamp 增量；`-OutDir` 可指定输出 |
| `Tools/IntegritySigner/` | net472 签名 CLI（源码链接 `LicenseCodec.Full.cs` / `LicenseIssuerCore.cs`）：`IntegritySigner.exe <unsigned> <keyFile> <sigOut>`，ECDSA P-256 64 字节 `r|s`（支持 `KXLSK2:` DPAPI 与旧裸 Base64 私钥） |
| `Tools/make-integrity.ps1` | 生成/校验 `integrity.dat`：`-TargetDir -Files <文件名列表> -KeyFile <私钥>` 生成（支持 `-Version` / `-PubKeyB64`）；`-Verify -TargetDir` 复核 |
| `Tools/obfuscate-host.ps1` | **宿主混淆统一入口**（V2.11.1；V2.11.3 加 `-ProjectDir` 约定模式）：替换配置模板占位符（`%IN_PATH%`/`%OUT_PATH%`/`%LOG_FILE%`/`%FRAMEWORK_PATH%`）→ Obfuscar 2.2.50 → 断言「敏感明文消失（ASCII + UTF-16LE 双偏移）/ 契约名保留 / 禁止名不存在」；传 `-ProjectDir <宿主工程根>` 时自动取 `<根>\obfuscar.xml`、`<根>\bin\Release`、`<根>\bin\Obfuscated`（显式 `-Config/-InPath/-OutPath` 优先），并校验模板含 `%IN_PATH%`/`%OUT_PATH%` |
| `Tools/obfuscate-host.template.xml` | **宿主混淆配置模板**（V2.11.3）：4 占位符 + Module 清单示例（宿主 exe + 分层库 `Core`/`Stores`/`Hsl`/`Security`）+ 必保 Skip 规则（JSON 模型 `SkipNamespace`、按 `FullName` 判断的 `SkipType`）+ 不可混淆范围（`Kaleidoscope.UI.WinForms.dll` / 第三方 dll / 原生核）+ `HideStrings=true` 口径；宿主复制到工程根目录改名 `obfuscar.xml`，只改模块名与 Skip |
| `Tools/harden-release.ps1` | 宿主发布链统一入口：自动补入 guard native → 扫描 native 明文 → 断言 `Kaleidoscope.dll` 为库 Release 自动混淆版（无 `KX_DEV_LICENSE`） → 生成签名 `integrity.dat` → 立即 `-Verify`；`-SkipNative`（native 已自行构建并签名，防重编改哈希）/ `-AllowRenamedPublicApi`（宿主全量改名，跳过 `LicenseGate` 正向断言） |

- **`integrity.dat` 格式**（native 固定）：首行 = header（**构建期注入**，各宿主用自己的 header；库默认回落 `RFIDPOSTPRO-INTEGRITY-V1`）；可选一行 `VERSION <版本>`（仅当当前入口 exe 在清单中时与 FileVersion 比对）；每条受保护文件一行
  `<64位hex SHA256>  <相对路径>`（两空格；拒含 `..`/`:` 的路径，允许 `x64\SQLite.Interop.dll` 等子目录）；末尾 `\nSIG <base64>`（ECDSA P-256 64 字节 `r|s`
  覆盖其前全部字节）；至少 1 条有效条目；公钥同时内置在 native 核（`kPubKeyB64`）与托管 `IntegrityGuard.PubKeyB64`。
- **`-ReleaseGuard` 行为**：全部 24 个导出入口（授权管理 + 协议核心 + 自检）直接展开 `KX_GUARD_CHECK`
  （不透明谓词 + `DebuggerDetected` + `EnsureIntegrity`，无集中式 `GuardOk` 单点）；反调试
  `IsDebuggerPresent` / `CheckRemoteDebuggerPresent` / `NtQueryInformationProcess` 7/30/31 / `NtQuerySystemInformation(35)` / `Dr0..3`
  + PEB `BeingDebugged` / `NtGlobalFlag(0x70 调试堆位)` / 已知注入模块 + `integrity.dat` 哈希与签名校验（15~60s 随机缓存、失败不粘滞）；
  `CheckModuleCodeIntact` 对整段 `.text` 做磁盘/内存逐字节比对 + 24 导出/6 关键内部函数入口 32 字节比对（防内存 patch / inline hook）。
  管理类导出失败返回 `KXLIC_ERR_INTEGRITY`(-6)（`KxLicGetState` 输出安全默认、`KxLicGetFingerprint` 清缓冲，`KxLicIsAllowed` 返回 0）；
  `KxLicCheckFeature` 在 `KX_RELEASE_GUARD` 下校验失败走 `SoftFailDelay()`（30s 节流 + 随机 200~800ms 延迟）返回 `-6`；`KxLicSelfCheck` 强制重新校验。
  **普通 Debug/Release 构建不含 native guard**（恒通过、无需 `integrity.dat`），仅发布链使用 guard 档；
  托管 `IntegrityGuard` 在 Release 构建同样要求 `integrity.dat`（见上表）。
- **宿主接入**：
  1. 普通 `dotnet build` 引用库 Release 自动混淆版 `Kaleidoscope.dll`（见上一节），由宿主 csproj 调
     `Tools/build-native.ps1 -Configuration $(Configuration)` 把 plain native 拷到输出目录（供单元测试/开发运行）；
     **Release 构建下托管 `IntegrityGuard` 要求同目录有合法 `integrity.dat`**，本地直接跑无清单的运行目录会被判未授权（开发调试用 Debug，交付走发布链产物）；
  2. 发布链在**最终定稿的已混淆文件**所在目录调
     `Tools/harden-release.ps1 -TargetDir <目录> -Files <受保护文件列表> -KeyFile <宿主私钥路径>`，
     生成并复核 `integrity.dat`；**生成后不得再改受保护文件**；
  3. 宿主业务侧通过 `LicenseGate.IsProductionAllowed()` + `LicenseGate.CheckFeature(featureId)` + `LicenseGate.TryCheckFeatureWithToken(3, ...)` 接入
     （`1=启动采集 2=周期巡检 3=上报发送 4=导出记录 5=保存配置 6=诊断探针`）；`LicenseGate.Refresh()` 先执行托管 `IntegrityGuard.VerifyFull` 再调
     `KxNative.SelfCheck()`，`CheckFeature` / `IsProductionAllowed` / `TryActivate` 先执行 `IntegrityGuard.VerifyFast`（1s 缓存），任一失败强制回到 `NotActivated`。

### 宿主接入混淆发布链（`Tools/obfuscate-host.ps1`）

> 本节写给**发布链要把宿主 exe 与库程序集一起混淆**的宿主。V2.10.12 的「Release 自动混淆」只挂在完整
> `Kaleidoscope.csproj` 上、且只混淆 `Kaleidoscope.Security`；**分层引用宿主**（分别引用
> `Kaleidoscope.Core` / `Stores` / `Security` / `Hsl` 四个 csproj，如 IrisVision）没有库内自动混淆目标，
> 必须由宿主发布链调 `Tools\obfuscate-host.ps1` 把宿主 exe 与所引分层 dll 放进同一批 Obfuscar。

**先分清宿主是哪种引用形状，再决定 Module 清单**：

| 引用形状 | 库里已有保护 | `obfuscar.xml` 的 Module 怎么写 |
| --- | --- | --- |
| **分层引用**（`Core`/`Stores`/`Security`/`Hsl` 四个 csproj 引用） | 无（分层 csproj 不带 Release 混淆目标） | 宿主 exe + 每个实际引用的分层 dll 全部列入同一批；`Core` 必须 `<SkipNamespace name="Kaleidoscope.Models*" />`（JSON 字段名） |
| **完整库引用**（单个 `Kaleidoscope.dll`，`ProjectReference` 完整 `Kaleidoscope.csproj`） | Release 构建自动混淆 `Kaleidoscope.Security`（`KeepPublicApi=true`，见上一节） | 可直接用库自动混淆产物、宿主无需再列 `Kaleidoscope.dll`；若要与宿主 exe 一起全量改名叠加二次保护，再把 `Kaleidoscope.dll` 列入 Module（接 `harden-release.ps1` 时传 `-AllowRenamedPublicApi`） |

**不可混淆范围**（不进 Module，断言通过后由宿主发布脚本原样补拷）：

- `Kaleidoscope.UI.WinForms.dll`：宿主会按控件类型名/命名空间做主题过滤、查找外壳控件等，混淆会破坏约定；
- 第三方 dll（`Newtonsoft.Json` / `NModbus` / `HslCommunication` / `System.Data.SQLite` 等）与原生 `KxSecurityNative.dll`；
- 宿主自己按 `FullName`/类型名字符串判断的类型必须 `<SkipType>` 或 `<SkipNamespace>`；所有 JSON/配置模型命名空间
  （`宿主*.Models*`、`Kaleidoscope.Models*`）必须 `SkipNamespace`（属性名即 JSON 字段名）。

**三步接入（顺序不能反）**：

1. 复制 [`Tools/obfuscate-host.template.xml`](Tools/obfuscate-host.template.xml) 到宿主工程根目录、改名 `obfuscar.xml`，
   按注释改 Module 清单与 Skip 规则。**保留 4 个占位符**（`%IN_PATH%` / `%OUT_PATH%` / `%LOG_FILE%` /
   `%FRAMEWORK_PATH%`），不要写死路径——脚本会按当次实际目录替换。
2. 宿主构建 Release 后，**先只把 Module 列出的程序集混淆到干净的 `bin\Obfuscated`**（推荐约定模式，
   显式传 `-Config` / `-InPath` / `-OutPath` 的旧方式仍完全兼容、可只覆盖其中一项）：

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File <kaleidoscope>\Tools\obfuscate-host.ps1 `
       -ProjectDir <宿主工程根目录> `
       -VerifyPlaintextGone '内部类型A,内部字符串B' -RequireAscii 'YourHost.Models' -ForbidAscii 'KX_DEV_LICENSE'
   ```

   约定模式默认取 `<ProjectDir>\obfuscar.xml`、`<ProjectDir>\bin\Release`、`<ProjectDir>\bin\Obfuscated`；
   脚本对 `OutPath` **顶层全部 `.dll`/`.exe`** 做 ASCII + UTF-16LE（U0/U1 双偏移）字节视图断言：
   `-VerifyPlaintextGone` 必须消失、`-RequireAscii` 必须保留、`-ForbidAscii` 必须不存在。
3. 断言 PASS 后，宿主发布脚本再补拷不在 Module 里的未混淆依赖（`Kaleidoscope.UI.WinForms.dll`、第三方 dll）、
   原生核 `KxSecurityNative.dll`、`x64|x86\SQLite.Interop.dll` 与配置文件。
   **为什么 OutPath 必须先干净**：断言扫的是 `OutPath` 顶层所有 dll/exe，提前把未混淆文件拷进去既可能让
   「明文消失」断言误报，也无法证明混淆真的生效。

**发布前两道硬验证**（改混淆器版本 / 模板 / Skip 规则后必跑）：

- **全量 JIT 探针**：对每个混淆产物程序集 `Assembly.LoadFrom` 后对所有方法调 `RuntimeHelpers.PrepareMethod`，
  要求 `BAD_METHODS=0`。`HideStrings=true` 必须配 Obfuscar **2.2.50**（脚本内置缓存版本）：旧版 2.2.010716
  曾写坏 IL（现场 S7RelayService 连上即崩的事故，参考 IrisVision 的 `tools/Check-ObfuscatedIl.ps1`）。
- **端到端冒烟**：用 mock 或真实链路跑一遍混淆产物（协议握手、授权状态、报表落库、归档等），
  未混淆 Debug/Release 全绿不代表混淆产物能跑。

## 设备对接速览

| 设备 | 通讯方式 | 一句话要点 |
| --- | --- | --- |
| PLC | Modbus TCP 从站 / 主站 / 多品牌 | `PlcRole` 三选一，同一时刻只生效其一 |
| 相机 | 基恩士 IV4 无协议 TCP | 触发 → 判定 → 判定即写 PLC → 图异步归档 |
| 扫码枪 | TCP / 串口 / EtherNet-IP 三通道 | TCP 连上后发触发指令才读码；EIP 保持型数据自动去重 |
| 气压表 | Modbus RTU 主站（RS485→USB） | 串口按关键词 WMI 自动识别，换电脑自动找回 |
| IO 耦合器 | Modbus TCP 主站 | 单点写输出自动"读-改-写"，不踩同寄存器的其他输出 |
| 送风机 | Modbus TCP（非标准端口） | 寄存器映射与命令码全部可配，换厂商改配置不改库 |
| 图片存储 | FTP 目录监听 | 双格式归档 + 按天定期清理 + 防误删防线 |

各设备的寄存器地址、指令协议与百分百细节见 [`docs/通讯接入.md`](docs/通讯接入.md) 与 [`使用说明.md`](./使用说明.md)。

## 推理服务接入（`Infer/`，多协议 + 模型目录发现）

> 换模型 / 换推理框架只改 `InferEndpoint`（协议 + 地址 + 模型名），调用代码零改动。

| 能力 | 入口 | 说明 |
| --- | --- | --- |
| 检测一帧 | `InferClient.DetectAsync(ep, 图, prompts)` | 组 grounding prompt → 协议 transport → `BoxParser`，出 0~1000 归一化框 |
| 探活 | `InferClient.ProbeAsync(ep)` | 各协议 health 端点，2xx 即在线，返回耗时 |
| **模型目录发现** | `InferClient.ListModelsAsync(ep, ct)` | OpenAI 兼容 `GET /v1/models`（vLLM / llama.cpp / LMDeploy / Magpie 反代网关）、Ollama `GET /api/tags`、Anthropic `/v1/models`；回包统一解析为 `InferModelInfo`（id / 展示名 / owner / 图像能力三态），视觉模型自动排前 |

**为什么要有模型目录发现**：接新服务时模型名常是一长串 id（`workbuddy/deepseek-v4.1-flash`、
`Qwen/Qwen3-VL-8B-Instruct`），手抄极易拼错；UI 直接拉列表点选即可，也支撑用户频繁换模型。

**图像能力三态**（`InferModelInfo.ImageSupportKnown`）：Magpie 的 `/v1/models` 会声明
`modalities.input`，可确定是否支持图像；OpenAI 官方 / Ollama 不声明 → 只能标"能力未知"，
**UI 不要误显示成"纯文本"**，否则会把可用模型挡掉。

**协议族**：`OpenAi`（/v1/chat/completions，vLLM / llama.cpp server / LMDeploy / Magpie 反代）/
`Anthropic`（/v1/messages）/ `Ollama`（/api/chat，裸 base64 图）/ `CustomJson`（自研 FastAPI
检测契约，框直出）。失败一律 `Ok=false + Error` 返回，不抛异常，UI 就地提示。

## 后台执行门面（`Threading/KxBackground`，V2.4.8）

> **耗时操作离开 UI 线程的统一出口**。线程池本身用 .NET 内置 `Task.Run`（coreclr 维护，
> 最稳、零依赖）；本门面只补裸 Task 缺的三件事：异常必达、有界并发、UI 封送。

| 场景 | 调用 | 异常语义 |
| --- | --- | --- |
| 纯副作用后台任务（探活/连设备/写文件） | `KxBackground.Run("engine.probe", work)` | 异常送 `ErrorSink`，不静默 |
| 要结果的后台任务 | `await KxBackground.RunAsync<T>("名字", func)` | 异常抛给 await 方 |
| 有界并发（同 key 排队） | `KxBackground.RunBounded("probe", 2, "名字", work)` | 同 Run |
| 后台结果回 UI 绑定 | `KxBackground.Post(() => vm.Refresh())` | 走宿主注入的 `UiPost` |

**宿主接线（启动时一次）**：

```csharp
KxBackground.ErrorSink = (name, ex) => AppLog.Error("后台任务失败：" + name, ex);
KxBackground.UiPost   = action => Dispatcher.BeginInvoke(action);   // WPF；WinForms 用 control.BeginInvoke
```

**红线**：`.GetAwaiter().GetResult()` / `.Wait()` / `.Result` 禁止出现在 UI 线程可达路径——
2026-11-28 AIris 启动假死 30 秒就是同步探活 + 同步 RTSP 握手造成的。

## 通用红线（内置在库行为里，接入方配合遵守）

1. **UI 线程禁做任何耗时操作**：网络/磁盘/模型推理/相机握手/串口等待一律走 `KxBackground`；
2. **事件在工作线程触发**：订阅方操作控件前必须 `Invoke` 回 UI 线程（或用 `KxBackground.Post`）；
3. **图片一律后台解码 + 缩略图**：工业相机原图尺寸较大，直接全尺寸赋值会卡界面；
4. **业务层不补连接管理**：服务已内置惰性建连 + 自动重连 + 节流日志，上层只调公开方法。

## 测试

验收回归用例集固化于 `.opencode/skill/acceptance-test/scripts/`，一键运行、退出码可直接接 CI：

```powershell
powershell -File .opencode/skill/acceptance-test/scripts/run-smoke.ps1
```

- 判据 **`PASS=152 FAIL=0`** 为基线（个别授权用例因无授权环境自动 SKIP，属正常）；
- 失败用例名即定位（组.序号 + 场景描述）；改动库代码后、提交前必须全 PASS。

## 文档导航

| 文档 | 内容 |
| --- | --- |
| [`使用说明.md`](./使用说明.md) | 完整接入手册：配置逐项、业务层写法、HSL 授权、热更、FAQ |
| [`docs/通讯接入.md`](docs/通讯接入.md) | 设备协议文档：寄存器映射、坑点、排障 |
| [`Demo/README.md`](Demo/README.md) | 测试台使用与验收清单 |
| [`Vision/Detection/README.md`](Vision/Detection/README.md) | YOLO 视觉检测核心库接入指南（检测器/帧源/契约/构建） |
| [`ConfigEditor/README.md`](ConfigEditor/README.md) | 可视化配置编辑器说明 |
| [`AGENTS.md`](AGENTS.md) | 维护 / AI 协作约定、已知通讯关键点（现场实测沉淀） |
| [`CHANGELOG.md`](CHANGELOG.md) | 版本记录：每次改动都留痕 |
