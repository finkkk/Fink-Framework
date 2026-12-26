#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FinkFramework.Runtime.Utils;
using UnityEditor;
using UnityEngine;

namespace FinkFramework.Editor.Utils
{
    /// <summary>
    /// 项目统计工具（Editor-only）
    /// </summary>
    public static class ProjectStatUtil
    {
        // Console 使用低饱和配色，保证暗色主题下层级清晰而不刺眼。
        private const string ConsoleReportTitleColor = "#B9C2C8";
        private const string ConsoleSectionTitleColor = "#3D8747";
        private const string ConsoleLabelColor = "#9AA7AD";
        private const string ConsoleValueColor = "#D7DCDE";

        public class StatOptions
        {
            #region ===== 项目统计选项 =====

            /// <summary>
            /// 是否启用代码统计（C# / Shader 行数）
            /// </summary>
            public bool countCode;

            /// <summary>
            /// 是否仅统计指定脚本目录（而非整个 Assets）
            /// </summary>
            public bool onlyTargetScriptFolder;

            /// <summary>
            /// 指定脚本统计目录（相对于 Assets，例如 "Scripts"）
            /// </summary>
            public string scriptFolderPath;

            /// <summary>
            /// 是否统计 Shader 行数
            /// </summary>
            public bool countShader;

            /// <summary>
            /// 是否统计材质资源
            /// </summary>
            public bool countMaterial;

            /// <summary>
            /// 是否统计模型资源（fbx / obj / glb）
            /// </summary>
            public bool countModel;

            /// <summary>
            /// 是否统计音频资源
            /// </summary>
            public bool countAudio;

            /// <summary>
            /// 是否统计 Prefab 资源
            /// </summary>
            public bool countPrefab;

            /// <summary>
            /// 是否统计场景资源
            /// </summary>
            public bool countScene;

            /// <summary>
            /// 是否统计 Addressables 资源组
            /// </summary>
            public bool countAddressables;

            /// <summary>
            /// 是否统计 AssetBundle 资源
            /// </summary>
            public bool countAssetBundle;

            /// <summary>
            /// 是否统计图片 / 纹理资源
            /// </summary>
            public bool countTexture;

            #endregion

            #region ===== 数据归档（总开关） =====

            /// <summary>
            /// 是否启用数据归档功能
            /// 启用后才允许执行统计数据导出 / 源码导出
            /// </summary>
            public bool enableArchive;

            #endregion

            #region ===== 统计数据归档 =====

            /// <summary>
            /// 是否导出项目统计文本
            /// </summary>
            public bool exportStatReport;

            /// <summary>
            /// 统计数据导出目录（绝对路径）
            /// 导出文件名将自动按时间生成
            /// 例如：ProjectStat_yyyyMMdd_HHmmss.txt
            /// </summary>
            public string statExportDir;

            #endregion
            
            #region ===== 源码归档导出 =====

            /// <summary>
            /// 是否导出项目源码文本
            /// </summary>
            public bool exportSourceCode;

            /// <summary>
            /// 参与源码导出的文件夹路径列表（相对于 Assets）
            /// 例如："Scripts"、"FinkFramework"
            /// </summary>
            public List<string> sourceCodeFolders = new();

            /// <summary>
            /// 是否包含 Editor 目录下的代码
            /// </summary>
            public bool includeEditor;

            /// <summary>
            /// 是否在每个源码块前写入文件路径说明
            /// </summary>
            public bool addFilePathHeader;

            /// <summary>
            /// 源码文本导出目录（绝对路径）
            /// 导出文件名将自动按时间生成
            /// 例如：SourceCode_yyyyMMdd_HHmmss.txt
            /// </summary>
            public string sourceExportDir;

            #endregion
        }


        #region 数据统计部分
        
        /// <summary>
        /// 生成纯文本统计报告，用于导出到文件。
        /// </summary>
        public static string GenerateReport(StatOptions options)
        {
            return GenerateReport(options, false);
        }

        /// <summary>
        /// 生成带 Console 富文本标题的统计报告。
        /// 仅用于 Unity Console，不应直接写入纯文本归档文件。
        /// </summary>
        public static string GenerateConsoleReport(StatOptions options)
        {
            return GenerateReport(options, true);
        }

        private static string GenerateReport(StatOptions options, bool useRichText)
        {
            StringBuilder sb = new StringBuilder();

            sb.AppendLine(FormatReportTitle(useRichText));
            sb.AppendLine();
            string timeSectionTitle = FormatSectionTitle("统计时间", useRichText);
            sb.AppendLine(timeSectionTitle);
            AppendStatValue(sb, System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), useRichText);
            sb.AppendLine();
            
            // 一次性枚举
            var allFiles = Directory.GetFiles(
                Application.dataPath,
                "*.*",
                SearchOption.AllDirectories
            );

            if (options.countCode)
                AppendCodeStats(sb, options, allFiles, useRichText);

            AppendAssetStats(sb, options, allFiles, useRichText);

            sb.AppendLine(FormatSeparator(useRichText));
            return sb.ToString();
        }

