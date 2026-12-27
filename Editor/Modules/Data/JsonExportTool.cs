using System.IO;
using FinkFramework.Runtime.Data;
using FinkFramework.Runtime.Utils;
using Newtonsoft.Json;

namespace FinkFramework.Editor.Modules.Data
{
    /// <summary>
    /// 负责导出 JSON（真实数据）的独立工具类。
    /// </summary>
    public class JsonExportTool
    {
        /// <summary>
        /// 导出 JSON。保留原有公开签名，兼容已有调用方。
        /// </summary>
        public static void ExportJson(object container, string jsonPath)
        {
            TryExportJson(container, jsonPath);
        }

        public static bool TryExportJson(object container, string jsonPath)
        {
            try
            {
                // 复用 DataUtil 的转换器配置（包含 DecimalConverter），避免导出与运行时不一致。
                var settings = DataUtil.GetJsonSettings();
                var json = JsonConvert.SerializeObject(container, settings);

                PathUtil.EnsureDirectory(jsonPath);
                // 不写 BOM，保证 Android/iOS 通过 UnityWebRequest 读取后可直接解析。
                File.WriteAllText(jsonPath, json, new System.Text.UTF8Encoding(false));

                LogUtil.Success("DataJsonTool", $"已生成 JSON 数据：{jsonPath}");
                return true;
            }
            catch (System.Exception ex)
            {
                LogUtil.Error("DataJsonTool", $"JSON 导出失败：{ex.Message}");
                return false;
            }
        }
    }
}