# 更新日志

本页面记录 Fink Framework 的版本更新历史。

---

### v1.2.0 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2026-12-27</span>

全框架深度稳定性加固、安全升级与性能优化

- 存档与加密系统升级：AES 加密升级为 v2 信封格式（随机 Salt + 随机 IV + 10,000 次 PBKDF2 + HMAC-SHA256 完整性校验，完整兼容只读解码旧版 v1 密文）；存档读写支持主线程快照密码/数据、后台线程执行 GZip 压缩与 AES 加解密，流式读取 FSV1 文件头避免大存档整包加载与校验，`DataUtil` 使用 `[ThreadStatic]` `JsonSerializer` 保障并发反序列化线程安全；修复目标锁键不一致、历史回档并发/路径、备份轮转早于原子替换及 `AutoSaveHandle` 释放竞态与 `timeScale == 0` 停摆问题。
- 资源加载与生命周期加固：`ResManager` 缓存键改为无字符串拼接的 `ResCacheKey`，新增 `SetPinned` / `IsPinned` / `ClearGeneration` 机制并默认在 `ClearDic(includePinned: false)` 中保留常驻资源（音频内置 Mixer 与活跃 BGM 自动锁定，不再被切场景误卸载）；修复 `http`/`https` 协议头剥离、`file:///` 前导斜杠、协议别名缓存分裂、`ABProvider` 依赖计数膨胀与 `.Preserve()` 缺失、`AddressablesProvider` 句柄回滚与校验，以及 `WebProvider`/`FileProvider` 的 `streamAudio` 时机与 WAV 块解析。
- 核心基础服务修复与零分配优化：`TimerManager` 改用真实经过时间扣减、版本代次校验与独立快照，修复回调内移除/重置导致的死循环与计时漂移；`MonoManager`、`EventManager`、`NewInputManager` 全面改为可复用快照通道并支持重入保护，消除高频 `GetInvocationList()` 分配；`EventAutoBinder` 修复多事件共享 `hasImmediateBound` 漏绑与退出复活单例；`GameObjectPool` 升级为 `LinkedList` + 索引映射实现 O(1) 取出/回收/LRU；`AudioManager` 新增无参 `PauseMusic()` / `ResumeMusic()` 并修复音源父节点与跨场景异步释放；`ScenesManager`、`GizmosDrawer`、`LogUtil`、`LogUI`、`MathUtil`、`TextsUtil`、`ParseUtil`、`PathUtil` 同步补齐边界防护与关闭 Domain Reload 重置。
- UI 系统稳定与提速：拆分 `UIInteractionController` 转场锁与模态计数，修复取消转场导致面板永久不可点击、打开完成前聚焦失败、重入关闭破坏状态机及 `UIRuntimeRootUrpAdapter` Overlay 相机空引用；`UIInputRouter` 正确隔离新旧输入后端并节流缓存 `EventSystem`；`BasePanel` 将 17 次组件树遍历合并为单次遍历；`UITransitionCoordinator` 合并进入/退出过渡执行逻辑；`UISafeArea` 补齐 `Clamp01` 与运行时 `edges` 变更监听；`UIRuntimeDebuggerWindow` 修复 `Hidden` 面板关闭按钮状态与操作后即时刷新。
- 输入系统修复与对齐：修正 `ENABLE_INPUT_SYSTEM` 宏在 `.asmdef` 中被包存在性误覆盖的问题（改用 `HAS_INPUT_SYSTEM_PACKAGE`）；`NewInputManager` 支持空 JSON 覆盖导入、默认克隆 `PlayerInput` 运行时资产、修正非 Button 动作 `Escape` 取消、`ActionMap` 冲突作用域、最后 10ms 取消不再误报超时及零分配 `BindingGroupsOverlap`；`LegacyInputManager` 改用脏标记快照消除每帧 `ToArray()`、修复互换键位加载冲突并补齐 `LegacyInputBinding.IsValid` 枚举合法性校验；统一 `LegacyInputBinding` 命名空间为 `FinkFramework.Runtime.Input.LegacyInput`。
- 数据管线与本地化完善：修复 `DataParseTool` 篡改 `string` 列标点/冒号、遗漏 `uint`/`ulong` 及 `Vector2`/`Vector4` 解析错误；修复 `JsonNetUtility` 程序集扫描与排序、`DataFilesUtil` 清单扩展名与大小写键冲突、`DataExportTool` 严格错误拦截并按表缓存 `FieldInfo[]`；`DataGenTool` 改为无 BOM UTF-8 且移除生成时间戳（内容未变不写盘避免无意义重编译）；`DataCleanTool` 仅清空目录内容保留目录 `.meta`/GUID；本地化系统修复共享任务取消耦合与语言切换回写、`LocalizationPlaceholderValidator` / `LocalizationFormatter` 括号转义对齐、`LocalizationDatabase` / `LocalizationAssetTable` 查表索引优化及多项编辑器 Bug。
- 编辑器工具与工程一致性加固：修复 `FrameworkPackageUpdater` 回调包名比对失效、`DownloadProgressWindow`/`UpdateCheckUtil` 校验与依赖问题、`ProjectStatUtil` 单遍统计与路径匹配、`DataBuildCheckUtil`/`BuildCheckUtil` 误报、`DataToolWindow` 纹理泄漏、`FFEditorStyles` 样式缓存与双皮肤适配、`SettingsAssetEditorUtility` 批量保存及多个配置页/窗口高频 `OnGUI` 缓存；统一 `AssetBundleBackendSettingsAsset.asset` 与 `AddressablesBackendSettingsAsset.asset` 命名并更新 `OverviewProvider` 与过期注释。

