<p align="center">
  <img src="Documentation/Images/logo.png" width="96" alt="Fink Framework">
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
  <a href="#快速开始">快速开始</a> ·
  <a href="#核心模块">核心模块</a> ·
  <a href="#编辑器工具预览">编辑器工具</a> ·
  <a href="#开发与发布">开发与发布</a> ·
  <a href="CHANGELOG.md">更新日志</a>
</p>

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

### 核心业务系统

| 模块 | 关键类型 | 核心能力 |
| :--- | :--- | :--- |
| **UI 系统** | `UIManager` · `BasePanel` · `UISurface` | 强类型打开与预加载、异步面板、参数注入、导航栈、模态遮罩、转场动画、多 Surface、URP 适配及安全区（`UISafeArea`）。 |
| **本地化系统** | `LocalizationManager` · `FinkLocalized*` | 文本与资源双表（支持文本、图片、字体、TMP 字体与音频组件）、语言回退、占位符格式化、运行时清单与质量检查。 |
| **数据管线** | `DataUtil` · `DataManifest` | Excel → C# → JSON / Binary 自动化管线，内置 Unity 常用类型 Json 转换器、字段校验、清单与构建前检查。 |
| **存档系统** | `SavesManager` · `SaveSlot<T>` | 全局与槽位存档、异步读写、自动存档、历史备份、损坏修复（`RepairAsync`）、AES + HMAC-SHA256 加密及字段重命名兼容。 |
| **资源加载** | `ResManager` · `IResProvider` | 统一同步/异步句柄与批量操作、常驻资源锁定保护，支持 `Resources`、`Addressables`、`AssetBundle`、`File`、`Web`、`Editor` 六种后端。 |

### 输入、音频与场景

| 模块 | 关键类型 | 核心能力 |
| :--- | :--- | :--- |
| **输入系统** | `NewInputManager` · `LegacyInputManager` · `DeviceDetectionManager` | 兼容新 Input System 与旧 Input Manager，支持运行期改键、冲突检测（`Warning` / `Strict`）、绑定持久化与输入设备自动识别。 |
| **音频系统** | `AudioManager` · `AudioOperation` | 全局 / BGM / 音效分级音量控制、自定义 Mixer 分组、异步播放句柄、对象池复用与活跃 BGM 常驻保护。 |
| **场景管理** | `ScenesManager` · `SceneHandle` | 同步/异步切换、叠加场景加载卸载、按场景实例清理资源，并兼容 Unity 6.7 场景句柄 API。 |

### 基础服务与工具集

| 模块 | 关键类型 | 核心能力 |
| :--- | :--- | :--- |
| **事件中心** | `EventManager` · `EventAutoBinder` | 高性能发布订阅中心，提供 `EventAutoBinder` 自动管理监听生命周期，防止泄漏。 |
| **对象池** | `PoolManager` · `GameObjectPool` · `IPoolable` | 预制体实例归属追踪、预加载、池满复用与安全回收。 |
| **计时器** | `TimerManager` · `TimerItem` | 延时与循环任务调度，支持时间缩放切换与回调异常隔离。 |
| **生命周期与单例** | `MonoManager` · `Singleton*` | 统一非 `MonoBehaviour` 帧循环驱动，内置 `Singleton`、`SingletonMono`、`SingletonAutoMono` 三类单例基类。 |
| **模块化配置** | `*SettingsAsset` · `*RuntimeLoader` | 按模块拆分 ScriptableObject 配置，由 `GlobalSettingsAsset` 统一索引，缺失时自动补建或回退默认配置。 |
| **日志、可视化与工具** | `LogUtil` · `LogUI` · `GizmosAdapter` · `*Util` | 统一日志与运行时日志面板、解耦编辑器/运行时的 Gizmos 桥接，以及 `MathUtil` / `ParseUtil` / `PathUtil` / `TextsUtil` 常用工具。 |

---

## 编辑器工具预览

> **说明**：下方截图**仅展示部分编辑器界面**（使用演示数据），点击图片可查看原图。完整工具与配置入口见随后的工具一览表。

<table>
  <tr>
    <td width="50%" align="center" valign="top">
      <a href="Documentation/Images/localization-table.png"><img src="Documentation/Images/localization-table.png" width="100%" alt="本地化语言表"></a><br>
      <strong>本地化语言表</strong><br>
      <sub>多语言文本与资源表同窗维护，支持筛选、差异预览与 Excel 导入导出</sub>
    </td>
    <td width="50%" align="center" valign="top">
      <a href="Documentation/Images/ui-runtime-debugger.png"><img src="Documentation/Images/ui-runtime-debugger.png" width="100%" alt="UI 运行时调试器"></a><br>
      <strong>UI 运行时调试器</strong><br>
      <sub>Play Mode 实时查看 Surface、面板生命周期、导航栈与资源状态</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center" valign="top">
      <a href="Documentation/Images/data-pipeline.png"><img src="Documentation/Images/data-pipeline.png" width="100%" alt="数据工具面板"></a><br>
      <strong>数据工具面板</strong><br>
      <sub>从 Excel 生成 C# 数据类，执行字段校验并导出 JSON / Binary 文件</sub>
    </td>
    <td width="50%" align="center" valign="top">
      <a href="Documentation/Images/audio-settings.png"><img src="Documentation/Images/audio-settings.png" width="100%" alt="音频设置"></a><br>
      <strong>音频设置</strong><br>
      <sub>控制音频模块启停，配置内置或自定义 Mixer 及各级输出分组</sub>
    </td>
  </tr>
  <tr>
    <td colspan="2" align="center" valign="top">
      <a href="Documentation/Images/project-settings.png"><img src="Documentation/Images/project-settings.png" width="48%" alt="项目设置"></a><br>
      <strong>项目设置</strong><br>
      <sub>集中管理 UI、本地化、数据管线、存档、资源后端、输入与音频</sub>
    </td>
  </tr>
