using System;
using System.Collections.Generic;
using FinkFramework.Runtime.Singleton;
using UnityEngine;
using UnityEngine.Events;

namespace FinkFramework.Runtime.Mono
{
    /// <summary>
    /// 公共生命周期桥接器，为纯 C# 业务提供协程、逐帧更新和 Gizmos 回调。
    /// </summary>
    public class MonoManager : SingletonAutoMono<MonoManager>
    {
        private sealed class ListenerChannel
        {
            private readonly List<UnityAction> listeners = new();
            private readonly List<UnityAction> snapshot = new();
            private bool isDispatching;

            public void Add(UnityAction listener)
            {
                if (listener != null)
                    listeners.Add(listener);
            }

            public void Remove(UnityAction listener)
            {
                if (listener != null)
                    listeners.Remove(listener);
            }

            public void Invoke()
            {
                if (listeners.Count == 0)
                    return;

                // 复用快照列表避免每帧 GetInvocationList() 分配 Delegate[]；重入时使用独立副本。
                bool outerDispatch = !isDispatching;
                List<UnityAction> targets;
                if (outerDispatch)
                {
                    isDispatching = true;
                    snapshot.Clear();
                    snapshot.AddRange(listeners);
                    targets = snapshot;
                }
                else
                {
                    targets = new List<UnityAction>(listeners);
                }

                try
                {
                    for (int i = 0; i < targets.Count; i++)
                    {
                        try
                        {
                            targets[i].Invoke();
                        }
                        catch (Exception exception)
                        {
                            Debug.LogException(exception);
                        }
                    }
                }
                finally
                {
                    if (outerDispatch)
                    {
                        snapshot.Clear();
                        isDispatching = false;
                    }
                }
            }
        }

        private readonly ListenerChannel updateChannel = new();
        private readonly ListenerChannel fixedUpdateChannel = new();
        private readonly ListenerChannel lateUpdateChannel = new();
        private readonly ListenerChannel gizmosChannel = new();
        private readonly ListenerChannel gizmosSelectedChannel = new();

        #region 帧更新注册
        /// <summary>
        /// 添加 Update 监听。传入 null 会被忽略。
        /// </summary>
        public void AddUpdateListener(UnityAction unityAction) => updateChannel.Add(unityAction);
        /// <summary>
        /// 移除 Update 监听。
        /// </summary>
        public void RemoveUpdateListener(UnityAction unityAction) => updateChannel.Remove(unityAction);
        /// <summary>
        /// 添加 FixedUpdate 监听。
        /// </summary>
        public void AddFixedUpdateListener(UnityAction unityAction) => fixedUpdateChannel.Add(unityAction);
        /// <summary>
        /// 移除 FixedUpdate 监听。
        /// </summary>
        public void RemoveFixedUpdateListener(UnityAction unityAction) => fixedUpdateChannel.Remove(unityAction);
        /// <summary>
        /// 添加 LateUpdate 监听。
        /// </summary>
        public void AddLateUpdateListener(UnityAction unityAction) => lateUpdateChannel.Add(unityAction);
        /// <summary>
        /// 移除 LateUpdate 监听。
        /// </summary>
        public void RemoveLateUpdateListener(UnityAction unityAction) => lateUpdateChannel.Remove(unityAction);
        #endregion
        
        #region Gizmos 注册
        /// <summary>
        /// 添加 OnDrawGizmos 监听。
        /// </summary>
        /// <param name="unityAction"></param>
        public void AddGizmosListener(UnityAction unityAction) => gizmosChannel.Add(unityAction);
        /// <summary>
        /// 移除 OnDrawGizmos 监听。
        /// </summary>
        /// <param name="unityAction"></param>
        public void RemoveGizmosListener(UnityAction unityAction) => gizmosChannel.Remove(unityAction);
        /// <summary>
        /// 添加 OnDrawGizmosSelected 监听。
        /// </summary>
        /// <param name="unityAction"></param>
        public void AddGizmosSelectedListener(UnityAction unityAction) => gizmosSelectedChannel.Add(unityAction);
        /// <summary>
        /// 移除 OnDrawGizmosSelected 监听。
        /// </summary>
        /// <param name="unityAction"></param>
        public void RemoveGizmosSelectedListener(UnityAction unityAction) => gizmosSelectedChannel.Remove(unityAction);
        #endregion
        
        private void Update() => updateChannel.Invoke();
        private void FixedUpdate() => fixedUpdateChannel.Invoke();
        private void LateUpdate() => lateUpdateChannel.Invoke();
        private void OnDrawGizmos() => gizmosChannel.Invoke();
        private void OnDrawGizmosSelected() => gizmosSelectedChannel.Invoke();
    }
}