        private static string FormatReportTitle(bool useRichText)
        {
            const string title = "========== 项目统计数据 ==========";
            return useRichText
                ? $"<color={ConsoleReportTitleColor}><b>{title}</b></color>"
                : title;
        }

        private static string FormatSectionTitle(string title, bool useRichText)
        {
            string plainTitle = $"[{title}]";
            return useRichText
                ? $"<color={ConsoleSectionTitleColor}><b>{plainTitle}</b></color>"
                : plainTitle;
        }

        private static string FormatSeparator(bool useRichText)
        {
            const string separator = "==============================";
            return useRichText
                ? $"<color={ConsoleReportTitleColor}>{separator}</color>"
                : separator;
        }

        private static void AppendStatValue(StringBuilder sb, string value, bool useRichText)
        {
            sb.AppendLine(
                useRichText
                    ? $"  <color={ConsoleValueColor}>{value}</color>"
                    : $"  {value}");
        }

        private static void AppendStatLine(
            StringBuilder sb,
            string label,
            object value,
            bool useRichText)
        {
            string valueText = value?.ToString() ?? string.Empty;
            sb.AppendLine(
                useRichText
                    ? $"  <color={ConsoleLabelColor}>{label}：</color><color={ConsoleValueColor}>{valueText}</color>"
                    : $"  {label}：{valueText}");
        }