PS: 少量行为与迁移说明：① `LegacyInputBinding` 命名空间已统一调整为 `FinkFramework.Runtime.Input.LegacyInput`；② 若旧工程已生成 `AssetBundleBackendSettings.asset` 或 `AddressablesBackendSettings.asset`，请连同 `.meta` 补齐 `Asset` 后缀；③ `NewInputManager.Initialize(PlayerInput)` 默认 `cloneActions = true`，避免误改源 `.inputactions` 资产；④ `ResManager.ClearDic` / `ClearDicAsync` 新增可选参数 `includePinned = false`（默认保留常驻锁定资源）；⑤ 新写入的加密数据使用 AES v2 格式，旧版 v1 数据仍可正常读取。

---

### v1.1.6 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2026-11-16</span>

音频系统完善与模块配置拆分

- 新增 Audio System 配置页，支持自定义 Mixer，并按全局、音乐和音效选择输出分组；下拉选项限定当前 Mixer，音乐和音效输出限定在全局分组及其子分组中。
- 新增框架全局音量控制，统一音乐与音效的 0～1 音量语义；实际音量由全局音量与分类音量相乘，直接控制框架播放器，无需暴露 Mixer 参数，不影响用户的外部播放器。
- 完善异步播放请求失效与资源释放，修复旧请求覆盖新播放、停止后恢复播放及对象池复用音源时的状态残留问题；音源回收前脱离旧父节点，避免随父对象一起销毁。
- 完善 AudioOperation 的失败完成状态、进度和回调异常隔离，修复无效音频配置初始化失败后无法重试的问题，统一音频代码结构与必要注释。
- 按设置页面拆分数据管线、存档、输入、UI、资源后端、音频和本地化配置，由 GlobalSettingsAsset 保存模块引用；默认配置直接平铺在 Settings 目录，数据管线与存档各自维护 AES 配置。
- 统一配置缺失兜底：编辑器打开配置页、运行时访问及打包前自动补建缺失 SO，已有参数与引用直接复用；Player 缺失配置时使用缓存的内存默认值。
- 将音频与本地化模块开关移入各自配置页，关闭时不初始化对应服务、不注册持续监听或加载播放与语言资源；修复运行中重新启用后的音效暂停状态和本地化绑定订阅恢复。
- 将音频打包校验合并到 BuildCheckUtil，在 Framework 构建设置中新增独立的音频配置检查开关，与 editor:// 路径检查分别控制；保留设置页提示和运行时必要校验。

PS: 配置结构调整不保留旧 GlobalSettingsAsset 模块字段的兼容层，调用方需改用相应模块 SO 或 RuntimeLoader。

---

### v1.1.5 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2026-10-16</span>

完善 UI 创建面板的输出配置与预览

- 将输出设置与输出预览拆分为独立板块，集中展示可编辑配置与最终输出结果。
- 输出目录默认读取 UI 配置，支持为本次创建单独修改。
- 新增“跟随 UI 配置”按钮，开启后自动同步并锁定配置，关闭后保留当前值并恢复编辑。
- 支持自定义 Addressables 资源组与 AssetBundle 包名，生成时使用本次设置完成资源注册。
- 保留自定义输出目录及资源注册参数，避免窗口切换焦点或脚本重编译后被覆盖。
- 新增 Resources 加载路径及 AssetBundle 包名与全局配置不一致时的提示。

