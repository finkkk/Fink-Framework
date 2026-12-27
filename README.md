<p align="center">
  <img src="Documentation~/Images/logo.png" width="96" alt="Fink Framework">
</p>

<h1 align="center">Fink Framework</h1>

<p align="center"><strong>面向 Unity 中小型游戏的模块化开发框架</strong></p>
<p align="center">内置完整运行时基础服务与可视化编辑器工具链，开箱即用、低耦合、易扩展。</p>

<p align="center">
  <a href="https://github.com/finkkk/Fink-Framework/releases"><img src="https://img.shields.io/github/v/release/finkkk/Fink-Framework?label=Release&style=flat-square" alt="GitHub Release"></a>
  <img src="https://img.shields.io/badge/Unity-2022.3%20%7C%206.7-222222?style=flat-square&logo=unity" alt="Unity 2022.3 | 6.7">
  <a href="https://www.finkkk.cn/fink-framework"><img src="https://img.shields.io/badge/Docs-使用文档-2E86DE?style=flat-square" alt="使用文档"></a>
  <a href="https://github.com/finkkk/Fink-Framework/blob/main/LICENSE"><img src="https://img.shields.io/github/license/finkkk/Fink-Framework?style=flat-square" alt="MIT License"></a>
</p>

<p align="center">
  <a href="#简介">简介</a> ·
  <a href="#快速开始">快速开始</a> ·
  <a href="#核心模块">核心模块</a> ·
  <a href="#编辑器工具预览">编辑器工具</a> ·
  <a href="#目录结构">目录结构</a> ·
  <a href="CHANGELOG.md">更新日志</a>
</p>

---

## 简介

**Fink Framework** 是一套面向 Unity 单人与中小团队的模块化基础框架，围绕日常游戏开发最常遇到的核心环节（UI、本地化、数据管线、存档、资源加载、输入、音频、场景与运行时基础服务），提供**统一入口、可视化配置与配套编辑器工作流**。

它不取代 Unity 原生开发方式，而是帮你抽离重复的基础设施建设，让团队把精力集中在玩法与内容本身：

- **模块化与按需启用**：音频、本地化、输入、资源后端等模块均独立拆分 `ScriptableObject` 配置，不使用的模块可直接关闭，零额外心智负担；配置资产缺失时自动补建或回退内存默认值。
- **编辑器工具驱动**：从 Excel 配表生成、UI 面板创建与资源注册、本地化多语言编辑，到运行期 UI 调试、构建前检查与项目统计归档，常用流程均可可视化完成。
- **同步与异步兼顾**：基于 UniTask 构建异步加载与任务链路，同时保留常用同步接口，适配桌面端及移动端（如 `StreamingAssets` URI）。
- **环境自动识别与双渠道发行**：自动检测 UGUI、TextMeshPro、Input System、XR、URP 与 Addressables；同时提供传统 `.unitypackage`、Git UPM 与离线 `.tgz` 三种安装方式，并内置双渠道更新检查。

---

## 快速开始

开发工程使用 **Unity 2022.3.62f2**，Git UPM 安装已在 **Unity 2022.3** 和 **Unity 6.7** 验证。

