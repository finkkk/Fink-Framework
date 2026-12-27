<p align="center">
  <img src="Documentation~/Images/logo.png" width="104" alt="Fink Framework">
</p>

<h1 align="center">Fink Framework</h1>

<p align="center"><strong>面向 Unity 中小型游戏的模块化开发框架</strong></p>
<p align="center">在 Unity 编辑器里生成 UI、维护语言表、导出 Excel 数据，并集中配置游戏的基础服务。</p>

<p align="center">
  <a href="https://github.com/finkkk/Fink-Framework/releases"><img src="https://img.shields.io/github/v/release/finkkk/Fink-Framework?label=Release&style=flat-square" alt="GitHub Release"></a>
  <a href="https://www.finkkk.cn/fink-framework"><img src="https://img.shields.io/badge/Docs-使用文档-2E86DE?style=flat-square" alt="使用文档"></a>
  <a href="https://github.com/finkkk/Fink-Framework/blob/main/LICENSE"><img src="https://img.shields.io/github/license/finkkk/Fink-Framework?style=flat-square" alt="MIT License"></a>
</p>

<p align="center">
  <a href="#快速开始">快速开始</a> ·
  <a href="#编辑器工具预览">编辑器工具</a> ·
  <a href="#核心模块">核心模块</a> ·
  <a href="CHANGELOG.md">更新日志</a>
</p>

## 快速开始

框架开发工程使用 Unity 2022.3.62f2。Git UPM 安装已在 Unity 2022.3 和 Unity 6.7 验证。

| 安装方式 | Unity 中的操作 |
| --- | --- |
| 传统安装 | 从 [GitHub Releases](https://github.com/finkkk/Fink-Framework/releases) 下载 `.unitypackage`，双击或拖入 Unity。 |
| Git UPM | 在 **Window → Package Manager** 选择 **Add package from git URL**，填入对应版本的 Git URL。 |
| 离线 UPM | 下载 Release 提供的 `.tgz`，在 Package Manager 选择 **Add package from tarball**。 |

```text
https://github.com/finkkk/Fink-Framework.git#upm-1.2.1
```

Git URL 需等对应 UPM 标签发布后才可安装。**同一项目只安装一套 Fink Framework。** 两种发行包均内置 UniTask，若已有独立 UniTask，请先确认其他包的依赖再处理重复安装。UPM 通过 Unity 官方包引入 Newtonsoft.Json，已有手工导入的 Newtonsoft DLL 也需要排重。

安装后，打开 **Project Settings → Fink Framework**，按需配置 UI、本地化、存档与资源后端。框架内的 **立即检查更新** 支持两种渠道。传统安装沿用原更新器，Git 安装可确认由 Package Manager 更新，也可复制新版 URL 手动安装。

<details>
<summary>从传统安装切换到 UPM</summary>

先备份工程并退出 Unity，再移出 `Assets/FinkFramework` 及其 `.meta`。如果业务脚本已依赖框架，在重新打开项目之前就应完成 UPM 依赖切换，避免 Unity 在框架暂时缺失时编译业务代码。配置、语言表、Excel 源数据和生成目录沿用原路径。完整的安装和配置说明见 [项目文档](https://www.finkkk.cn/fink-framework)。

</details>

## 编辑器工具预览

### 本地化语言表

在同一张表里维护多个语言的文本，按分类、关键词或缺失状态筛选，并通过 Excel 导入导出。资源表也在同一个工具窗口里。

[![Unity 中的 Fink Framework 本地化语言表](Documentation~/Images/localization-table.png)](Documentation~/Images/localization-table.png)

| UI 运行时调试器 | 项目设置 |
| --- | --- |
| [![Play Mode 下的 UI 运行时调试器](Documentation~/Images/ui-runtime-debugger.png)](Documentation~/Images/ui-runtime-debugger.png) | [![Project Settings 中的框架 UI 设置](Documentation~/Images/project-settings.png)](Documentation~/Images/project-settings.png) |
| 在 Play Mode 查看 Surface、面板生命周期、导航与资源状态。 | 集中管理 UI、存档、资源后端、输入、音频和本地化。 |
| **数据工具面板** | **音频设置** |
| [![Excel 数据工具面板](Documentation~/Images/data-pipeline.png)](Documentation~/Images/data-pipeline.png) | [![音频输出与混音设置](Documentation~/Images/audio-settings.png)](Documentation~/Images/audio-settings.png) |
| 从 Excel 生成 C# 数据类，校验数据并导出运行时文件。 | 控制音频模块启停，选择内置或自定义 Mixer 并配置输出分组。 |

截图来自 Unity 编辑器中的框架工具，语言行和面板状态使用演示数据。

## 核心模块

| 模块 | 能力 |
| --- | --- |
| UI 系统 | 强类型打开与预加载，支持异步面板、参数注入、导航、模态、转场、多 Surface 和安全区。 |
| 本地化 | 文本和资源本地化、语言回退、占位符格式化、运行时清单及质量检查。 |
| 数据管线 | Excel → C# → JSON / Binary，支持字段校验、代码生成和构建前数据检查。 |
| 存档 | 槽位和全局存档、异步读写、自动存档、历史备份、损坏恢复及字段重命名兼容。 |
| 资源加载 | 统一同步、异步与句柄接口，可接入 Resources、Addressables、AssetBundle、File、Web 和 Editor。 |
| 运行时基础服务 | 场景切换、事件、对象池、计时器、输入、音频、日志与 Gizmos。 |

## 开发与发布

```text
Assets/FinkFramework/
├── Runtime/          运行时模块与内置资源
├── Editor/           设置、编辑器工具与模板
└── Plugins/          随框架分发的第三方代码及 DLL
Tools/                维护者打包脚本
```

在仓库根目录运行打包脚本，会生成 `.unitypackage`、`.tgz` 和已打好本地标签的 `UPM/` Git 目录。版本读取自 `EnvironmentState.FrameworkVersion`，产物位于 `Build/FinkFramework-<版本>/`。

```powershell
pwsh -File Tools/Pack-FinkFramework.ps1
```

打包并发布 UPM 标签时，对新输出目录运行同一命令并加 `-PushUpm`。若已经生成本地包，可以直接在产物的 `UPM/` 目录推送对应的 `upm-<版本>` 标签。Git URL 试装通过后，再为同一版本发布 Release 并上传两个安装文件。

## 文档与致谢

- [使用文档](https://www.finkkk.cn/fink-framework) · [GitHub Releases](https://github.com/finkkk/Fink-Framework/releases) · [更新日志](CHANGELOG.md) · [百度网盘镜像（提取码 2333）](https://pan.baidu.com/s/1obZYHwBI4ZVnavCiCPE8BA?pwd=2333)
- 感谢 [UniTask](https://github.com/Cysharp/UniTask)、[Odin Serializer](https://github.com/TeamSirenix/odin-serializer)、[ExcelDataReader](https://github.com/ExcelDataReader/ExcelDataReader)、[Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json)、[Json.NET Converters](https://assetstore.unity.com/packages/tools/input-management/json-net-converters-simple-compatible-solution-58621) 和 [唐老狮 Unity 程序基础课程](https://www.yxtown.com/goods/show/32) 的贡献与启发。
- 开源协议为 [MIT License](https://github.com/finkkk/Fink-Framework/blob/main/LICENSE)。问题和建议欢迎提交 [GitHub Issue](https://github.com/finkkk/Fink-Framework/issues)，也可加入 QQ 群 `1125852721`。作者联系方式为 QQ `3216208105`、微信 `FLX2217183968` 和 [finkkk.cn](https://finkkk.cn)。