---

### v1.1.4 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2026-10-15</span>

UI 多来源资源加载与面板生成流程完善

- 新增 UI 面板加载来源配置，支持 Resources、跟随资源后端及自定义模式，默认保持 Resources。
- 支持通过面板类名加载 Addressables 面板，保留 OpenAsync<T>() 等强类型调用方式。
- 分别保存 Resources 与非 Resources 面板生成目录，支持自动注册 Addressables Group、设置 Address 及 AssetBundle 包名。
- 完善同步预加载策略，支持读取 Addressables 的 Allow Sync Load 配置，并优化预加载与打开失败时的错误提示。
- 新增 Addressables 后端不可用提示，保持未安装 Addressables 包时的编译兼容。
- 新增 LogUtil.LogException 接口，支持记录原始异常及关联 Unity 对象。

---

### v1.1.3 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2026-10-14</span>

UI 配置完善与自定义 Canvas 支持

- 新增 Main Canvas 基础配置，支持参考分辨率、缩放模式、屏幕适配、像素对齐及渲染排序等设置。
- 新增自定义 Main Canvas 预制体选项，支持复用已有层节点并自动补齐缺失节点，保留其他子物体。
- 统一 Main Surface 渲染模式判断与 UI Camera 绑定逻辑。
- 新增 Main Canvas 板块独立恢复默认设置按钮。

---

### v1.1.2 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2026-10-12</span>

命名空间修正与叠加场景切换

- 修复输入系统的命名空间混乱问题。
- 修改存档系统中存档管理器的类名，以防止和用户自定义存档管理器命名冲突。
- 新增场景切换管理器叠加场景相关的API。

---

### v1.1.0 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2026-09-20</span>

存档系统与输入系统优化

- 新增 `SaveSlot<T>`，统一槽位存档的加载、保存、判断与备份修复。
- 新增安全加载 API、加载状态和 `SaveLoadException<T>`，避免异常存档被默认数据覆盖。
- 新增 `RepairAsync`；弃用 `CreateSlot`，槽位将在首次成功保存时自动创建。
- 统一全局存档与槽位存档的失败处理语义，并兼容旧版加载 API。
- 重构输入系统的改键、绑定查询、冲突检测与运行时资产管理。
- 新增 `Warning` / `Strict` 两种冲突模式，简化改键调用；绑定持久化继续提供 PlayerPrefs 保底，并建议正式项目使用 Global 存档。

---

### v1.0.0 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2026-09-16</span>

正式版发布：稳定性收敛与工程体验完善

- 计时器系统稳定性提升：修复管理器停止后无法重新启动、无效间隔导致循环异常，以及回调主动移除计时器时的重复回收问题；同时补强回调异常隔离。
- 对象池可靠性增强：完善实例归属追踪与路径规范化，支持对象改名后的安全回收；优化预加载、重复回收、池满复用及外部销毁对象的边界处理。
- 音频资源生命周期优化：补齐同步 / 异步加载失败路径，完善音乐与音效资源引用释放，优化对象池复用音源时的播放状态与资源记录。
- 框架基础设施加固：修复全局配置缺失时的环境状态与场景清理空引用风险，移除数学射线调试绘制的重复触发。
- 项目设置体系收敛：将 AES 加密策略整合到 Data Pipeline 配置页，使数据导出模式、二进制后缀与加密参数在同一工作流中统一维护。
- 新增强类型存档系统：提供槽位存档、全局存档、自动存档、默认数据创建、槽位枚举、删除及手动历史回档 API，并使用 UniTask 与按目标串行队列隔离并发读写。
- 资源加载策略升级：重构 Provider 注册、解析、缓存与引用计数管理，统一同步、异步与句柄式调用模型，并完善 Resources、File、Web、AssetBundle 与 Addressables 后端扩展能力。
- 文档与工程信息更新：重构项目主页说明，补充 UI、本地化、资源加载、数据管线与编辑器工具链等 v1.0.0 能力概览。

---

### v0.4.5 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2026-06-01</span>

核心架构重构与能力扩展

- UI 系统全面重写：重构面板加载、生命周期、缓存、导航、转场与输入路由；完善多 Canvas、多 Surface、模态遮罩与安全区域适配，建立更清晰的 UI 分层结构。
- 新增完整本地化系统：提供语言配置、运行时清单、文本与资源本地化、格式化与回退机制，并配套导入导出、质量检查与资源表管理工具。
- 内部框架设置重构：统一 Global Settings 的加载与校验方式，梳理 Project Settings 配置入口，提升首次导入、配置缺失和编辑器工具调用时的稳定性。
- 数据管线与工具链整理：优化代码生成、数据导出、清单构建与路径管理逻辑，增强异常提示和工程内配置的一致性。

