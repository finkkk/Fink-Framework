using UnityScene = UnityEngine.SceneManagement.Scene;
#if UNITY_6000_5_OR_NEWER
using SceneId = System.UInt64;
#else
using SceneId = System.Int32;
#endif

namespace FinkFramework.Runtime.Scene
{
    /// <summary>
    /// 一次实际加载出来的 Unity 场景句柄。
    /// </summary>
    public sealed class SceneHandle
    {
        internal SceneHandle(UnityScene scene)
        {
            Scene = scene;
        }

        /// <summary>Unity 为这一次加载分配的场景实例。</summary>
        public UnityScene Scene { get; }

        /// <summary>加载时的场景名。</summary>
        public string Name => Scene.name;

        /// <summary>Unity 场景实例句柄，可用于日志和诊断。</summary>
        public SceneId InstanceId =>
#if UNITY_6000_5_OR_NEWER
            Scene.handle.GetRawData();
#else
            Scene.handle;
#endif

        /// <summary>Unity 场景实例句柄的简短别名。</summary>
        public SceneId Handle => InstanceId;

        /// <summary>场景当前是否仍然有效且已加载。</summary>
        public bool IsLoaded => Scene.IsValid() && Scene.isLoaded;

        public override string ToString() =>
            $"{Name} (handle: {InstanceId}, loaded: {IsLoaded})";
    }
}
