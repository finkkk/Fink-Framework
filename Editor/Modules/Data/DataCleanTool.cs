using System;
using System.IO;
using FinkFramework.Runtime.Data;
using FinkFramework.Runtime.Utils;
using UnityEditor;
using UnityEngine;

namespace FinkFramework.Editor.Modules.Data
{
    public class DataCleanTool
    {
        /// <summary>
        /// 清空生成的数据文件和本地缓存。保留原有公开签名，兼容已有调用方。
        /// </summary>
        public static void ClearExportedData()
        {
            TryClearExportedData();
        }

        public static bool TryClearExportedData()
        {
            string persistentPath = Path.Combine(Application.persistentDataPath, "FinkFramework_Data");
            string streamingPath = Path.Combine(Application.streamingAssetsPath, "FinkFramework_Data");
            string externalDataPath = Path.Combine(DataPipelinePath.ProjectRoot, "FinkFramework_Data/AutoExport");
            try
            {
                if (Directory.Exists(externalDataPath))
                    ClearDirectory(externalDataPath);
                else
                {
                    Directory.CreateDirectory(externalDataPath);
                    LogUtil.Warn("DataCleanTool", $"未发现目录，已自动创建: {externalDataPath}");
                }
                if (Directory.Exists(persistentPath))
                    ClearDirectory(persistentPath);
                ClearStreamingExports(streamingPath);
                AssetDatabase.Refresh();
                return true;
            }
            catch (Exception ex)
            {
                LogUtil.Error("DataCleanTool", $"清空数据失败: {ex.Message}");
                return false;
            }
        }

        private static void ClearStreamingExports(string streamingPath)
        {
            // 普通数据表的两种导出格式共用清单，切换模式时也需要清掉上一种格式的产物。
            foreach (string directory in new[] { "DataBinary", "DataJson" })
            {
                string path = Path.Combine(streamingPath, directory);
                if (Directory.Exists(path)) ClearDirectory(path);
            }

            string manifest = Path.Combine(streamingPath, "data-manifest.json");
            if (File.Exists(manifest))
            {
                File.Delete(manifest);
                LogUtil.Success("DataCleanTool", $"已删除数据表清单: {manifest}");
            }
        }

        private static void ClearDirectory(string path)
        {
            // 仅清空目录内容而保留目录本身，避免删除 Assets 目录下的 .meta 文件并改变 GUID。
            foreach (string file in Directory.GetFiles(path))
                File.Delete(file);
            foreach (string dir in Directory.GetDirectories(path))
                Directory.Delete(dir, true);
            LogUtil.Success("DataCleanTool", $"已清空目录: {path}");
        }
    }
}
