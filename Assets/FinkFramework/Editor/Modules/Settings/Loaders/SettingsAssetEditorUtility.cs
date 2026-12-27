using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FinkFramework.Editor.Modules.Settings.Loaders
{
    /// <summary>模块配置共用的资产创建与引用绑定，仅供编辑器主线程使用。</summary>
    internal static class SettingsAssetEditorUtility
    {
        private static int batchSaveDepth;
        private static bool batchHasDirty;

        /// <summary>开启批量绑定保存作用域，延迟到最外层结束时统一执行一次 AssetDatabase.SaveAssets()。</summary>
        internal static void BeginBatchSave() => batchSaveDepth++;

        /// <summary>结束批量绑定保存作用域；若期间存在脏配置则触发一次统一保存。</summary>
        internal static void EndBatchSave()
        {
            if (batchSaveDepth <= 0)
                return;

            batchSaveDepth--;
            if (batchSaveDepth == 0 && batchHasDirty)
            {
                batchHasDirty = false;
                AssetDatabase.SaveAssets();
            }
        }

        internal static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset) return asset;
            if (IsOccupied(path))
                throw new InvalidOperationException($"配置路径已被占用或类型不是 {typeof(T).Name}，未覆盖：{path}");
            string folder = path.Substring(0, path.LastIndexOf('/'));
            string[] parts = folder.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    if (IsOccupied(next) || string.IsNullOrEmpty(AssetDatabase.CreateFolder(current, parts[i])))
                        throw new InvalidOperationException($"无法创建配置目录：{next}");
                }
                current = next;
            }
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            // 导入期间数据库索引可能尚未更新，只清理未持久化的临时对象。
            if (!EditorUtility.IsPersistent(asset))
            {
                UnityEngine.Object.DestroyImmediate(asset);
                throw new InvalidOperationException($"无法创建配置：{path}");
            }
            return asset;
        }

        internal static T Bind<T>(
            ScriptableObject owner,
            T current,
            string path,
            Action<T> assign,
            bool saveImmediately = true)
            where T : ScriptableObject
        {
            if (!owner) throw new ArgumentNullException(nameof(owner));
            if (current) return current;
            var asset = LoadOrCreate<T>(path);
            Undo.RecordObject(owner, "绑定模块配置");
            assign(asset);
            EditorUtility.SetDirty(owner);
            if (saveImmediately)
            {
                if (batchSaveDepth > 0)
                    batchHasDirty = true;
                else
                    AssetDatabase.SaveAssets();
            }
            return asset;
        }

        // 仅遗留 .meta 不代表资产仍存在，允许 Unity 复用该 GUID 补建缺失配置。
        private static bool IsOccupied(string path) => File.Exists(path) || Directory.Exists(path)
            || AssetDatabase.LoadMainAssetAtPath(path);
    }
}
