using FinkFramework.Editor.Utils;
using FinkFramework.Editor.Common;
using UnityEditor;
using UnityEngine;

namespace FinkFramework.Editor.Modules.Settings.Providers
{
    public class OverviewProvider : SettingsProvider
    {
        public OverviewProvider(string path, SettingsScope scope)
            : base(path, scope) { }

        [SettingsProvider]
        public static SettingsProvider CreateProvider()
        {
            // 关键：路径不带子项 → 点击父节点时进入 Overview 页
            return new OverviewProvider("Project/Fink Framework", SettingsScope.Project)
            {
                keywords = new[]
                {
                    "Fink", "Framework", "Overview", "Settings",
                    "Pipeline", "Data", "Save", "Resources", "AssetBundle", "Addressables",
                    "UI", "Input", "Audio", "Localization", "AES", "Encryption"
                }
            };
        }

        public override void OnGUI(string searchContext)
        {
            GUILayout.Space(10);
            
            // ===== Logo =====
            var logo = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/FinkFramework/Editor/EditorResources/Icon/FinkFramework_logo.png");
            
            if (logo != null)
            {
                GUILayout.Space(10);
                FFEditorGUI.Center(() =>
                {
                    GUILayout.Label(logo, GUILayout.Width(128), GUILayout.Height(128));
                });
                GUILayout.Space(10);
            }

            // ===== Title =====
            FFEditorGUI.Center(() =>
            {
                GUILayout.Label("Fink Framework 项目配置", FFEditorStyles.Title);
            });

            GUILayout.Space(4);

            FFEditorGUI.Center(() =>
            {
                GUILayout.Label("Modular Unity Game Framework", FFEditorStyles.Description);
            });

            GUILayout.Space(15);

            GUILayout.BeginVertical(FFEditorStyles.SectionBox);

            // ===== Framework Summary =====
            EditorGUILayout.LabelField("框架简介 (Overview)", FFEditorStyles.SectionTitle);
            GUILayout.Space(4);

            EditorGUILayout.LabelField(
                "Fink Framework 是一个模块化 Unity 游戏框架，旨在提供：\n\n" +
                "• 数据驱动工作流（Excel → C# → JSON → Binary）\n" +
                "• 强类型存档系统（多槽位 / 全局存档 / 历史备份 / 压缩与独立 AES 加密）\n" +
                "• 可插拔式资源加载系统（Resources / AssetBundle / Addressables / File / Web / Editor）\n" +
                "• 多层级 UI 架构（Surface / 模态 / 安全区 / 过渡 / 调试器）\n" +
                "• 双后端输入系统、音频系统、本地化系统与核心运行工具\n" +
                "• 可视化的 Project Settings 统一配置与模块开关\n\n" +
                "框架目标是提供清晰、规范、可扩展、高可维护性的工程结构。",
                FFEditorStyles.Description);

            GUILayout.Space(14);

            // ===== Quick Links =====
            EditorGUILayout.LabelField("项目配置列表 (Modules)", FFEditorStyles.SectionTitle);
            GUILayout.Space(4);

            EditorGUILayout.LabelField(
                "• 00 Framework（全局配置与模块开关）\n" +
                "• 10 Data Pipeline（数据管线配置，含二进制加密）\n" +
                "• 11 Save System（存档系统配置，含独立加密与压缩）\n" +
                "• Resource Backend（资源后端配置：Resources / AssetBundle / Addressables / Custom）\n" +
                "• UI Settings（UI 系统配置）\n" +
                "• Input System（输入系统配置）\n" +
                "• Audio（音频系统配置）\n" +
                "• Localization（本地化系统配置）",
                FFEditorStyles.Description);

            GUILayout.Space(14);

            // ===== Version =====
            EditorGUILayout.LabelField("版本信息 (Version)", FFEditorStyles.SectionTitle);
            GUILayout.Space(4);

            EditorGUILayout.LabelField($"Framework Version: {Runtime.Environments.EnvironmentState.FrameworkVersion}",
                FFEditorStyles.Description);

            GUILayout.Space(6);
            
            GUILayout.BeginHorizontal();

            if (GUILayout.Button("立即检查更新", FFEditorStyles.SmallButton, GUILayout.Width(120)))
                UpdateCheckUtil.CheckUpdateManual();

            if (GUILayout.Button("强制重装最新版", FFEditorStyles.SmallButton, GUILayout.Width(120)))
                UpdateCheckUtil.ForceUpdateLatest();

            GUILayout.EndHorizontal();
            
            GUILayout.Space(14);

            // ===== Footer =====
            EditorGUILayout.LabelField(
                "作者：Finkkk\n" +
                "仓库：https://github.com/finkkk/Fink-Framework\n",
                FFEditorStyles.Description);

            GUILayout.EndVertical();

            GUILayout.Space(20);

            FFEditorGUI.Center(() =>
            {
                GUILayout.Label("Copyright © 2025 Fink Framework", FFEditorStyles.Footer);
            });
        }
    }
}
