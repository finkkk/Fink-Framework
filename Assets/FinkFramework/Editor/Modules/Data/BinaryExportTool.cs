using System.IO;
using FinkFramework.Runtime.Data;
using FinkFramework.Runtime.Settings.Loaders;
using FinkFramework.Runtime.Utils;

namespace FinkFramework.Editor.Modules.Data
{
    /// <summary>
    /// 独立的二进制导出工具（支持加密 / 明文）。
    /// </summary>
    public static class BinaryExportTool
    {
        /// <summary>
        /// 导出二进制数据。保留原有公开签名，兼容已有调用方。
        /// </summary>
        public static void ExportBinary(object container, string binaryPath)
        {
            TryExportBinary(container, binaryPath);
        }

        public static bool TryExportBinary(object container, string binaryPath)
        {
            try
            {
                // 自动创建目录
                PathUtil.EnsureDirectory(binaryPath);

                // 执行保存并在失败时抛异常，避免吞错后误报导出成功。
                DataUtil.SaveOrThrow(binaryPath, container);

                string mode = DataSettingsRuntimeLoader.Current.EnableEncryption ? "加密二进制" : "二进制（明文）";
                LogUtil.Success("DataBinaryTool", $"已生成 {mode} 数据：{binaryPath}");
                return true;
            }
            catch (System.Exception ex)
            {
                LogUtil.Error("DataBinaryTool", $"Binary 导出失败：{binaryPath} → {ex.Message}");
                return false;
            }
        }
    }
}
