using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using FinkFramework.Runtime.ResLoad.Base;
using FinkFramework.Runtime.Utils;
using UnityEngine;
using UnityEngine.Networking;
using Object = UnityEngine.Object;

namespace FinkFramework.Runtime.ResLoad.Providers
{
    /// <summary>
    /// 网络资源 Provider（支持 http:// 与 https://）
    /// 支持类型：
    /// - TextAsset
    /// - Texture2D
    /// - AudioClip（wav/ogg/mp3）
    /// - AssetBundle
    /// - byte[]（当前 IResProvider 的 UnityEngine.Object 泛型约束下不可直接调用，
    ///   需要单独的字节读取 API）
    /// </summary>
    public sealed class WebProvider : IResProvider
    {
        /// <summary> 保存正在运行的请求（用于获取下载进度） </summary>
        private readonly Dictionary<string, UnityWebRequestAsyncOperation> ops = new();

        /// <summary>
        /// 同步加载（Web 无法同步）
        /// </summary>
        public T Load<T>(string url) where T : Object
        {
            LogUtil.Error("WebProvider",$"不支持同步加载网络资源，请使用 LoadAsync！URL = {url}");
            return null;
        }


        /// <summary>
        /// 异步加载（业务主入口）
        /// </summary>
        public async UniTask<T> LoadAsync<T>(string url) where T : Object
        {
            Type t = typeof(T);
            UnityWebRequest req = CreateRequestForType(t, url);

            if (req == null)
            {
                LogUtil.Error("WebProvider",$"不支持的资源类型: {t.Name}");
                return null;
            }
            req.timeout = 30;
            try
            {
                // 记录请求（用于进度条）。
                var op = req.SendWebRequest();
                ops[url] = op;
                await op.ToUniTask();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    LogUtil.Error("WebProvider",$"网络加载失败: {url} => {req.error}");
                    return null;
                }

                return ParseResult<T>(req, url);
            }
            catch (Exception exception)
            {
                LogUtil.Error("WebProvider", $"网络加载异常: {url} => {exception}");
                return null;
            }
            finally
            {
                ops.Remove(url);
                req.Dispose();
            }
        }

        /// <summary>
        /// 创建不同类型的请求
        /// </summary>
        private UnityWebRequest CreateRequestForType(Type t, string url)
        {
            if (t == typeof(Texture2D))
                return UnityWebRequestTexture.GetTexture(url);

            if (t == typeof(AssetBundle))
                return UnityWebRequestAssetBundle.GetAssetBundle(url);

            if (t == typeof(AudioClip))
            {
                AudioType type = GetAudioTypeFromExtension(url);
                var audioReq = UnityWebRequestMultimedia.GetAudioClip(url, type);
                // streamAudio 必须在 SendWebRequest 之前设置才生效。
                if (audioReq.downloadHandler is DownloadHandlerAudioClip audioHandler)
                    audioHandler.streamAudio = false;
                return audioReq;
            }

            if (t == typeof(TextAsset))
                return UnityWebRequest.Get(url);

            return null;
        }

        /// <summary>
        /// 根据实际类型构造结果对象
        /// </summary>
        private T ParseResult<T>(UnityWebRequest req, string url) where T : Object
        {
            Type t = typeof(T);

            // Texture2D
            if (t == typeof(Texture2D))
            {
                Texture2D tex = DownloadHandlerTexture.GetContent(req);
                if (!tex)
                    return null;
                tex.name = url;
                return tex as T;
            }

            // AssetBundle
            if (t == typeof(AssetBundle))
            {
                return DownloadHandlerAssetBundle.GetContent(req) as T;
            }

            // AudioClip
            if (t == typeof(AudioClip))
            {
                var clip = DownloadHandlerAudioClip.GetContent(req);
                if (!clip)
                    return null;
                clip.name = url;
                return clip as T;
            }

            // TextAsset
            if (t == typeof(TextAsset))
            {
                string text = req.downloadHandler.text;
                return new TextAsset(text) as T;
            }

            LogUtil.Error("WebProvider",$"不支持的解析类型: {t.Name}");
            return null;
        }

        /// <summary>
        /// 进度查询
        /// </summary>
        public bool TryGetProgress(string url, out float progress)
        {
            if (ops.TryGetValue(url, out var op))
            {
                progress = op.progress;
                return true;
            }

            progress = 0;
            return false;
        }

        /// <summary>
        /// 网络资源永远假定存在（真正结果由请求决定）
        /// </summary>
        public bool Exists(string path) => true;

        public void Unload(string url)
        {
            // 网络资源不需要卸载
        }

        public void Clear()
        {
            ops.Clear();
        }

        /// <summary>
        /// 工具：根据 URL 推断音频类型
        /// </summary>
        private AudioType GetAudioTypeFromExtension(string url)
        {
            string pathPart = url ?? string.Empty;
            if (Uri.TryCreate(url, UriKind.Absolute, out Uri uri))
            {
                pathPart = uri.AbsolutePath;
            }
            else
            {
                int queryIdx = pathPart.IndexOfAny(new[] { '?', '#' });
                if (queryIdx >= 0)
                    pathPart = pathPart[..queryIdx];
            }

            string ext = System.IO.Path.GetExtension(pathPart).ToLowerInvariant();

            return ext switch
            {
                ".mp3" => AudioType.MPEG,
                ".ogg" => AudioType.OGGVORBIS,
                ".wav" => AudioType.WAV,
                _ => AudioType.UNKNOWN
            };
        }
    }
}
