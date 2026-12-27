using System;
using System.Collections.Generic;
using System.IO;
using Cysharp.Threading.Tasks;
using UnityEngine;
using FinkFramework.Runtime.ResLoad.Base;
using FinkFramework.Runtime.Settings.ScriptableObjects;
using FinkFramework.Runtime.Utils;
using Object = UnityEngine.Object;

namespace FinkFramework.Runtime.ResLoad.Providers
{
    /// <summary>
    /// AssetBundle 资源加载 Provider
    /// ------------------------------------
    /// Experimental / Advanced Backend
    ///
    /// - 仅负责本地 AssetBundle 加载
    /// - 不包含资源下载、版本管理、校验逻辑
    /// - 不推荐新项目首选
    ///
    /// 推荐方案：Addressables / Custom Backend
    /// </summary>
    public sealed class ABProvider : IResProvider
    {
        private AssetBundleManifest manifest;
        private bool initialized;
        
        private string builtInRootPath;
        private string hotfixRootPath;
        private bool enableHotfix;
        private string platformName;

        private readonly Dictionary<string, ABBundleInfo> bundleInfos = new();
        private readonly Dictionary<string, float> loadingProgress = new();
        private readonly Dictionary<string, UniTask> loadingTasks = new();

        #region 初始化
        
        /// <summary>
        /// 初始化 ABProvider（必须先调用）
        /// </summary>
        public void Initialize(AssetBundleBackendSettingsAsset settings)
        {
            if (initialized)
                return;

            if (!settings)
            {
                LogUtil.Error("ABProvider", "AssetBundleBackendSettingsAsset 为 null");
                return;
            }

            builtInRootPath = Path.Combine(
                Application.streamingAssetsPath,
                settings.BuiltInRootPath ?? string.Empty
            );

            hotfixRootPath = settings.HotfixRootPath;
            enableHotfix   = settings.EnableHotfix;
            platformName   = settings.PlatformName;

            if (LoadMainManifest())
                initialized = true;
        }
        
        private string ResolveBundlePath(string bundleName)
        {
            if (enableHotfix && !string.IsNullOrEmpty(hotfixRootPath))
            {
                string hotfixPath = Path.Combine(hotfixRootPath, bundleName);
                if (File.Exists(hotfixPath))
                    return hotfixPath;
            }

            return Path.Combine(builtInRootPath, bundleName);
        }

        private bool LoadMainManifest()
        {
            if (string.IsNullOrEmpty(platformName))
            {
                LogUtil.Error("ABProvider", "AssetBundle PlatformName 未配置");
                return false;
            }
            string path = Path.Combine(builtInRootPath, platformName);

            var bundle = AssetBundle.LoadFromFile(path);
            if (!bundle)
            {
                LogUtil.Error("ABProvider", $"主包加载失败: {path}");
                return false;
            }

            manifest = bundle.LoadAsset<AssetBundleManifest>("AssetBundleManifest");
            if (!manifest)
            {
                bundle.Unload(true);
                LogUtil.Error("ABProvider", $"主包中缺失 AssetBundleManifest: {path}");
                return false;
            }

            bundleInfos[platformName] = new ABBundleInfo
            {
                bundle = bundle,
                refCount = int.MaxValue,
                dependencies = Array.Empty<string>(),
                permanent = true
            };
            return true;
        }

        #endregion

        #region IResProvider

        public T Load<T>(string path) where T : Object
        {
            if (!initialized)
            {
                LogUtil.Error("ABProvider", "ABProvider 未初始化");
                return null;
            }
            
            if (!TryParsePath(path, out var bundleName, out var assetName))
                return null;

            // 1. 确保 AB 及依赖已物理加载
            if (!EnsureBundleLoaded(bundleName))
                return null;
            if (!bundleInfos.TryGetValue(bundleName, out var bundleInfo))
                return null;

            // 2. 引用计数 +1（逻辑 retain）
            RetainBundle(bundleName);

            // 3. 加载资源
            try
            {
                T asset = bundleInfo.bundle.LoadAsset<T>(assetName);
                if (!asset)
                    ReleaseBundle(bundleName);
                return asset;
            }
            catch
            {
                ReleaseBundle(bundleName);
                throw;
            }
        }

