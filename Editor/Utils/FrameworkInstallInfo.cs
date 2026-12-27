using System;
using System.IO;
using UnityEditor.Compilation;
using UnityEditor.PackageManager;

namespace FinkFramework.Editor.Utils
{
    /// <summary>定位编辑器程序集所属的框架。包内资源只读，业务输出路径不随安装方式变化。</summary>
    internal static class FrameworkInstallInfo
    {
        internal const string AssetsRoot = "Assets/FinkFramework";
        internal const string PackageName = "com.finkkk.finkframework";
        private const string EditorDefinition = "/Editor/FinkFramework.Editor.asmdef";

        // 程序集重载后重新定位。更新器替换 Assets 目录期间，仍保留当前程序集的来源。
        private static string root;
        internal static string Root => root ??= ResolveRoot();

        private static string ResolveRoot()
        {
            var assembly = typeof(FrameworkInstallInfo).Assembly;
            var package = PackageInfo.FindForAssembly(assembly);
            if (package != null)
                return package.assetPath;

            string path = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly.GetName().Name)
                ?.Replace('\\', '/');
            return path != null && path.EndsWith(EditorDefinition, StringComparison.Ordinal)
                ? path[..^EditorDefinition.Length]
                : null;
        }

        internal static bool IsPackage => Root?.StartsWith("Packages/", StringComparison.Ordinal) == true;

        // 不将资源根路径用作更新目标。双装、来源不明和非标准安装均禁止覆盖。
        internal static bool CanUseLegacyUpdater => Root == AssetsRoot
            && PackageInfo.FindForAssetPath("Packages/" + PackageName) == null;

        internal static bool CanStartLegacyUpdate => CanUseLegacyUpdater
            && File.Exists(AssetsRoot + EditorDefinition);

        internal static string EditorResource(string relativePath) => $"{Root}/Editor/EditorResources/{relativePath}";

        internal static bool Contains(string assetPath) =>
            Root != null && assetPath.StartsWith(Root + "/", StringComparison.Ordinal);
    }
}
