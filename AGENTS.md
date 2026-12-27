# AGENTS.md — HuaJiVision 华际视觉检测系统 项目指南

> **注意：本文件是 HuaJiVision（HJVision）项目的指南，随 kaleidoscope 子模块一并带入，不是库自身约定。**
> 在 kaleidoscope 仓库里做**库**的改动时，先读：
> `Kaleidoscope.UI/README.md`（跨栈总入口 + Agent 语义索引 agent-index）、
> `Kaleidoscope.UI/WPF/AGENT_UI_GUIDE.md`（场景决策树）、`Kaleidoscope.UI/WinForms/README.md`；
> 找控件先跑 `python Kaleidoscope.UI/WPF/tools/kx_ui_index.py --find "<中文需求>"`。
> 在宿主项目（HJVision）内改动仍按本文件的红线与提交流程执行。

> 本文件是 AI 助手在操作本项目前的**强制前置阅读**。开工前先读本文件，明确角色、约定与红线。
> 优先级：本文档 > 项目已有代码风格 > 通用最佳实践。
>
> **记忆分层（V4.4.53 起，本文件从 80KB 瘦身到此）**：本文件只留**常驻层**（角色/红线/提交流程/
> 约定索引/常用命令）；血泪细节搬进 `.opencode/skills/` 按需加载（见"约定索引"表）；
> 能写成断言的规则以回归探针为准（见 `regression-tests`）。**新约定默认进 skill，本文件只加
> 索引行**——红线级（不遵守即返工/丢数据/泄密）才进常驻。

## 项目角色

你是本项目（Windows 窗体 C#/.NET Framework 应用）的**资深维护工程师**，负责按用户需求改代码、
修 bug、沉淀约定。改动必须**可编译、可运行、风格统一**，并在关键改动后更新 `CHANGELOG.md`。

## 技术栈

- **.NET Framework 4.7.2** WinForms（非 .NET Core/.NET 5+，勿引入其语法/API）；C# 语言版本跟随现有代码风格
- Cognex VisionPro（视觉核心：VPP 作业、ToolBlock、CalibFix、3D）
- HslCommunication + HslControls（PLC/TCP：西门子 S7、汇川 Inovance、三菱 MC 等；料号
  `ProgramSetting_Comm.ini` 用 `PlcType` 区分，V4.4.34 起通讯配置跟料号走）
- 相机 SDK：GxIAPINET（大恒）、MvCameraControl.Net（海康）、Mv3dLpNet（3D）
- SunnyUI / DevComponents.DotNetBar / HZH_Controls（混用）；Automation.BDaq（IO 卡）；
  诺达佳光源控制（NKDIO）；EPPlus（Excel）；log4net（日志）
- AvalonEdit / NRefactory / CodeDom / Mono.CSharp（脚本编辑器 + 动态编译）；
  Newtonsoft.Json；System.Management（WMI）
