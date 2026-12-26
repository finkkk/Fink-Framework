using System;
using System.IO;
using Cysharp.Threading.Tasks;
using FinkFramework.Runtime.ResLoad.Base;
using FinkFramework.Runtime.Utils;
using UnityEngine;
using UnityEngine.Networking;
using Object = UnityEngine.Object;
// ReSharper disable HeuristicUnreachableCode
#pragma warning disable CS0162 // 检测到不可到达的代码

namespace FinkFramework.Runtime.ResLoad.Providers
{
    /// <summary>
    /// PC本地文件提供器（支持 file:// 前缀）  PC专用！！！！
    /// 支持类型：
    /// - TextAsset（.txt、.json、.xml、.ini、任何文本文件）
    /// - Texture2D
    /// - AudioClip（wav/ogg/mp3）
    /// - AssetBundle
    ///
    /// 注意：接口的泛型类型约束为 UnityEngine.Object，因此 byte[] 不能通过当前
    /// IResProvider 泛型入口直接加载；如需原始字节，应另加明确的字节读取 API。
    /// </summary>
    public sealed class FileProvider : IResProvider
    {
        /// <summary>
        /// 同步加载（仅用于小文件，不建议加载大资源 可加载 wav，但不支持 mp3/ogg）
        /// </summary>
        public T Load<T>(string path) where T : Object
        {
#if UNITY_ANDROID || UNITY_IOS || UNITY_WEBGL
    LogUtil.Error("FileProvider", "FileProvider 是 PC 专用，移动端禁止使用！");
    throw new NotSupportedException("FileProvider is PC only.");
#endif
            
            Type t = typeof(T);
            if (!IsSupportedType(t))
            {
                LogUtil.Error("FileProvider", $"不支持加载类型: {t.Name}");
                return null;
            }

            if (!File.Exists(path))
            {
                LogUtil.Error("FileProvider",$"文件不存在: {path}");
                return null;
            }
            
            if (t == typeof(AudioClip))
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext != ".wav")
                {
                    LogUtil.Error("FileProvider","AudioClip 同步加载仅支持 .wav，请使用 LoadAsync 加载 mp3/ogg！");
                    return null;
                }

                // 同步解析 wav
                byte[] bytes = File.ReadAllBytes(path);
                return CreateWavClip(bytes, Path.GetFileName(path)) as T;
            }