| 安装方式 | 操作步骤 |
| :--- | :--- |
| **传统安装** | 从 [GitHub Releases](https://github.com/finkkk/Fink-Framework/releases) 下载 `.unitypackage`，双击或拖入 Unity 导入。 |
| **Git UPM** | 打开 **Window → Package Manager → Add package from git URL**，填入下方对应版本的地址。 |
| **离线 UPM** | 下载 Release 提供的 `.tgz`，在 Package Manager 中选择 **Add package from tarball**。 |

```text
https://github.com/finkkk/Fink-Framework.git#upm-1.2.1
```

> **安装提示**
> - Git URL 需在对应 `upm-<版本>` 标签发布后才可安装。
> - **同一项目请只保留一套 Fink Framework。** 两种发行包均已内置 UniTask，若工程已有独立 UniTask，请先确认其他依赖后再排重；UPM 渠道通过 Unity 官方包管理 Newtonsoft.Json，若已手工导入对应 DLL 也需排重。
> - 安装后打开 **Project Settings → Fink Framework** 按需配置各模块。内置 **检查更新** 同时支持传统包与 Git UPM 两种渠道。

<details>
<summary>从传统安装切换到 UPM</summary>

1. 备份工程并退出 Unity，移出 `Assets/FinkFramework` 及其 `.meta`。
2. 若业务脚本已依赖框架，在重新打开工程前先完成 UPM 依赖切换，避免 Unity 在框架暂时缺失时编译报错。
3. 配置资产、语言表、Excel 源数据与生成目录均沿用原有路径。

完整安装与配置说明见 [使用文档](https://www.finkkk.cn/fink-framework)。

</details>

---

## 核心模块

框架按职责分为业务系统、交互与场景、基础服务与工具集三层，各模块边界清晰，既可整体接入，也可按需单独使用。

### 核心业务系统

| 模块 | 关键类型 | 核心能力 |
| :--- | :--- | :--- |
| **UI 系统** | `UIManager` · `BasePanel` · `UISurface` | 强类型打开与预加载、异步面板、参数注入、导航栈、模态遮罩、转场动画、多 Surface、自定义 Canvas、URP 适配及安全区（`UISafeArea`）；支持从 `Resources`、跟随资源后端或自定义来源加载。 |
| **本地化系统** | `LocalizationManager` · `FinkLocalized*` | 文本与资源双表管理，内置文本、图片、字体、TMP 字体与音频绑定组件；支持语言回退、占位符格式化、运行时清单、质量检查与 Excel 双向导入导出。 |
| **数据管线** | `DataUtil` · `DataManifest` | Excel → C# → JSON / Binary 自动化管线，支持目录结构保持、Binary / JSON 双模式、可选 AES 加密、Unity 常用类型 Json 转换器、字段校验、清单与构建前检查。 |
| **存档系统** | `SavesManager` · `SaveSlot<T>` | 全局与多槽位存档、快照式异步读写、原子替换、自动存档、即时与历史备份、损坏修复（`RepairAsync`）、后台线程 GZip + AES + HMAC-SHA256 加密（兼容旧密文）及字段重命名兼容。 |
| **资源加载** | `ResManager` · `IResProvider` | 统一同步、异步、句柄与批量加载接口；支持引用计数与常驻资源锁定保护（切场景默认保留），通过 Provider 机制无缝切换 `Resources`、`Addressables`、`AssetBundle`、`File`、`Web` 与 `Editor`。 |

### 输入、音频与场景

| 模块 | 关键类型 | 核心能力 |
| :--- | :--- | :--- |
| **输入系统** | `NewInputManager` · `LegacyInputManager` · `DeviceDetectionManager` | 统一封装新版 Input System 与旧版 Input Manager，支持运行期交互式改键、组合绑定事务、冲突检测（`Warning` / `Strict`）、绑定持久化与输入设备（键鼠/手柄/触摸）自动识别。 |
| **音频系统** | `AudioManager` · `AudioOperation` | 支持内置或自定义 `AudioMixer` 与分级输出分组、全局/BGM/音效音量控制、异步播放句柄、对象池复用与活跃 BGM 常驻保护，可按需一键启停。 |
| **场景管理** | `ScenesManager` · `SceneHandle` | 支持同步/异步单场景切换、切换前统一清理流程（保留常驻资源）、叠加场景加载卸载与按场景实例清理，并兼容 Unity 6.7 场景句柄 API。 |

### 基础服务与工具集

| 模块 | 关键类型 | 核心能力 |
| :--- | :--- | :--- |
| **事件中心** | `EventManager` · `EventAutoBinder` | 支持无参/带参枚举事件与粘性事件，提供 `EventAutoBinder` 自动托管监听生命周期，减少手动解绑遗漏。 |
| **对象池** | `PoolManager` · `GameObjectPool` · `IPoolable` | 支持 GameObject 与普通 C# 对象复用，具备实例归属追踪、预加载、池满复用与安全回收。 |
| **计时器** | `TimerManager` · `TimerItem` | 提供延时、循环、无限、缩放/非缩放时间计时任务，支持暂停、恢复、批量控制与回调异常隔离。 |
| **生命周期与单例** | `MonoManager` · `Singleton*` | 为普通 C# 类提供统一帧循环与协程驱动；内置纯逻辑 `Singleton`、场景挂载 `SingletonMono` 与自动创建常驻 `SingletonAutoMono`。 |
| **模块化配置** | `*SettingsAsset` · `*RuntimeLoader` | 在 `Project Settings → Fink Framework` 按模块拆分维护，由 `GlobalSettingsAsset` 统一索引，编辑器与运行时缺失时自动兜底。 |
| **日志、可视化与工具** | `LogUtil` · `LogUI` · `GizmosAdapter` · `*Util` | 统一分级日志与异常日志（`LogException`）、运行时日志面板、编辑器/运行时解耦的 Gizmos 绘制桥接，以及 `MathUtil`、`ParseUtil`、`PathUtil`、`TextsUtil` 常用工具。 |

---

## 编辑器工具预览

> **说明**：下方四宫格**仅展示部分编辑器界面**（使用演示数据），点击图片可查看原图。此外框架还内置欢迎使用面板、UI 面板生成器（自动生成脚本/预制体与资源注册）、数据工具面板、本地化资源表、项目统计与归档面板、构建前检查及双渠道更新器等工具。

<table>
  <tr>
    <td width="50%" align="center" valign="top">
      <a href="Documentation~/Images/localization-table.png"><img src="Documentation~/Images/localization-table.png" width="100%" alt="本地化语言表"></a><br>
      <strong>本地化语言表</strong><br>
      <sub>多语言文本与资源表同窗维护，支持筛选、差异预览与 Excel 导入导出</sub>
    </td>
    <td width="50%" align="center" valign="top">
      <a href="Documentation~/Images/ui-runtime-debugger.png"><img src="Documentation~/Images/ui-runtime-debugger.png" width="100%" alt="UI 运行时调试器"></a><br>
      <strong>UI 运行时调试器</strong><br>
      <sub>Play Mode 实时查看 Surface、面板生命周期、导航栈与资源状态</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center" valign="top">
      <a href="Documentation~/Images/audio-settings.png"><img src="Documentation~/Images/audio-settings.png" width="100%" alt="音频设置"></a><br>
      <strong>音频设置</strong><br>
      <sub>控制音频模块启停，配置内置或自定义 Mixer 及各级输出分组</sub>
    </td>
    <td width="50%" align="center" valign="top">
      <a href="Documentation~/Images/project-settings.png"><img src="Documentation~/Images/project-settings.png" width="100%" alt="项目设置"></a><br>
      <strong>项目设置</strong><br>
      <sub>集中管理 UI、本地化、数据管线、存档、资源后端、输入与音频</sub>
    </td>
  </tr>
</table>

---

## 目录结构

```text
Assets/FinkFramework/
├── Runtime/          运行时核心模块与内置资源
├── Editor/           设置页、编辑器工具窗口与模板
└── Plugins/          随框架分发的第三方代码及 DLL
```

---

## 文档与致谢

- **链接**：[使用文档](https://www.finkkk.cn/fink-framework) · [GitHub Releases](https://github.com/finkkk/Fink-Framework/releases) · [更新日志](CHANGELOG.md) · [百度网盘镜像（提取码 2333）](https://pan.baidu.com/s/1obZYHwBI4ZVnavCiCPE8BA?pwd=2333)
- **致谢**：感谢 [UniTask](https://github.com/Cysharp/UniTask)、[Odin Serializer](https://github.com/TeamSirenix/odin-serializer)、[ExcelDataReader](https://github.com/ExcelDataReader/ExcelDataReader)、[Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json)、[Json.NET Converters](https://assetstore.unity.com/packages/tools/input-management/json-net-converters-simple-compatible-solution-58621) 和 [唐老狮 Unity 程序基础课程](https://www.yxtown.com/goods/show/32) 的贡献与启发。
- **协议与联系**：开源协议为 [MIT License](https://github.com/finkkk/Fink-Framework/blob/main/LICENSE)。问题与建议欢迎提交 [GitHub Issue](https://github.com/finkkk/Fink-Framework/issues) 或加入 QQ 群 `1125852721`；作者联系方式：QQ `3216208105` · 微信 `FLX2217183968` · [finkkk.cn](https://finkkk.cn)。