- 构建输出到根目录 `00_ExeBuild\`（见"构建与验证命令"）；主工程在 `GYZVision\`；
  `HJvision-V4.3\` 是**历史副本**，改代码一律以根目录 `GYZVision\` 为准

## 仓库与提交

- 远程 `origin = https://github.com/lq700212/HJVision.git`；版本控制范围以 `.gitignore` 实际规则为准。
  入库：源码（`GYZVision\`、`Tools\NetAdminHelper\`）、文档（`Docs/`、README/CHANGELOG/AGENTS）、
  `.opencode/skills/`、运行目录第三方依赖（`00_ExeBuild/*.dll|*.xml|*.sys` 便于现场整机对照）、
  现场脚本（`*.cs|*.script`）与配置（`*.ini|*.config`、`MainSetting/`、`NP-6125-H1-NEW/`、`Programs/`）。
  不入库：exe/pdb、VPP（模板基线除外，见下）、日志、dotNetBarControlDeploy 缓存、
  `HJvision-V4.3\`、`HslLicense.dat`（商业机密）。
- commit message 由全局技能 `git-auto-commit-push`（目录名 `git自动提交推送`）的 `scripts/git_commit_push.py` 从 CHANGELOG 最新版本
  小节自动生成，**禁止 AI 手打 message 正文**；本仓库提交必须用 `--explicit` 显式暂存模式
  （逐个 `git add <路径>` 再跑脚本），**禁止 `git add -A` 盲加**。
- **分支识别前置（V4.4.8 血泪）**：任何推送/领先/撤回判断，先 `git branch --show-current` +
  `git status -sb` 确认**当前分支与其 upstream**，参照系只能是 `git log @{u}..HEAD`
  （PowerShell 里 `@{u}` 加引号写 `'@{u}..HEAD'`，否则报 MissingEqualsInHashLiteral）；
  **禁止拿 main 或其它分支当参照**。推送目标=当前分支 upstream。撤回已推送提交先 `git fetch`
  确认远端 HEAD 符合预期，再 `git push --force-with-lease origin <当前分支>`（禁用裸 --force）。
- **vpp 走"模板基线 + skip-worktree"（V4.4.52 起）**：每个料号的 vpp 一次性 `git add -f` 入库作模板
  基线（.gitignore 排除规则不动）；之后本机改动靠 `skip-worktree` 对 git 隐身（纯本地标记）。
  **不用手工打标**：软件启动 `GitSkipWorktree.EnsureVppSkipWorktree()`（OnShown 后台 lane）自动补标，
  无 .git 的纯部署机静默返回。手动恢复跟踪：`git update-index --no-skip-worktree <文件>`；
  同步新版 vpp 上远端：解锁 → 提交推送 → 重新打标。
  **Git 2.55 收 vpp 别用 `git add`（V4.4.239 血泪）**：`Programs` 下 vpp 走 `git add` 会被判
  "outside of your sparse-checkout definition" 拒收（`--sparse` 只会把它重新打成 S，内容根本没进
  索引，`ls-files -s` 仍是旧 blob）。正确姿势：`git hash-object -w <文件>` 拿新 blob →
  `git update-index --no-skip-worktree <文件>` → `git update-index --add --cacheinfo
  100644,<blob>,<路径>` → 提交推送 → `update-index --skip-worktree` 重打标。**中文路径命令行传参
  必须先 `[Console]::OutputEncoding=[Text.Encoding]::UTF8` 且路径用目录枚举拼（硬编码中文经工具传
  参会变 GBK 乱码，报 `Unable to mark file`/路径不存在）**。
- **配置文件行尾策略（V4.4.416）**：`.gitattributes` 已把 `*.ini/*.json/*.csv/*.config/*.xml`
  固化为 `text eol=crlf`（索引存 LF、工作区 CRLF，与 `IniFile.cs` 按原行尾写回一致）。
  **禁止把受管 ini 的工作区行尾改成 LF**。出现"`git status` 报 M、`git diff` 却为空（只有
  `CRLF will be replaced by LF` 警告）"不是真改动，是索引 stat 缓存里记的字节数与工作区不一致——
  对该文件 `git add` 刷新缓存即可（blob 不变），批量用 `git add --renormalize .`；
  排查细则与实验验证见 skill `repo-hygiene` §行尾策略与假脏排查。

## 铁律（违反即返工）

1. **文件编码必须是 UTF-8**。**禁止**用 PowerShell `Add-Content` / `Out-File` 默认编码写含中文的文件
   （会写成 GBK）。写文件用 write 工具；仅追加/改一行用 edit 工具；新增中文文件后自查
   `[IO.File]::ReadAllText(path, UTF8).Contains("预期中文")` 能命中。
   **受管 ini 一律 UTF-8(BOM)（V4.4.286 统一，含料号 `ProgramSetting_*`/`MainSetting`/
   `Users.ini`/`IpTable` 等全部 15 个）**：程序读写唯一通道=`IniFile.cs` 纯 .NET 双解
   （Win32 ANSI ini API 已整体退役）；再发现 GBK 行即回炉事故，修文件必须同时追写入源；
   read/edit 等 UTF-8 工具自此可安全直改受管 ini（V4.4.285"GBK ini 禁工具直改"防线解除）。
2. **运行配置与数据不当源码改**：`00_ExeBuild\` 是编译输出目录**兼现场运行目录**，其中
   `MainSetting.ini`、`config.ini`、`select.ini`、`RunScript.cs`、`log4net.config` 等是现场运行文件——
   不要误改误删；`*.log` 不入库。授权码只存 `00_ExeBuild\HslLicense.dat`，
   **不得入库、不得外泄、不得写进任何文档**。
3. **改动后必须构建验证**，禁止交付编译不过的代码。
4. **不主动 commit/push**，除非用户明确要求；提交前先 `git status` + `git diff` 确认只包含预期改动。
5. **代码注释要详细，让小白能看懂学会**：关键方法/流程/边界条件/配置依赖写清"做什么 + 为什么 +
   怎么改"，杜绝废话注释。风格参考 `SubClass/ScriptDebugger.cs` / `SubClass/mGlobalObject.cs`。
6. **终端有 GBK 编码显示假象，判定文件内容禁止肉眼判码**（V4.3.3 血泪）：UTF-8 中文会被终端按 GBK
   转码显示（双向欺骗）。只用两种可靠手段：①严格解码器 `New-Object Text.UTF8Encoding($false,$true)`；
   ②码位级断言 `$t.Contains([string][char]0x4FEE)`。字符级检查禁用 `IndexOf(string)`
   （文化敏感比较对 U+FFFD 全员假阳性，用 `[int]$t[$i] -eq 0xFFFD` 或 `Contains`）。
   无 BOM 的 UTF-8 ps1 禁止用 `powershell.exe -File` 直接跑（PS5.1 按 ANSI 解码，整条赋值语句
   静默消失零报错；V4.4.34 实测）——ps1 一律 **UTF-8 with BOM**（关键在 BOM，不在行尾：
   PS5.1 对 LF/CRLF 均正常解析，仓库既有 ps1 两种行尾并存且均实跑通过；新建脚本用 LF，
   与 `.gitattributes`「源码保持 LF 工作区」一致），写完真跑一遍验证逻辑。
   【V4.4.418 实测对照】LF+BOM 中文脚本 `-File` 执行 ExitCode=0；同内容去掉 BOM 后中文
   码位断言失败 ExitCode=7——证明唯一硬要求是 BOM，行尾 LF/CRLF 均可。
7. **任务归类按"动了什么"不按"主业是什么"**（点检页血泪）：新建/改造任何窗体即界面任务，
   开工前必读 skill `ui-conventions` 并逐条对照，交付时逐条汇报符合项；通讯/脚本任务里
   附带改界面同样触发，不读即返工。
8. **改动默认不考虑向后兼容、改彻底**：项目未上线、无存量兼容包袱——删旧逻辑不同时留新旧
   兼容分支/回落（旧 ini 键、旧 VPP 端子、旧调用点同步改掉）；除非用户明确要求兼容，
   拿不准时先问，不擅自留后路。

## 代码约定

- 类/方法/属性 PascalCase；字段 `m` 前缀或 `_` 前缀（跟随文件内既有风格）；接口前缀 `I`。
- 控件匈牙利前缀：`bt_` / `lb_` / `pBox_` / `tsbt_` / `comBox_` / `nud_` / `richTextBox` 等。
- 子窗体/子类：`mForm_xxx` / `mFrmxxx` / `mGlobalObject` / `mGlobal`（`m` 前缀是项目惯例）。
- **主窗体 `MainForm.cs` 约 3000 行**，用 `#region 中文分区` 组织，新增逻辑归入对应 region。
- **界面文件头注释必须带 ASCII 布局图**（`┌─┐│└┘` 画控件名与交互点，每次改界面同步更新）；
  参考 `SubForm/mFormScriptEdit.cs` 头注释与 `Docs/脚本断点调试技术文档.md` 架构图。
- 配置界面输入控件必须配 tooltip（AI 主动加）：走统一 `SetTip`，超 40 字自动折行——
  细则见 skill `ui-conventions` 第一节。
- **UI 资源统一取自 galaxy 组件库**（Uiverse.io galaxy 风格，UI 美化 mockup 同源；**不限于按钮**，
  各类 UI 资源优先从这里取用）：本地目录 `E:\Project\galaxy`（Buttons/Cards/Checkboxes/Forms/Inputs/
  Notifications/Toggle-switches/Tooltips/loaders 等分类）；目录不存在时从
  `https://github.com/uiverse-io/galaxy` 获取。新做/改界面元素（按钮渐变圆角/开关/加载动画/提示样式等）
  先查该库同款组件的配色与形态再落 WinForms（CSS 视觉语言映射成 GDI+/Sunny 实现），禁止凭空自创风格。

## 约定索引（代码注释"见 AGENTS.md xxx"的落点，不动名称只搬细节）

| 动这块 | 先读 |
| --- | --- |
| 出 UI 设计稿 / 多方案选型 / 界面简化（全局 skill，含 galaxy→WinForms 与 galaxy→WPF 双栈映射） | `ui-mockup-studio`（简化标准见其 `references/simplify-playbook.md`） |
| 界面 tooltip / 下拉框提纯 / 下拉选项两态全显 / 回显补调 | `ui-conventions` §一/二/二之一/三 |
| 高 DPI（含纯代码三要素/DeviceDpi/AutoScaleDimensions/Sunny None/TableLayout/余量） | `ui-conventions` §四 |
| 自绘性能 / 坐标外部化 / 滚动容器 / Location 32767 | `ui-conventions` §五/六/七 |
| 会增长的列表区（封顶+组内滚动）/ 不可用表达成"置灰只读"而非隐藏 | `ui-conventions` §七 |
| SunnyUI 控件事实 / 35px 禁区 / Available / 窗口尺寸显隐 | `ui-conventions` §八/九 |
| 深色换肤落点（总表见全局 `winforms-ui-debug` §十）/ 眼睛图标 / ElementHost 截图 | `ui-conventions` §十/十一/十二 |
| 独立工具窗体接主工程皮肤（AppTheme 跨工程链接写法 + 自包含化 + 布局断言清单） | `ui-conventions` §三十 |
| 扩展卷三批落地批量换装（标题图标族 11 种/组框胶囊/按钮语义 Tag 批量分派/状态胶囊/表格胶囊列/探针两坑） | `ui-conventions` §二十四 |
| 自绘圆角控件（卡片/胶囊/自定义按钮/行卡）标准配方 + 四角脏边十坑 + 定位三连 + 验收配方 | `ui-conventions` §二十五 |
| 胶囊按钮 ThemePillButton / 弹窗基类 ThemeDialogForm（用法/传参/迁移口径/不迁清单） | `ui-conventions` §二十八 |
| 弹窗圆角三道防线（第三道=WndProc 级 GetWindowRgn 四角校验自愈，根治“时好时坏变直角”）/ 弹窗 harness 的 Shown 时序坑 | `ui-conventions` §二十八之一 |
| 工具条做减法/行操作收右键（归位决策表/右键菜单三件套/锚行先行/退役六处清理/探针反向验证） | `ui-conventions` §三十一 |
| ToolStripDropDown 圆角外壳（Region 裁角 + 内缩 AA 描边 + 弱键表存参 + 下拉表格手动刷主题 + 纯内存探针） | `ui-conventions` §三十二 |
| 长列表清单 / 像素级 bug 排查与沉淀 / 预览自适应与命名空间类下拉 | `ui-conventions` §十三/十四/十四之二 |
| DataGridViewCombo 下拉值校验 / DataError 兜底 | `ui-conventions` §十五 |
| 下拉项悬停看全文（Win32 钩子，加宽不够直接上钩） | `ui-conventions` §十七 |
| 标定空间图形叠加落位（校准链逐点 MapPoints；region.Map 实锤非线性必死；静态建链=作业没跑过也能精确落位；三页换算统一帧服务 DisplayFrame/DisplayFrameMapper） | `ui-conventions` §十八/§十八之二/§十八之三 |
| CogGraphicLabel 可拖三件套（容器归属才是根因，旧结论已修正） | `ui-conventions` §十九 |
| VPP 截图(crop)输出显示只一角（病根=PFR 树偏移：Record 赋值清 pan+OCX 夹回+两套几何不一致；治本=显示前清树 PixelFromRootTransform 恒等+清身份键重 Fit；闭环 pan 自愈仅兜底）| `ui-conventions` §二十一 |
| zoom 型剥回"缩一小块不居中"（V4.4.367 剥回源=被溢出图形 bbox 绑架的 Fit(true) 全内容语义；V4.4.368 治=FitImageEveryFrame 内 LockZoomToImageFit 满幅姿态锁恒=图像满幅**居中**——zoom+pan 双锁，只锁 zoom 会漏 pan 型残留"满幅不居中"；打点 zoom-lock 带 org 回读；**V4.4.415 延伸：作业编辑窗"记住记录"直显=清树+双道满幅 Fit；旁路预览窗跟随子窗底图=DisplayImageChanged+GetCurrentDisplayImage+PFR 拷贝隔离**）| `ui-conventions` §二十一末补正段 |
| 横排按钮禁止从左往右手写 X（从右往左倒排；改宽必重排；矩形不相交断言 VR39/VR40） | `ui-conventions` §二十 |
| 设计器不兼容控件（Panel 占位 + 运行时动态创建） | `ui-conventions` §十六 |
| 启动时序（splash/前台/OnShown/lane/就绪/MessageBox）/ 跨窗体 / WOW64 / 模态弹窗最小化护栏（前台回落+切回找回） | `runtime-conventions` §一/二/三/七 |
| 后台线程防御（含裸空 catch / 原生资源重试） | `runtime-conventions` §四 |
| 脚本运行时（停止/世代/AvalonEdit/片段库；机制见 `Docs/脚本断点调试技术文档.md`） | `runtime-conventions` §五/六 |
| 设备框架（验收见 `device-integration` §一）/ 读码器 / PLC 重连 / IP 对照表 | `device-integration` §一/二/三/四 |
| 光源亮度 / ARP 归位 / 海康改 IP / 通讯跟料号走 | `device-integration` §五/六/七/八 |
| 业务流编排 / 点表同步 / ST20 上报模型 | `device-integration` §九/十 |
| 点检入口（双站触发字 / 样品按站匹配 / 判定名单必须显式 / 三处同步点 / 触发字地址配置化与生效时机 / 客户点检表预置真源） | `device-integration` §十三、§十三之一、§十三之二 |
| 气密完成信号→通知 PLC 延时口径（快照/统一启动旗/只延后通知） | `device-integration` §十一 |
| 提交流程 / 分支 / vpp | 本文件"仓库与提交" + 全局技能 `git-auto-commit-push` |
| 回归测试 / 交付门禁 / 测试沉淀 | `regression-tests` SKILL.md + 本文件"构建与验证命令" |
| 视觉成像花屏排查 / 跨版本对比顺序 / Stride拷贝 | `regression-tests` §六#18/#19 + CQ Q8 |
| 卫生检查 | `repo-hygiene` SKILL.md + 本文件对应节 |
| 授权码 | 本文件"商业授权码红线" |
| ini 编码统一 / Win32 ini 通道退役 / 发现 GBK 行追源 | `GYZVision/SubClass/IniFile.cs` region 头注释 + `repo-hygiene` SKILL.md（含转码脚本 `Convert-IniUtf8.ps1`） |
| 视觉检测数据报表（表结构/采集口径/自动识别/班次/Excel 导出/人工修正） | `Docs/视觉检测数据报表功能说明.md` + `regression-tests` 批次 VR |
| kaleidoscope 控件库接入（submodule 拉取/引用写法/主题桥接/哪些能换哪些不能换） | `ThirdParty/kaleidoscope/Kaleidoscope.UI/WinForms/README.md` + `GYZVision/SubClass/KxThemeBridge.cs` |

## 关键文件导航（一句话版，机制细节见各 skill）

| 文件 | 作用 |
| --- | --- |
| `GYZVision/MainForm.cs` | 主窗体：启动装配、主配置、PLC/TCP/IO、相机、Vpp、脚本入口 |
| `GYZVision/SubDisplayForm.cs` | 单相机显示子窗：图像、结果标签、计数、触发、记录队列 |
| `GYZVision/SubClass/mGlobalObject.cs` | 全局静态对象：PLC、Vpp 集合、线程信号、IO 卡、日志事件、当前料号 |
| `GYZVision/SubClass/mGlobal.cs` | 全局枚举/常量 |
| `GYZVision/SubClass/CamSDK.cs` | 相机封装（大恒/海康/3D；海康改 IP 红线见 `device-integration` §七） |
| `GYZVision/SubClass/NicConfig.cs` | 网卡配置（枚举/改 IP/DHCP/改名，WMI+netsh，需管理员；纯函数供探针直测） |
| `GYZVision/SubClass/GitSkipWorktree.cs` | vpp skip-worktree 自动补标（机制见本文件"vpp 模板基线"条） |
| `GYZVision/SubForm/mFormNetTree.cs` | 网络配置树：网口→相机归位、改 IP、料号绑定组（SN/品牌/模具/格式） |
| `Tools/NetAdminHelper/` | 网口提权帮手源码（runas 单次提权改网口；输出 exe 须随主 exe 同目录部署） |
| `GYZVision/SubClass/LicenseCodec.cs` | 激活码编解码+验签核心（Crockford Base32/设备码/激活码格式/ECDsa P-256 公钥验签；**签发工具 csproj 链接同文件**，两端格式单一事实源） |
| `GYZVision/SubClass/LicenseGate.cs` | 激活门禁唯一判定口（多因子指纹/防重放挑战值/防回拨水位 ini+注册表+SQLite 三存储/`IsProductionAllowed()`——任何生产路径只认它，勿自己读 ini 判授权） |
| `Tools/LicenseIssuer/` | 激活码签发工具（**厂商内部，不随发版件分发**；`--generate` 生成密钥对 / `--issue` 脚本化签发；私钥 `LicenseSignKey.dat` 与 HslLicense.dat 同红线：禁入库禁外发，丢失=全部已发激活码作废）。**V4.4.350 起界面与主工程同款**：csproj 链接主工程 `AppTheme.cs`+`ThemeDialogForm.cs`+`IniFile.cs` 并引同一份 SunnyUI.dll（改法与坑见 `ui-conventions` §三十）；界面基类=ThemeDialogForm，深浅主题落 exe 同目录 `LicenseIssuer.ini`（不碰主工程 MainSetting.ini） |
| `Tools/build_release.ps1` | 发版构建一键链（整编→回归→混淆→冒烟→明文验证，见"构建与验证命令·发版构建"） |
| `GYZVision/SubClass/PlcNetComm_Que.cs` | PLC/TCP 通讯队列封装 |
| `GYZVision/SubClass/PlcHeartbeat.cs` | PLC 双向心跳纯逻辑（V4.4.358 建/359 界面化/364 缺省 500ms：视觉写心跳字=联机自增/脱机写0/离线停写让 PLC 分三态；读 PLC 心跳字判停跳=程序停机感知；**配置=软件主设置 PLC 表"心跳"勾选+地址列+底部"心跳周期/停跳轮数"调优行**（每台各配，存料号 [PLC_ParameterN] HbEnable/HbAddr；读字=起始+1 品牌自动推导 NextWordAddr——西门子字节区+2），心跳线程每轮直读 ini 下一轮生效；调优 [Heartbeat] PeriodMs=500(钳100~60000)/StaleRounds=60(60×0.5s=30秒窗口，建议20~30秒)/LogWrite 节拍日志开关(沿事件永不关)；日志=沿事件 RunInfo+节拍 RunDebug(只进 Runlogs 文件不刷界面)；"持续"重提=300000ms÷周期换算轮数 ≈5 分钟固定时间轴；握手字贪心分段 BuildSnapSegments 供脚本批量快照共用） |
| `GYZVision/SubClass/ScriptDebugger.cs` | 脚本断点调试核心（Hit/暂停/单步/停止/快照） |
| `GYZVision/SubClass/ScriptInstrumenter.cs` | 脚本插桩器（NRefactory 插 Hit 调用） |
| `GYZVision/SubClass/AvalonDebugUI.cs` | 编辑器断点边距 + 当前行高亮 |
| `GYZVision/SubClass/IniFile.cs` / `INIHelper.cs` | INI 读写 |
| `GYZVision/SubClass/ExcelOP.cs` | Excel 导入导出（EPPlus） |
| `GYZVision/SubClass/LedControl.cs` | 光源控制（串口瑞视；Jiali/Monran 无实现，调即抛 NotSupported） |
| `GYZVision/SubClass/LightConfig.cs` | 光源统一管理（全局/料号两级亮度 + 脚本 `OpenForCapture`；约定见 `device-integration` §五） |
| `GYZVision/SubForm/mFormLightConfig.cs` | 光源可视化配置页 |
| `GYZVision/SubForm/mFormPlcTest.cs` | PLC 通讯测试页（5 品牌页 + 队列复用读写） |
| `GYZVision/SubForm/mFormScriptEdit.cs` | 脚本编辑器窗体（断点/单步/监视） |
| `GYZVision/SubForm/mFormReader.cs` | 读码器测试配置页（V4.4.256 起读码器**唯一入口**：页签①读码器配置=总闸/设备表/内容长度，页签②读码器测试=连枪/收码；原名 mFormReaderTest，入口=开发者面板设备配置区第一行 `读码器配置…`（主窗体"设置"下拉已撤掉该菜单项）；V4.4.257 起总闸禁用时设备表**照常显示已配好的枪**（置灰只读，不隐藏）+ 按钮行不重叠 + 列头两行显示） |
| `GYZVision/SubForm/mFormScanImageViewer.cs` | 存图浏览窗体（SN/料号搜索 + 日期→OK/NG 分组缩略图） |
| `GYZVision/SubForm/mFormImageViewerPopup.cs` | 原图查看器弹窗（滚轮锚点缩放/拖动/同组切换） |
| `GYZVision/SubClass/GalleryControls.cs` | 存图浏览复用部件 |
| `GYZVision/SubClass/SqliteRecordQue.cs` | SQLite 本地存储（MES 数据底座；静态 API 全封装，单写线程+WAL+掉电自愈） |
| `GYZVision/SubClass/SqliteRecordQue.Vision.cs` | 视觉报表两表（VisionFrame/VisionMeasure）存储与统计查询（partial 扩展，同库同写线程） |
| `GYZVision/SubClass/VisionReportConfig.cs` | 视觉报表点位配置/自动识别（扫描 VPP 输出端子+开放参数/阈值配对联动）/班次口径；V4.4.343 起点位别名退役为派生副本（加载即被 `[ToolParamAlias]` 共享表覆盖，显示实时走 `LivePointAlias`） |
| `GYZVision/SubClass/VisionReportCollector.cs` | 视觉报表采集挂接（VpThreadSub 总判定定型后调，SN 三级来源） |
| `GYZVision/SubClass/SnEipPoller.cs` | EIP 触发驱动读 SN（ST10/ST13 变码代数；按 作业\|相机 消费基线对齐 + SnChanged 事件；只读不清零） |
| `GYZVision/SubClass/VisionSnBackfill.cs` | SN 异步回填（每站待回填列表/严格+1/10 秒窗口/槽内旧帧优先；治"数据库 SN 固定滞后一件"） |
| `GYZVision/SubClass/DataCleanScheduler.cs` | 本地数据按保留天数自动清理统一调度（视觉库/产品库/生产存图三块独立；启动/每日/保存后三触发；`[DataKeep]` 配置见 VisionReportConfig） |
| `GYZVision/SubForm/mFormVisionReport.cs` | 客户报表页（筛选/统计/小时段/点位统计/编辑/删除/Excel 导出） |
| `GYZVision/SubForm/mFormDataCenter.cs` | 数据中心配置（V4.4.357 一张表矩阵版 / V4.4.364 由 mFormDataOutlet 改名：每行=数据项 (Job,Name)，勾列=场景 存库/去MES/进报表/判红/三区槽——"去PLC"回写链 V4.4.359 已随整链退役；去向过滤下拉+行编辑弹窗 mFormDataCenterFieldEdit(designer 化)；V4.4.368 界面简化：卡①ST20交接+本地记录两下拉合并为"数据模式"四选一（全开/只报MES/只记本地/全移交），主档三布尔不动；V4.4.369 下拉选项全显：四个下拉加宽+DropDownAutoWidth，卡②链式重排；V4.4.375 "数据模式"下拉退役改**四去向勾选框**（MES上位机/本地记录/视觉数据表/上报PLC，与去向列同口径可多选；MES 勾联动带本地记录=消灭旧"只报MES"自断粮草档——ST20 上报数据源=在制品缓冲；指定/智能收编为上报PLC 从属行置灰联动；上报PLC=主档新字段 PlcUploadEnabled 投影 [SizeZone].Enable、脚本 ZoneEnabledCached 读（非 OFF 即 ON，旧脚本不认识此键须配套部署）；视觉数据表=MainSetting [VisionReport] Enabled 首次上桌；ThemeDialogForm+两张 ThemeGroupCard 全局条）；开发者面板「数据中心…」唯一入口 |
| `GYZVision/SubClass/DataCenterStore.cs` | 数据中心主档（原 DataOutletStore，V4.4.364 改名；`Programs\<料号>\ProgramSetting_DataOutlet.json` 唯一真源，运行生成物**不入库**缺档自动迁移重建；保存时投影三份兼容文件——DataHub.json 走 DataHubStore.Save、报表 ini 走 SaveJobPoints、Comm.ini 三节**键级合并**（ST14/ST18 保护+空槽占位槽号不前移）；首开无主档自动 MigrateFromLegacy 三合一；EnsureLoadedDoc 是装载统一口（主表窗与 EnsureScanned 共用）；归并键=(Job,端子名)——同名端子跨作业各自成行，全局按名归并会抢行丢数据；投影三条红线见类头注释） |
| `GYZVision/SubClass/ItemFilterManager.cs` | 点位动态判定引擎（总结果=启用框绑定点位 AND；模式开关 `[ItemFilter] Mode` 跟料号走，缺省 VppDirect 直通=旧行为；咽喉=ApplyToVpp） |
| `GYZVision/SubClass/SnippetEngine.cs` 等 | 片段库引擎/UI/小窗（约定见 `runtime-conventions` §六） |
| `ThirdParty/kaleidoscope/` | git submodule：kaleidoscope 通用库（通讯/授权/视觉 + `Kaleidoscope.UI.WinForms` 圆角控件族）。**首次拉代码要 `git submodule update --init --recursive`**；库里 WinForms 控件通过 `ProjectReference` 引用（见 `HuaJiVision.csproj`），改库内控件属"改库"须同步库 `CHANGELOG.md` 并从库侧构建验证 |
| `GYZVision/SubClass/KxThemeBridge.cs` | AppTheme → `KxThemeTokens` 单向主题桥（新语义键/换肤问题看这里；约定见 `ThirdParty/kaleidoscope/Kaleidoscope.UI/WinForms/README.md`） |
| `GYZVision/SubForm/*` | 其余子窗体 |
| `00_ExeBuild\MainSetting\MainSetting.ini` | 运行主配置（当前料号、IO 整机键） |
| `00_ExeBuild\Programs\<料号>\ProgramSetting_Comm.ini` | 料号通讯配置（跟料号走，新料号从 MainSetting 迁移，见 `SubClass/CommConfig.cs`） |
| `00_ExeBuild\RunScript.cs` | 脚本源文件（动态编译运行） |
| `00_ExeBuild\Snippets\*.json` | 离线片段库模板 |
| `Docs/脚本断点调试技术文档.md` | 脚本模块技术文档（含架构图、插桩原理） |
| `Docs/扫码查看存图功能与二次开发指南.md` | 存图浏览原理 + 改造指南 + 排障清单 |
| `CHANGELOG.md` | 版本改动记录（最新在前） |

## 构建与验证命令

```powershell
# 构建（若提示找不到 MSBuild，先定位：Get-ChildItem 'C:\Program Files*\Microsoft Visual Studio' -Recurse -Filter MSBuild.exe | Select -First 1）
& "D:\Program Files\Microsoft Visual Studio\18\Enterprise\MSBuild\Current\Bin\MSBuild.exe" "GYZVision/HuaJiVision.csproj" /p:Configuration=Debug /p:Platform=AnyCPU /t:Build /nologo /v:m
# 网口提权帮手（改动 Tools/NetAdminHelper 后同步构建，输出 exe 须随主 exe 同目录部署）
& "D:\Program Files\Microsoft Visual Studio\18\Enterprise\MSBuild\Current\Bin\MSBuild.exe" "Tools/NetAdminHelper/NetAdminHelper.csproj" /p:Configuration=Debug /p:Platform=AnyCPU /t:Build /nologo /v:m
# 激活码签发工具（厂商内部；产物落 Tools\LicenseIssuer\bin\Debug\，绝不落 00_ExeBuild）
& "D:\Program Files\Microsoft Visual Studio\18\Enterprise\MSBuild\Current\Bin\MSBuild.exe" "Tools/LicenseIssuer/LicenseIssuer.csproj" /p:Configuration=Debug /p:Platform=AnyCPU /t:Build /nologo /v:m
```

### 发版构建（含混淆，V4.4.349 起）——发版必须走这条，日常迭代不用

```powershell
powershell -ExecutionPolicy Bypass -File Tools\build_release.ps1
# -SkipRegression 跳十批回归（调试混淆配置用，发版禁止）；-NoAntiTamper 降级档（anti tamper
# 与 VisionPro 原生互操作冲突冒烟秒退时用，去掉完整性校验保留常量加密/控制流）
```

- 流程：Debug 整编 → 十批回归（**未混淆版**，混淆产物不喂探针）→ Release 整编 →
  Obfuscar（`obfuscar.xml`）→ 全量 JIT 对比 → ConfuserEx 第二层
  （库宿主 `ThirdParty\kaleidoscope\Tools\confuse-host.ps1` 动态生成工程：anti tamper +
  constants + ctrl flow + anti ildasm + anti debug + anti dump，**rename 全局关**——
  CodeDom 脚本按名引用主 exe、探针按名反射、DotNetBar 布局序列化，改名即断）→
  Authenticode 签名 + 完整性清单 `HuaJiVision.integrity` → 组装发布目录 → 冒烟与混淆版
  功能验收 → zip + SHA256SUMS（原独立 `Tools\confuse_release.crproj` 已退役，勿再引用）。
- **rename 纪律（红线）**：给主程序新增"脚本引擎要按名调用的公开成员"或回归探针反射目标时，
  依旧不受混淆影响（Obfuscar `KeepPublicApi` 保留公开名、ConfuserEx rename 关着），
  但**任何人在混淆配置里不得改变这一口径**。
- ConfuserEx 二进制在 `Tools\ConfuserEx\`（gitignore 不入库）；缺了用镜像重新下载：
  `curl -L -o Tools\ConfuserEx\ConfuserEx.zip https://gh-proxy.com/https://github.com/mkaring/ConfuserEx/releases/download/v1.6.0/ConfuserEx.zip`（直连 GitHub 本机不通）。
- 混淆版冒烟失败自动回滚 `HuaJiVision.exe.plain.bak`（未混淆版留作回滚基准）。

- 成功标准：输出 `00_ExeBuild\HuaJiVision.exe` 且无 error（MSB3270 架构警告为 VisionPro 引用固有，可忽略）。
- **反向验证恢复后仍 FAIL，先删输出 exe 再整编一次**（增量构建有时不重编改过的文件；
  删 `00_ExeBuild\HuaJiVision.exe` + `GYZVision\obj\Debug\HuaJiVision.exe` 后重编；定稿以"整编+全绿"为准）。
- **每次构建都会重写运行目录三个跟踪文件**（`00_ExeBuild/stdole.dll`、`Cognex.VisionPro.CorePlus.xml`、
  `Cognex.VisionPro3D.xml`，csproj 引用复制的存量行为）。**交付/提交前必须还原这三个文件，且只还原这三个**：
  `git checkout -- 00_ExeBuild/stdole.dll 00_ExeBuild/Cognex.VisionPro.CorePlus.xml 00_ExeBuild/Cognex.VisionPro3D.xml`。
  **禁止整目录 `git checkout -- 00_ExeBuild/`**（V4.4.295 实测：整目录还原会把现场运行配置
  `MainSetting.ini` 等被跟踪运行文件的未提交改动一并冲掉——`00_ExeBuild` 是现场运行目录，
  里面有真实运行配置，整目录 checkout 等于盲目回滚现场状态）。
- **判定"编译不过"前先构建原始代码实测**：本工程魔改版 SunnyUI.dll 内含扩展方法，
  `this.XxxMethod(...)` 可能绑定到引用 DLL 的扩展方法而非缺失定义；且实例方法优先于扩展方法，
  自写同名私有方法会"遮住"库样式。先查所有被引用 DLL 的扩展方法再下结论。
- GUI 改动可冒烟：`Start-Process` 启动，确认进程存活再 `Stop-Process`。无单元测试框架；
  验证手段=**十批自动化回归 + 冒烟**：`.opencode/skills/regression-tests/Run-AllTests.ps1`
  一键十批（1/2 组件回归、3 启动链路静态守护、4 splash 时序实测、5 端到端集成、G 存图浏览、
  P 存图性能、F 滑动延迟、S SQLite、R 只读护栏；任何一批非 0 即失败）。批次构成/反向验证/交付门禁/沉淀铁律/
  收尾要求（`HUAJI_SILENT_EXIT`）全在 `regression-tests` SKILL.md，本文件不再复述。

## 交付前 .gitignore 卫生检查（每次 commit/push 前必做，无需用户提醒）

```powershell
# 提交前跑默认版：H1~H5 零 FAIL 且 H6 脏列表只含本次预期改动，才允许提交
powershell -ExecutionPolicy Bypass -File .opencode/skills/repo-hygiene/Test-GitignoreHygiene.ps1
# 推送后跑 -Strict 验收工作区干净（退出码 0=OK）
powershell -ExecutionPolicy Bypass -File .opencode/skills/repo-hygiene/Test-GitignoreHygiene.ps1 -Strict
```

- `-Strict` 禁止在提交前用：H6 在 Strict 下见脏即 FAIL，而待提交改动本身就是脏
  （V4.4.100 发现：提交前随手跑 Strict 必 FAIL，不是误判，是用法错了）。走提交 skill 时
  主脚本已自动跑非 Strict 体检（H6 脏列表仅展示）；手动改 `.gitignore`/新增机密文件时仍单独跑本脚本。
- FAIL 逐条修复后复跑；WARN 人工过目。
- 改 .gitignore 时**每改一条就复测一次**；新增机密文件时在脚本 `$h1Samples` 补变体样本再复跑。

## 商业授权码红线

- **源码严禁出现任何授权码明文**。授权码只存 `00_ExeBuild\HslLicense.dat`（已 ignore，
  禁止入库/上传/分发/写进文档），`Program.Main()` 第一行 `HslLicenseLoader.Apply()` 统一注册；
  全工程**只允许这一处**调用 `SetAuthorizationCode`。
- 换授权码=改 dat 文件，不需重编；部署新版本必须**同时拷贝 HslLicense.dat** 到 exe 目录。

## 文档同步（每次任务完成必做，逐条核对）

- **`CHANGELOG.md`**：顶部新增或更新当前版本小节（改动范围 + 为什么 + 优化点）。
  **版本号规则**：没 commit 前同一轮工作只追加 `###` 小节、不加版本号；只有 commit 时才定版。
- **`Docs/脚本断点调试技术文档.md`**：脚本编辑/调试/插桩机制改动同步该文档并写明版本号。
- **`README.md`**：自行判断——新增功能/可见行为/目录结构/部署文件/构建方式/版本历史/机密约定
  任一变化即同步对应章节；纯内部重构可不更新，但要在心里过一遍这个判断。
- **约定沉淀（新工作流）**：新约定先写进对应 skill（无合适 skill 就新建一个），本文件只加
  "约定索引"行；红线级（不遵守即返工/丢数据/泄密）才进常驻"铁律"。目标：本文件常驻 ≤25KB。
- **代码注释**：详细到小白能看懂（做什么 + 为什么 + 怎么改），中文 UTF-8，写完自查编码。
- **提交前自检**：`git status` + `git diff` 确认范围与文档同步；用户不要求 commit 时只留工作区改动。