        public async UniTask<T> LoadAsync<T>(string path) where T : Object
        {
            if (!initialized)
            {
                LogUtil.Error("ABProvider", "ABProvider 未初始化");
                return null;
            }
            
            if (!TryParsePath(path, out var bundleName, out var assetName))
                return null;

            await EnsureBundleLoadedAsync(bundleName);
            if (!bundleInfos.TryGetValue(bundleName, out var bundleInfo))
                return null;

            RetainBundle(bundleName);

            try
            {
                var req = bundleInfo.bundle.LoadAssetAsync<T>(assetName);
                await req;
                T asset = req.asset as T;
                if (!asset)
                    ReleaseBundle(bundleName);
                return asset;
            }
            catch
            {
                ReleaseBundle(bundleName);
                throw;
            }
        }


        public bool Exists(string path)
        {
            if (!TryParsePath(path, out var bundleName, out _))
                return false;
            return File.Exists(ResolveBundlePath(bundleName));
        }

        public void Unload(string path)
        {
            if (!TryParsePath(path, out var bundleName, out _))
                return;
            ReleaseBundle(bundleName);
        }

        public void Clear()
        {
            var keys = new List<string>(bundleInfos.Keys);

            foreach (var key in keys)
            {
                var info = bundleInfos[key];
                if (!info.permanent)
                {
                    if (info.bundle)
                        info.bundle.Unload(false);
                    bundleInfos.Remove(key);
                }
            }

            loadingProgress.Clear();
            loadingTasks.Clear();
        }

        /// <summary>
        /// 释放包括常驻 manifest 包在内的全部 AssetBundle（用于关闭 Domain Reload 后的域重置）。
        /// </summary>
        public void DisposeAll()
        {
            foreach (var info in bundleInfos.Values)
            {
                if (info.bundle)
                    info.bundle.Unload(true);
            }

            bundleInfos.Clear();
            loadingProgress.Clear();
            loadingTasks.Clear();
            manifest = null;
            initialized = false;
        }

      
        public bool TryGetProgress(string path, out float progress)
        {
            if (!TryParsePath(path, out var bundleName, out _))
            {
                progress = 0f;
                return false;
            }

            return loadingProgress.TryGetValue(bundleName, out progress);
        }

        #endregion

        #region 核心加载逻辑

        private bool EnsureBundleLoaded(string bundleName)
        {
            if (bundleInfos.ContainsKey(bundleName))
                return true;

            if (loadingTasks.ContainsKey(bundleName))
            {
                // 不能在主线程同步等待异步 AssetBundle 请求，否则请求无法推进而形成死锁。
                LogUtil.Warn("ABProvider", $"AssetBundle 正在异步加载，跳过本次同步请求：{bundleName}");
                return false;
            }

            return LoadBundleInternal(bundleName);
        }

        private async UniTask EnsureBundleLoadedAsync(string bundleName)
        {
            if (bundleInfos.ContainsKey(bundleName))
                return;

            if (loadingTasks.TryGetValue(bundleName, out var task))
            {
                await task;
                return;
            }

            // Preserve 允许并发加载同一 AB 内的不同资源时重复 await 同一加载任务。
            var loadTask = LoadBundleInternalAsync(bundleName).Preserve();
            loadingTasks[bundleName] = loadTask;

            try
            {
                await loadTask;
            }
            finally
            {
                loadingTasks.Remove(bundleName);
            }
        }

        private bool LoadBundleInternal(string bundleName)
        {
            return LoadBundleInternal(bundleName, new HashSet<string>());
        }

        private bool LoadBundleInternal(string bundleName, HashSet<string> loadingChain)
        {
            if (!loadingChain.Add(bundleName))
            {
                LogUtil.Error("ABProvider", $"检测到 AssetBundle 循环依赖：{bundleName}");
                return false;
            }

            try
            {
                string path = ResolveBundlePath(bundleName);
                var bundle = AssetBundle.LoadFromFile(path);

                if (!bundle)
                {
                    LogUtil.Error("ABProvider", $"AB 加载失败: {bundleName}");
                    return false;
                }

                string[] deps = manifest != null
                    ? manifest.GetDirectDependencies(bundleName)
                    : Array.Empty<string>();

                foreach (var dep in deps)
                {
                    if (string.Equals(dep, bundleName, StringComparison.Ordinal))
                        continue;

                    if (!bundleInfos.ContainsKey(dep))
                    {
                        if (loadingTasks.ContainsKey(dep))
                        {
                            bundle.Unload(false);
                            LogUtil.Warn("ABProvider", $"AssetBundle 依赖正在异步加载，跳过同步请求：{bundleName} -> {dep}");
                            return false;
                        }

                        if (!LoadBundleInternal(dep, loadingChain) || !bundleInfos.ContainsKey(dep))
                        {
                            bundle.Unload(false);
                            LogUtil.Error("ABProvider", $"AssetBundle 依赖加载失败：{bundleName} -> {dep}");
                            return false;
                        }
                    }
                }

                bundleInfos[bundleName] = new ABBundleInfo
                {
                    bundle = bundle,
                    refCount = 0,
                    dependencies = deps
                };
                return true;
            }
            finally
            {
                loadingChain.Remove(bundleName);
            }
        }