---

### v0.3.7 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2026-1-16</span>

场景加载体系瘦身重构与生命周期语义收敛

- 场景管理器大幅简化：移除自定义 SceneOperation、多套异步封装与冗余回调逻辑，回归 Unity 官方 SceneManager + AsyncOperation，彻底消除复杂状态机与隐藏时序问题。
- 场景生命周期事件收敛：统一并保留最小必要的场景生命周期事件，明确 OnBeforeSceneLoad 与 OnAfterSceneLoad 的触发时机，避免同步 / 异步路径下语义不一致导致的潜在 Bug。
- 预清理流程标准化：精简并固定场景切换前的资源清理顺序，确保对象池、UI 与资源缓存在安全时机释放，降低跨场景残留状态风险。
- 历史不稳定逻辑移除：删除多帧等待、隐式协程、进度转发等高复杂度实现，消除旧场景加载体系中频发的竞态、重复触发与难以复现的问题源头。

---

### v0.3.6 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2026-1-15</span>

事件系统稳定性强化与音频模块可控化

- 事件系统核心修复：修复粘性事件在多生命周期场景下的异常行为，增强重复订阅防御与安全触发机制，避免隐藏的多次绑定与失效回调问题。
- BindAuto 使用约束升级：新增 Editor 级调用时机校验，明确禁止在 OnEnable 中误用 BindAuto，并提供清晰错误提示，引导正确的生命周期声明方式。
- 音频模块总开关支持：新增全局音频模块启停配置，可在项目层面彻底关闭音频系统，关闭后不初始化、不注册、不执行，几乎零运行时开销。
- UI API 行为补充：新增单独显示面板的控制接口，支持在关闭其他面板的前提下安全显示目标面板，完善 UI 管理器的使用语义。
- 内部一致性与健壮性优化：统一部分 API 命名规范，补强边界检查逻辑，提升框架在复杂调用路径下的可维护性。

---

### v0.3.5 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2026-1-4</span>

UI 系统参数化与异步加载体系完善

- UI 参数初始化支持：UI 面板新增统一的参数注入机制，支持同步 / 异步 / 句柄三种加载模式下的安全初始化。
- 异步加载流程重构：引入初始化钩子，确保参数注入先于生命周期调用，避免异步竞态问题。
- 多画布 API 补全：完善多 Canvas 场景下的参数化显示接口，提升 VR / WorldSpace UI 的一致性与可扩展性。
- UIManager 稳定性提升：优化面板缓存与等待逻辑，增强重复调用与加载中断场景下的可靠性。

---

### v0.3.4 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-12-27</span>

BUG修复与框架稳定性提升

- 资源清理回调修复：修复资源加载系统中手动清空记录时回调未做非空判断的问题，避免空引用异常。
- URP 程序集引用修正：修复 URP 相关程序集引用配置，完善可选依赖声明，提升框架在非 URP 项目下的兼容性与稳定性。
- LogUtil完善：修复日志工具在async调用链下无法正确获取调用者的问题。

---

### v0.3.3 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-12-26</span>

项目统计与数据归档工具完善

- 项目统计面板升级：新增统一的「项目数据统计与归档」编辑器面板，整合代码与资源统计能力。
- 统计维度补全：支持代码行数、Shader 行数及多类型资源（Prefab / 场景 / 纹理 / Addressables / AssetBundle）统计。
- 数据归档能力引入：新增统计报告与项目源码的文本归档导出，用于项目留档与技术材料整理。
- 归档流程安全化：引入完整参数校验与确认弹窗，避免误操作与无效导出。

---

### v0.3.2 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-12-24</span>

数据系统稳定化与路径机制完善

- 数据导出结构统一：JSON / Binary 数据导出继承 Excel 原始目录结构，消除扁平化路径问题。
- 文件路径逻辑重构：重构数据路径拼接与扩展名处理，明确路径职责边界，避免模式耦合。
- 数据文件自动定位：升级数据文件查找机制，支持 Binary / JSON 共存，Binary 优先、JSON 兜底。
- 运行时加载稳定性提升：修复 Binary 模式下 JSON 不可见问题，增强多模式切换可靠性。

---

### v0.3.1 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-12-22</span>

本次更新主要完善场景切换系统，补齐生命周期管理与异步控制能力，提升场景加载过程的安全性与稳定性。