            byte[] data = File.ReadAllBytes(path);
            return ConvertBytesSync<T>(data, path);
        }

        /// <summary>
        /// 异步加载（推荐）
        /// </summary>
        public async UniTask<T> LoadAsync<T>(string path) where T : Object
        {
#if UNITY_ANDROID || UNITY_IOS || UNITY_WEBGL
    LogUtil.Error("FileProvider", "FileProvider 是 PC 专用，移动端禁止使用！");
    throw new NotSupportedException("FileProvider is PC only.");
#endif
            
            Type t = typeof(T);
            if (!IsSupportedType(t))
            {
                LogUtil.Error("FileProvider", $"不支持加载类型: {t.Name}");
                return null;
            }

            if (!File.Exists(path))
            {
                LogUtil.Error("FileProvider",$"文件不存在: {path}");
                return null;
            }

            // AudioClip 独立处理（支持 wav/mp3/ogg）
            if (t == typeof(AudioClip))
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                AudioType audioType = AudioType.WAV;

                if (ext == ".mp3") audioType = AudioType.MPEG;
                else if (ext == ".ogg") audioType = AudioType.OGGVORBIS;

                string url = new Uri(Path.GetFullPath(path)).AbsoluteUri;

                using var req = UnityWebRequestMultimedia.GetAudioClip(url, audioType);
                // streamAudio 必须在 SendWebRequest 之前设置。
                if (req.downloadHandler is DownloadHandlerAudioClip audioHandler)
                    audioHandler.streamAudio = false;
                await req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    LogUtil.Error("FileProvider",$"音频加载失败: {path} => {req.error}");
                    return null;
                }

                var clip = DownloadHandlerAudioClip.GetContent(req);
                if (!clip)
                    return null;
                clip.name = Path.GetFileName(path);
                return clip as T;
            }

            // 其它资源异步读取 bytes
            byte[] bytes = await File.ReadAllBytesAsync(path);
            // 文件读取可能在线程池完成；UnityEngine.Object 只能在主线程创建。
            await UniTask.SwitchToMainThread();
            return ConvertBytesAsync<T>(bytes, path);
        }

        /// <summary>
        /// 判断资源是否存在
        /// </summary>
        public bool Exists(string path) => File.Exists(path);

        /// <summary>
        /// 卸载资源（AssetBundle）
        /// </summary>
        public void Unload(string realPath)
        {
            // 本地文件不需要卸载
        }

        /// <summary>
        /// 清理缓存（FileProvider 无缓存）
        /// </summary>
        public void Clear()
        {
            // 本地文件不需要清理缓存
        }

        /// <summary>
        /// FileProvider 不需要进度（直接返回 false）
        /// </summary>
        public bool TryGetProgress(string url, out float progress)
        {
            progress = 0;
            return false;
        }

        #region 工具方法
        
        /// <summary>
        /// 同步资源解析（不允许出现 await）
        /// </summary>
        private T ConvertBytesSync<T>(byte[] bytes, string realPath) where T : Object
        {
            Type t = typeof(T);

            // TextAsset
            if (t == typeof(TextAsset))
                return new TextAsset(System.Text.Encoding.UTF8.GetString(bytes)) as T;

            // Texture2D
            if (t == typeof(Texture2D))
            {
                Texture2D tex = new Texture2D(2, 2);
                if (!tex.LoadImage(bytes))
                {
                    Object.Destroy(tex);
                    LogUtil.Error("FileProvider", $"图片解析失败: {realPath}");
                    return null;
                }
                tex.name = Path.GetFileName(realPath);
                return tex as T;
            }

            // AssetBundle
            if (t == typeof(AssetBundle))
                return AssetBundle.LoadFromMemory(bytes) as T;

            if (t == typeof(Object))
            {
                LogUtil.Error("FileProvider","不允许使用 Object 类型加载资源，请指定具体类型！");
                return null;
            }

            LogUtil.Error("FileProvider",$"不支持同步加载类型: {t.Name}");
            return null;
        }

        /// <summary>
        /// 异步资源解析
        /// </summary>
        private T ConvertBytesAsync<T>(byte[] bytes, string realPath) where T : Object
        {
            return ConvertBytesSync<T>(bytes, realPath); // 其它类型同步解析足够快
        }
        private static bool IsSupportedType(Type t)
        {
            return t == typeof(TextAsset)
                   || t == typeof(Texture2D)
                   || t == typeof(AssetBundle)
                   || t == typeof(AudioClip);
        }

        // WAV 同步解码（按 RIFF chunk 扫描 fmt / data，避免固定 44 字节偏移误读扩展头）
        private AudioClip CreateWavClip(byte[] wavData, string name)
        {
            if (wavData == null || wavData.Length < 44
                || wavData[0] != 'R' || wavData[1] != 'I' || wavData[2] != 'F' || wavData[3] != 'F'
                || wavData[8] != 'W' || wavData[9] != 'A' || wavData[10] != 'V' || wavData[11] != 'E')
            {
                LogUtil.Error("FileProvider", $"WAV 文件头无效: {name}");
                return null;
            }

            int channels = 0;
            int sampleRate = 0;
            short audioFormat = 0;
            short bitsPerSample = 0;
            int dataOffset = -1;
            int dataSize = 0;

            int pos = 12;
            while (pos + 8 <= wavData.Length)
            {
                string chunkId = System.Text.Encoding.ASCII.GetString(wavData, pos, 4);
                int chunkSize = BitConverter.ToInt32(wavData, pos + 4);
                if (chunkSize < 0 || pos + 8L + chunkSize > wavData.Length)
                    break;

                int bodyPos = pos + 8;
                if (chunkId == "fmt " && chunkSize >= 16)
                {
                    audioFormat = BitConverter.ToInt16(wavData, bodyPos);
                    channels = BitConverter.ToInt16(wavData, bodyPos + 2);
                    sampleRate = BitConverter.ToInt32(wavData, bodyPos + 4);
                    bitsPerSample = BitConverter.ToInt16(wavData, bodyPos + 14);
                }
                else if (chunkId == "data")
                {
                    dataOffset = bodyPos;
                    dataSize = chunkSize;
                }

                pos = bodyPos + chunkSize + (chunkSize & 1);
            }

            if (audioFormat != 1 || channels <= 0 || sampleRate <= 0 || bitsPerSample != 16 || dataOffset < 0 || dataSize <= 0)
            {
                LogUtil.Error("FileProvider", $"仅支持有效的 16-bit PCM WAV: {name}");
                return null;
            }

            int sampleCount = dataSize / 2;
            int frameCount = sampleCount / channels;
            if (frameCount <= 0)
            {
                LogUtil.Error("FileProvider", $"WAV 采样帧数无效: {name}");
                return null;
            }

            float[] floatData = new float[frameCount * channels];
            for (int i = 0; i < floatData.Length; i++)
            {
                short sample = BitConverter.ToInt16(wavData, dataOffset + i * 2);
                floatData[i] = sample / 32768f;
            }

            AudioClip clip = AudioClip.Create(name, frameCount, channels, sampleRate, false);
            clip.SetData(floatData, 0);
            return clip;
        }

        #endregion
    }
}