        private async UniTask LoadBundleInternalAsync(string bundleName)
        {
            string path = ResolveBundlePath(bundleName);
            var req = AssetBundle.LoadFromFileAsync(path);

            try
            {
                while (!req.isDone)
                {
                    loadingProgress[bundleName] = req.progress;
                    await UniTask.Yield();
                }
            }
            finally
            {
                loadingProgress.Remove(bundleName);
            }

            if (!req.assetBundle)
            {
                LogUtil.Error("ABProvider", $"AB 异步加载失败: {bundleName}");
                return;
            }

            string[] deps = manifest != null
                ? manifest.GetDirectDependencies(bundleName)
                : Array.Empty<string>();

            // 先确保全部直接依赖加载完成，再向 bundleInfos 暴露当前包，避免并发拿到未就绪包。
            foreach (var dep in deps)
            {
                if (string.Equals(dep, bundleName, StringComparison.Ordinal))
                    continue;

                await EnsureBundleLoadedAsync(dep);
                if (!bundleInfos.ContainsKey(dep))
                {
                    req.assetBundle.Unload(false);
                    LogUtil.Error("ABProvider", $"AssetBundle 依赖加载失败：{bundleName} -> {dep}");
                    return;
                }
            }

            bundleInfos[bundleName] = new ABBundleInfo
            {
                bundle = req.assetBundle,
                refCount = 0,
                dependencies = deps
            };
        }

        #endregion
        
        #region 引用计数

        private void RetainBundle(string bundleName, HashSet<string> visited = null)
        {
            visited ??= new HashSet<string>();
            if (!visited.Add(bundleName))
                return;

            if (!bundleInfos.TryGetValue(bundleName, out var info))
                return;

            if (info.permanent)
                return;

            // 仅在 0 -> 1 边沿递归 retain 直接依赖，与 ReleaseBundle 的 1 -> 0 严格配对。
            bool shouldRetainDeps = info.refCount == 0;
            info.refCount++;

            if (shouldRetainDeps)
            {
                foreach (var dep in info.dependencies)
                    RetainBundle(dep, visited);
            }
        }

        private void ReleaseBundle(string bundleName, HashSet<string> visited = null)
        {
            visited ??= new HashSet<string>();
            if (!visited.Add(bundleName))
                return;

            if (!bundleInfos.TryGetValue(bundleName, out var info))
                return;

            if (info.permanent)
                return;

            if (info.refCount <= 0)
            {
                LogUtil.Warn("ABProvider", $"忽略重复释放 AssetBundle：{bundleName}");
                return;
            }

            info.refCount--;

            if (info.refCount == 0)
            {
                if (info.bundle)
                    info.bundle.Unload(false);
                bundleInfos.Remove(bundleName);

                foreach (var dep in info.dependencies)
                    ReleaseBundle(dep, visited);
            }
        }

        #endregion
        
        #region 工具方法

        private static bool TryParsePath(string path, out string bundleName, out string assetName)
        {
            if (string.IsNullOrEmpty(path))
            {
                LogUtil.Error("ABProvider", "AB 路径为空");
                bundleName = string.Empty;
                assetName = string.Empty;
                return false;
            }

            // 不允许以 / 开头或结尾
            if (path[0] == '/' || path[^1] == '/')
            {
                LogUtil.Error("ABProvider", $"非法 AB 路径（不能以 / 开头或结尾）: {path}");
                bundleName = string.Empty;
                assetName = string.Empty;
                return false;
            }

            int index = path.IndexOf('/');
            if (index <= 0 || index == path.Length - 1)
            {
                LogUtil.Error("ABProvider", $"非法 AB 路径（格式应为 bundle/asset）: {path}");
                bundleName = string.Empty;
                assetName = string.Empty;
                return false;
            }

            bundleName = path[..index];
            assetName  = path[(index + 1)..];
            return true;
        }

        #endregion
        
        private class ABBundleInfo
        {
            public AssetBundle bundle;
            public int refCount;
            public string[] dependencies;
            public bool permanent;
        }
    }
}