- 重构 ScenesManager 场景切换流程，统一同步与异步加载行为。
- 新增场景切换生命周期事件（Before / After），支持场景加载前后扩展逻辑。
- 引入场景加载并发防护，防止重复或同时触发场景切换。
- 完善 SceneOperation，支持取消机制，避免异步等待卡死。
- 优化异步加载进度回调，统一对外暴露 0~1 的平滑进度值。

---

### v0.3.0 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-12-19</span>

**资源系统成型与项目分析能力补全**

本次更新标志着 Fink Framework 资源系统的正式成型。框架完整接入 AssetBundle 与 Addressables 两套资源后端，并统一纳入 Provider 插件体系。同时新增项目级统计工具，用于量化项目代码规模与资源构成，进一步提升框架在中大型工程中的可控性与工程视角。

- **资源加载后端扩展**：新增 AssetBundleProvider 与 AddressablesProvider，资源加载正式支持 AssetBundle / Addressables 多后端并存，并且新增项目配置中针对资源后端系统的配置。
- **资源系统架构完善**：ResManager 资源管理器能力补全，后端选择与加载逻辑解耦，为热更新与外部资源扩展奠定基础。
- **项目统计工具**：新增项目数据统计面板，支持代码行数统计及多类资源（材质、模型、贴图、音频、Prefab、Scene、AB、Addressables）规模分析。
- **编辑器工具链优化**：优化 EditorProvider、编辑器程序集结构与更新检查输出信息，提升整体稳定性与可维护性。

---

### v0.2.5 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-12-11</span>

本次更新主要聚焦于 UIBuilder 工具链的安全性与稳定性，并对 Resources 目录结构进行规范化调整，以避免资源命名冲突和无关资源被错误打包的问题。

- 优化 UIBuilder 面板生成流程，新增 PanelName 合法性校验，禁止空格、数字开头及非法字符，避免生成无效脚本。
- 增加 UI Prefab 重名前置检测机制，在生成脚本与触发编译前进行硬中断，防止产生半成品资源。
- 调整 Editor 侧资源目录结构，将编辑器专用资源统一迁移至 EditorResources，避免被错误打包进运行时。
- 规范 Runtime 侧 Resources 目录结构，统一包裹 FinkFramework 命名空间层级，降低与用户项目资源发生命名冲突的风险。
- 细化 UIBuilder 内部校验与异常处理逻辑，提升工具在复杂工程环境下的可靠性与可维护性。

---

### v0.2.4 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-12-11</span>

本次更新主要改进了欢迎面板系统与框架的设置面板交互体验，提升首次使用与日常开发时的易用性与视觉一致性。

- 重构欢迎面板系统：改为 每次打开项目自动弹出，并新增“下次不再显示”选项。
- 优化欢迎面板初始化流程，使用 EditorApplication.update 等待编辑器稳定后再弹出，提高弹出成功率。
- 欢迎面板与设置界面均统一支持手动触发版本检查。

---

### v0.2.3 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-12-10</span>

本次更新新增了框架的版本更新检查功能，并在全局配置面板中加入对应开关与检查间隔设置，帮助开发者在 Unity 编辑器内及时获知框架新版本。

- 新增版本更新检查模块（UpdateCheckUtil），支持编辑器启动时自动检测新版本。
- 新增 GlobalSettings 中的更新检查开关与检查频率设置。
- 版本信息改为从自有服务器 version.json 获取，避免 GitHub API 限流问题。
- 新增手动检测是否是最新版本的按钮，放置在欢迎面板和项目全局配置中的框架配置面板中。

---

### v0.2.2 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-12-09</span>

本次更新重点解决数据管线在实际使用中出现的类型解析冲突、模板路径错误等影响工作流的问题。

**数据类型查找（DataUtil.FindType）**：修复 Excel 表名与 UnityEditor 内部类发生同名冲突时导致的数据解析失败问题；引入命名空间优先级机制，使框架始终优先匹配自动生成的数据类，避免“Progress.Item”等 Unity 内部类型被误用。
**数据导出（DataExportTool）**：增强错误隔离能力，确保在部分表解析失败时不会影响其他数据的导出流程；进一步优化文件路径拼接逻辑，提高跨平台稳定性。
**数据容器模板路径（DataGenTool）**：修复容器类模板文件路径引用错误的问题，确保容器类始终能够正确生成，避免空白文件或路径找不到的问题。

---

### v0.2.1 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-12-09</span>