        private static void AppendCodeStats(
            StringBuilder sb,
            StatOptions options,
            string[] allFiles,
            bool useRichText)
        {
            if (!options.countCode)
                return;

            sb.AppendLine(FormatSectionTitle("代码统计", useRichText));

            string codeRoot = options.onlyTargetScriptFolder && !string.IsNullOrWhiteSpace(options.scriptFolderPath)
                ? Path.Combine(Application.dataPath, options.scriptFolderPath)
                : Application.dataPath;

            string normalizedRoot = codeRoot.Replace('\\', '/').TrimEnd('/') + "/";
            int csLines = 0;
            int shaderLines = 0;

            foreach (var file in allFiles)
            {
                string normalizedFile = file.Replace('\\', '/');
                if (!normalizedFile.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                    csLines += File.ReadLines(file).Count();
                else if (options.countShader && file.EndsWith(".shader", StringComparison.OrdinalIgnoreCase))
                    shaderLines += File.ReadLines(file).Count();
            }

            AppendStatLine(sb, "C# 行数", csLines, useRichText);

            if (options.countShader)
                AppendStatLine(sb, "Shader 行数", shaderLines, useRichText);

            sb.AppendLine();
        }

        private static void AppendAssetStats(
            StringBuilder sb,
            StatOptions options,
            string[] allFiles,
            bool useRichText)
        {
            bool hasAssetContent =
                options.countMaterial ||
                options.countModel ||
                options.countAudio ||
                options.countPrefab ||
                options.countScene ||
                options.countAddressables ||
                options.countAssetBundle ||
                options.countTexture ;

            if (!hasAssetContent)
                return;

            sb.AppendLine(FormatSectionTitle("资产统计", useRichText));

            int matCount = 0;
            int modelCount = 0;
            int audioCount = 0;
            int prefabCount = 0;
            int sceneCount = 0;
            int textureCount = 0;
            int abCount = 0;
            string normalizedDataPath = options.countAssetBundle
                ? Application.dataPath.Replace('\\', '/').TrimEnd('/')
                : null;

            foreach (string file in allFiles)
            {
                if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    continue;

                string ext = Path.GetExtension(file);
                if (options.countMaterial && ext.Equals(".mat", StringComparison.OrdinalIgnoreCase))
                    matCount++;
                else if (options.countModel && (ext.Equals(".fbx", StringComparison.OrdinalIgnoreCase) || ext.Equals(".obj", StringComparison.OrdinalIgnoreCase) || ext.Equals(".glb", StringComparison.OrdinalIgnoreCase)))
                    modelCount++;
                else if (options.countAudio && (ext.Equals(".wav", StringComparison.OrdinalIgnoreCase) || ext.Equals(".mp3", StringComparison.OrdinalIgnoreCase) || ext.Equals(".ogg", StringComparison.OrdinalIgnoreCase)))
                    audioCount++;
                else if (options.countPrefab && ext.Equals(".prefab", StringComparison.OrdinalIgnoreCase))
                    prefabCount++;
                else if (options.countScene && ext.Equals(".unity", StringComparison.OrdinalIgnoreCase))
                    sceneCount++;
                else if (options.countTexture && (ext.Equals(".png", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".tga", StringComparison.OrdinalIgnoreCase) || ext.Equals(".psd", StringComparison.OrdinalIgnoreCase) || ext.Equals(".exr", StringComparison.OrdinalIgnoreCase) || ext.Equals(".hdr", StringComparison.OrdinalIgnoreCase)))
                    textureCount++;

                if (options.countAssetBundle)
                {
                    string normalizedFile = file.Replace('\\', '/');
                    if (normalizedFile.StartsWith(normalizedDataPath, StringComparison.OrdinalIgnoreCase))
                    {
                        string assetPath = "Assets" + normalizedFile.Substring(normalizedDataPath.Length);
                        var importer = AssetImporter.GetAtPath(assetPath);
                        if (importer && !string.IsNullOrEmpty(importer.assetBundleName))
                            abCount++;
                    }
                }
            }

            if (options.countMaterial)
                AppendStatLine(sb, "材质", matCount, useRichText);
            if (options.countModel)
                AppendStatLine(sb, "模型", modelCount, useRichText);
            if (options.countAudio)
                AppendStatLine(sb, "音频", audioCount, useRichText);
            if (options.countPrefab)
                AppendStatLine(sb, "Prefab", prefabCount, useRichText);
            if (options.countScene)
                AppendStatLine(sb, "场景", sceneCount, useRichText);
            if (options.countTexture)
                AppendStatLine(sb, "图片/纹理", textureCount, useRichText);
            if (options.countAddressables)
            {
                string[] guids = AssetDatabase.FindAssets("t:AddressableAssetGroup");
                AppendStatLine(sb, "Addressables 组", guids.Length, useRichText);
            }
            if (options.countAssetBundle)
                AppendStatLine(sb, "AssetBundle 资源", abCount, useRichText);

            sb.AppendLine();
        }
        
        #endregion
        
        #region 源码导出部分

        public static void ExportCode(StatOptions options, string outputPath)
        {
            // 总开关 + 子模块开关
            if (!options.enableArchive || !options.exportSourceCode)
                return;

            if (options.sourceCodeFolders == null || options.sourceCodeFolders.Count == 0)
            {
                return;
            }

            var csFiles = CollectCsFiles(options);

            if (csFiles.Count == 0)
            {
                LogUtil.Warn("ProjectStatUtil", "已跳过执行源码归档导出：未发现符合条件的 C# 文件。");
                return;
            }

            ExportAsPlainText(csFiles, options, outputPath);
        }
        
        private static List<string> CollectCsFiles(StatOptions options)
        {
            var allCs = Directory.GetFiles(
                Application.dataPath,
                "*.cs",
                SearchOption.AllDirectories
            );

            var result = new List<string>();

            foreach (var file in allCs)
            {
                var normalized = PathUtil.NormalizePath(file);

                if (!IsInSourceFolders(normalized, options.sourceCodeFolders))
                    continue;

                if (!options.includeEditor && normalized.Contains("/Editor/"))
                    continue;

                result.Add(file);
            }

            return result;
        }
        
        private static bool IsInSourceFolders(string file, List<string> folders)
        {
            foreach (var folder in folders)
            {
                var full = PathUtil.NormalizePath(
                    Path.Combine(Application.dataPath, folder)
                );

                if (file.StartsWith(full + "/") || file == full)
                    return true;
            }

            return false;
        }
        
        private static void ExportAsPlainText(List<string> files, StatOptions options, string outputPath)
        {
            var sb = new StringBuilder();
            files.Sort(System.StringComparer.Ordinal);
            string normalizedDataPath = Application.dataPath.Replace('\\', '/').TrimEnd('/');
            foreach (var file in files)
            {
                if (options.addFilePathHeader)
                {
                    string normalizedFile = file.Replace('\\', '/');
                    string assetPath = normalizedFile.StartsWith(normalizedDataPath, StringComparison.OrdinalIgnoreCase)
                        ? "Assets" + normalizedFile.Substring(normalizedDataPath.Length)
                        : normalizedFile;
                    sb.AppendLine("====================================");
                    sb.AppendLine($"文件: {assetPath}");
                    sb.AppendLine("====================================");
                    sb.AppendLine();
                }

                sb.AppendLine(File.ReadAllText(file));
                sb.AppendLine();
                sb.AppendLine();
            }
            PathUtil.EnsureDirectory(outputPath);
            File.WriteAllText(outputPath, sb.ToString(), new UTF8Encoding(false));
        }
        
        #endregion

        #region 归档编排部分

        public static void Archive(StatOptions options)
        {
            if (!options.enableArchive)
                return;

            string timeStamp = System.DateTime.Now.ToString("yyyyMMdd_HHmmss");

            // ===== 统计数据归档 =====
            if (options.exportStatReport)
            {
                if (string.IsNullOrEmpty(options.statExportDir))
                {
                    LogUtil.Warn("ProjectStatUtil", "已跳过统计数据归档：未指定统计导出目录。");
                }
                else
                {
                    string statPath = Path.Combine(options.statExportDir, $"ProjectStat_{timeStamp}.txt");

                    Directory.CreateDirectory(
                        Path.GetDirectoryName(statPath) ?? string.Empty
                    );

                    File.WriteAllText(statPath, GenerateReport(options), new UTF8Encoding(false));
                }
            }

            // ===== 源码归档 =====
            if (options.exportSourceCode)
            {
                if (string.IsNullOrEmpty(options.sourceExportDir))
                {
                    LogUtil.Warn("ProjectStatUtil", "已跳过源码归档：未指定源码导出目录。");
                }
                else
                {
                    string sourcePath = Path.Combine(
                        options.sourceExportDir,
                        $"SourceCode_{timeStamp}.txt"
                    );

                    ExportCode(options, sourcePath);
                }
            }
            
            AssetDatabase.Refresh();
        }

        #endregion
    }
}
#endif