</table>

### 完整编辑器工具一览

| 分类 | 入口 / 工具 | 说明 |
| :--- | :--- | :--- |
| **框架入口** | `欢迎使用面板` | 首次接入引导、快捷入口与版本信息。 |
| **UI 系统** | `创建 UI 面板` · `运行时 UI 调试器` · `UI 系统配置` | 可视化生成面板脚本/预制体与资源注册，实时诊断运行状态与 Canvas 配置。 |
| **本地化系统** | `本地化语言表` · `本地化资源表` · `本地化配置` | 增删改查、撤销重做、差异预览、占位符/质量检查与 Excel 双向导入导出。 |
| **数据管线** | `数据工具面板` · `数据管线配置` | Excel 解析、C# 代码生成、JSON / Binary 导出、数据清理与质量校验。 |
| **统计与归档** | `项目统计面板` · `项目归档面板` | 代码与资源统计概览及项目归档管理。 |
| **设置中心** | `Project Settings → Fink Framework` | 总览、框架与构建检查、UI、本地化、数据、存档、资源后端（含 AB / Addressables）、输入与音频配置。 |
| **工程辅助** | 构建前检查 · 双渠道更新器 · Gizmos 桥接 | 打包前自动校验资源/数据/音频/本地化配置，支持传统包与 Git UPM 更新检查与升级。 |

---

## 开发与发布

```text
Assets/FinkFramework/
├── Runtime/          运行时核心模块与内置资源
├── Editor/           设置页、编辑器工具窗口与模板
└── Plugins/          随框架分发的第三方代码及 DLL
Tools/
├── Pack-FinkFramework.bat   Windows 双击交互式打包入口
└── Pack-FinkFramework.ps1   全功能打包脚本（兼容 PS 5.1 / PS 7+）
```

版本读取自 `EnvironmentState.FrameworkVersion`。Windows 下直接双击 `Tools/Pack-FinkFramework.bat`，按菜单选择模式（也可在命令行调用 `Pack-FinkFramework.ps1`）：

| 模式 | 功能 | CLI 参数 | 默认输出目录 |
| :---: | :--- | :--- | :--- |
| `1` | 仅导出 UPM 目录（不含 `.unitypackage` / `.tgz`，不做 Git 操作） | `-UpmOnly` | `Build/upm-<版本>/` |
| `2` | 仅打包 `.unitypackage`（通过 Unity 批处理导出，不做 Git 操作） | `-PackageOnly` | `Build/unitypackage-<版本>/` |
| `3` | 完整双渠道打包（`.unitypackage` + `.tgz` + 带本地标签的 `UPM/`） | 默认（无参数） | `Build/FinkFramework-<版本>/` |
| `4` | 完整打包并推送 `upm-<版本>` 标签，推送后自动同步 README 示例版本并可选创建 Release | `-PushUpm` | `Build/FinkFramework-<版本>/` |
| `5` | 仅推送已生成的 `upm-<版本>` 标签，推送后自动同步 README 示例版本并可选创建 Release | `-PushOnly` | `Build/FinkFramework-<版本>/` |
| `6` | 仅创建 GitHub Release（自动提取 `CHANGELOG.md` 更新日志并上传两个安装包，需 `gh`） | `-ReleaseOnly` | `Build/FinkFramework-<版本>/` |

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Pack-FinkFramework.ps1
```

> 自动创建 GitHub Release 依赖已安装并登录的 [GitHub CLI (`gh`)](https://cli.github.com/)；未安装或未登录时会自动提示并回退为手动发布步骤。命令行模式可追加 `-DraftRelease` 创建草稿。

---

## 文档与致谢

- **链接**：[使用文档](https://www.finkkk.cn/fink-framework) · [GitHub Releases](https://github.com/finkkk/Fink-Framework/releases) · [更新日志](CHANGELOG.md) · [百度网盘镜像（提取码 2333）](https://pan.baidu.com/s/1obZYHwBI4ZVnavCiCPE8BA?pwd=2333)
- **致谢**：感谢 [UniTask](https://github.com/Cysharp/UniTask)、[Odin Serializer](https://github.com/TeamSirenix/odin-serializer)、[ExcelDataReader](https://github.com/ExcelDataReader/ExcelDataReader)、[Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json)、[Json.NET Converters](https://assetstore.unity.com/packages/tools/input-management/json-net-converters-simple-compatible-solution-58621) 和 [唐老狮 Unity 程序基础课程](https://www.yxtown.com/goods/show/32) 的贡献与启发。
- **协议与联系**：开源协议为 [MIT License](https://github.com/finkkk/Fink-Framework/blob/main/LICENSE)。问题与建议欢迎提交 [GitHub Issue](https://github.com/finkkk/Fink-Framework/issues) 或加入 QQ 群 `1125852721`；作者联系方式：QQ `3216208105` · 微信 `FLX2217183968` · [finkkk.cn](https://finkkk.cn)。