本次更新聚焦于编辑器工具链的稳定性修复，并对欢迎界面、全局配置系统、UI Builder 等模块进行了重要的可靠性提升，确保框架在复杂工程场景下的编辑体验更加顺畅与可控。

- **欢迎面板（WelcomeWindow）**：修复了在 Unity 打开 Project Settings 时会重复触发 [InitializeOnLoad] 回调、导致编辑器卡死的问题。
- **全局配置（GlobalSettingsAsset）**：修复自动创建 ScriptableObject 时，当父目录不存在会报错的问题；新增递归目录创建机制，确保配置文件路径始终有效并可正确生成。
- **Odin 集成修正**：清理了数个与 Unity 2022/2023 版本相关的过期 API 警告；优化 Unity Serialization Utility 中 PrefabRoot 检测逻辑以适配最新 API。
- **UI Builder（代码生成）**：修复生成的 UI 脚本中字段与方法缩进错位的问题；模板输出格式现已严格对齐 C# 规范，便于 IDE 自动格式化与团队协作。

---

### v0.2.0 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-12-09</span>

**架构级重构与生态扩展**

本次更新是框架发布以来规模最大的升级，涉及核心架构的全面重构。引入了 UniTask 全异步流程、Provider 插件模式以及程序集拆分，大幅提升了框架的可扩展性与 IL2CPP 兼容性。同时新增了强大的 UI 代码生成工具，进一步解放生产力。

- **架构全面升级**：命名空间统一更为 `Fink Framework`；引入 `UniTask` 实现全异步流；实施程序集拆分与 Provider 插件模式；移除 Odin Serializer Emit/AOT 功能以完美支持 IL2CPP。
- **UI Builder**：新增可视化 UI 面板生成工具，支持一键生成脚本模板、自动扫描并绑定控件字段/事件逻辑，以及自动创建挂载脚本的 Prefab。
- **资源系统重构**：完全重构为 Provider 插件模式，新增本地与网络资源加载器，完善多级缓存体系。
- **全局配置重构**：配置系统迁移至 `ScriptableObject` 驱动方式并接入 Unity Project Settings 面板；重构欢迎面板与编辑器窗口公共样式。
- **工程规范**：强制统一项目文件为 UTF-8 编码；优化代码命名规范与语义清晰度。

---

### v0.1.2 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-11-26</span>

本次更新重点重构了音频与日志系统，增强了定时器与输入模块的稳定性。

- **音频系统**：引入 AudioMixer 自动加载，实现 Music/SFX 音轨分离；音量控制改为 `0~1` 映射至 `-80~0 dB` 标准；优化 PlaySound 异步加载与资源贴载逻辑。
- **日志系统**：增强调用堆栈解析，支持识别 Lambda、闭包及协程环境下的类名，优化缓存策略。
- **定时器**：新增 `SetTimeout`（一次性定时器）及 `PauseAll/ResumeAll`（全局暂停/恢复）接口。
- **输入系统**：优化回调遍历逻辑（ToArray 快照），防止注册/卸载时的集合修改异常。
- **其他**：资源管理器新增手动清空接口；规范化部分对象池脚本命名。

---

### v0.1.1 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-11-25</span>

本次更新大幅增强了事件系统与数据管线，新增自动绑定工具以减少样板代码。

- **EventAutoBinder**：新增 `Bind()` (OnDestroy 解绑) 与 `BindAuto()` (OnEnable/Disable 自动管理)，支持 0-2 参数自动解绑。
- **粘性事件 (Sticky Event)**：新增事件类型，支持新监听者自动接收最近一次广播的事件值。
- **ExcelReaderTool**：统一数据导表工具链，新增 `skipColumn` 跳列机制及未知数据类型预警。
- **事件系统优化**：区分同名事件的不同参数类型，提升类型安全与匹配效率。
- **其他**：扩充 `MathsUtil` 通用计算方法库；优化 `.gitignore` 配置与编辑器资源目录结构。

---

### v0.1.0 <span style="font-size:0.8em; color:gray; font-weight:normal;">— 2025-11-25</span>

**Fink Framework 首次发布**

框架正式对外发布，提供了一套面向 Unity 的模块化基础设施，旨在降低重复开发成本，构建统一的工程架构。

- **基础架构**：包含单例模式、对象池、消息中心等核心底层。
- **UI 系统**：基于 UGUI 的模块化管理方案。
- **资源管理**：支持同步/异步加载的资源管线。
- **流程控制**：提供基础的场景与流程管理能力。

---
*后续更新将持续添加至本页。*
