using System.Collections.Generic;
using FinkFramework.Runtime.UI.Core;
using UnityEngine;

namespace FinkFramework.Runtime.UI.Modal
{
    /// <summary>暂时保存并关闭面板根节点 CanvasGroup 的交互状态，可被 Modal 和过渡同时叠加使用。</summary>
    internal sealed class UIInteractionController
    {
        private sealed class State
        {
            public CanvasGroup Group;
            public bool Interactable;
            public bool BlocksRaycasts;
            public int BlockCount;
            public bool TransitionBlocked;
        }

        private readonly Dictionary<UIPanelKey, State> states = new();

        public void Block(UIPanelRecord record)
        {
            if (record?.Panel == null)
                return;

            State state = GetOrCreateState(record);
            state.BlockCount++;
            ApplyBlocked(state);
        }

        /// <summary>
        /// 设置由转场生命周期独占的交互锁，与 Modal 引用计数独立，避免取消转场时计数失配。
        /// </summary>
        public void SetTransitionBlocked(UIPanelRecord record, bool blocked)
        {
            if (record == null)
                return;

            if (blocked)
            {
                if (record.Panel == null)
                    return;

                State state = GetOrCreateState(record);
                state.TransitionBlocked = true;
                ApplyBlocked(state);
                return;
            }

            if (!states.TryGetValue(record.Key, out State existing))
                return;

            existing.TransitionBlocked = false;
            TryRestoreAndRemove(record.Key, existing);
        }

        public void Unblock(UIPanelRecord record)
        {
            if (record == null)
                return;

            Unblock(record.Key);
        }

        public void Unblock(UIPanelKey key)
        {
            if (!states.TryGetValue(key, out State state))
                return;

            if (state.BlockCount > 0)
                state.BlockCount--;

            TryRestoreAndRemove(key, state);
        }

        private State GetOrCreateState(UIPanelRecord record)
        {
            if (states.TryGetValue(record.Key, out State existing))
                return existing;

            CanvasGroup group = record.Panel.GetComponent<CanvasGroup>();
            if (!group)
                group = record.Panel.gameObject.AddComponent<CanvasGroup>();

            var created = new State
            {
                Group = group,
                Interactable = group.interactable,
                BlocksRaycasts = group.blocksRaycasts
            };
            states.Add(record.Key, created);
            return created;
        }

        private static void ApplyBlocked(State state)
        {
            if (!state.Group)
                return;

            state.Group.interactable = false;
            state.Group.blocksRaycasts = false;
        }

        private void TryRestoreAndRemove(UIPanelKey key, State state)
        {
            if (state.BlockCount > 0 || state.TransitionBlocked)
                return;

            if (state.Group)
            {
                state.Group.interactable = state.Interactable;
                state.Group.blocksRaycasts = state.BlocksRaycasts;
            }

            states.Remove(key);
        }

        public void Remove(UIPanelRecord record)
        {
            if (record == null || !states.TryGetValue(record.Key, out State state))
                return;

            if (state.Group)
            {
                state.Group.interactable = state.Interactable;
                state.Group.blocksRaycasts = state.BlocksRaycasts;
            }

            states.Remove(record.Key);
        }

        public void Clear()
        {
            foreach (State state in states.Values)
            {
                if (!state.Group)
                    continue;

                state.Group.interactable = state.Interactable;
                state.Group.blocksRaycasts = state.BlocksRaycasts;
            }

            states.Clear();
        }
    }
}
