using System;
using Cysharp.Threading.Tasks;
using FinkFramework.Runtime.UI.Base;
using FinkFramework.Runtime.Utils;

namespace FinkFramework.Runtime.UI.Core
{
    /// <summary>
    /// 统一管理面板过渡任务的共享、系统取消和最终状态提交。
    /// UIManager 只决定“要进入还是退出”，不持有具体动画执行细节。
    /// </summary>
    internal sealed class UITransitionCoordinator
    {
        private readonly UITransitionRunner runner = new();

        public UIPanelTransitionOperation StartEnter(
            UIPanelRecord record,
            BasePanel panel,
            int operationVersion,
            Action<UIPanelRecord, BasePanel> onCompleted)
        {
            var operation = new UIPanelTransitionOperation();
            record.TransitionOperation = operation;
            operation.Task = RunTransitionAsync(
                record,
                panel,
                operationVersion,
                operation,
                isEnter: true,
                onEnterCompleted: onCompleted,
                onExitCompleted: null).Preserve();
            return operation;
        }

        public UIPanelTransitionOperation StartExit(
            UIPanelRecord record,
            BasePanel panel,
            int operationVersion,
            bool destroyOnComplete,
            Action<UIPanelRecord, BasePanel, bool> onCompleted)
        {
            var operation = new UIPanelTransitionOperation
            {
                DestroyOnComplete = destroyOnComplete
            };
            record.TransitionOperation = operation;
            operation.Task = RunTransitionAsync(
                record,
                panel,
                operationVersion,
                operation,
                isEnter: false,
                onEnterCompleted: null,
                onExitCompleted: onCompleted).Preserve();
            return operation;
        }

        public void Cancel(UIPanelRecord record)
        {
            UIPanelTransitionOperation operation = record?.TransitionOperation;
            if (operation == null)
                return;

            record.TransitionOperation = null;
            record.OperationVersion++;
            try
            {
                operation.Cancel();
            }
            catch (Exception exception)
            {
                LogUtil.Error("UI", $"取消面板 {record.Key} 的过渡时发生异常：{exception}");
            }
        }

        public void CompleteEnter(UIPanelRecord record, BasePanel panel)
        {
            try
            {
                runner.CompleteEnter(panel);
            }
            catch (Exception exception)
            {
                LogUtil.Error("UI", $"面板 {record.Key} 的进入过渡收尾发生异常：{exception}");
            }
        }

        public void CompleteExit(UIPanelRecord record, BasePanel panel)
        {
            try
            {
                runner.CompleteExit(panel);
            }
            catch (Exception exception)
            {
                LogUtil.Error("UI", $"面板 {record.Key} 的退出过渡收尾发生异常：{exception}");
            }
        }

        private async UniTask RunTransitionAsync(
            UIPanelRecord record,
            BasePanel panel,
            int operationVersion,
            UIPanelTransitionOperation operation,
            bool isEnter,
            Action<UIPanelRecord, BasePanel> onEnterCompleted,
            Action<UIPanelRecord, BasePanel, bool> onExitCompleted)
        {
            string label = isEnter ? "进入" : "退出";
            UIPanelState expectedState = isEnter ? UIPanelState.Opening : UIPanelState.Closing;
            try
            {
                if (isEnter)
                    await runner.PlayEnterAsync(panel, operation.Token);
                else
                    await runner.PlayExitAsync(panel, operation.Token);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
                // 被更新的打开或关闭操作取代，最终状态由新操作负责。
            }
            catch (Exception exception)
            {
                LogUtil.Error("UI", $"面板 {record.Key} 的{label}过渡发生异常：{exception}");
            }
            finally
            {
                try
                {
                    if (ReferenceEquals(record.TransitionOperation, operation))
                    {
                        record.TransitionOperation = null;
                        if (!record.Removed
                            && record.OperationVersion == operationVersion
                            && record.State == expectedState)
                        {
                            if (isEnter)
                            {
                                CompleteEnter(record, panel);
                                onEnterCompleted?.Invoke(record, panel);
                            }
                            else
                            {
                                CompleteExit(record, panel);
                                onExitCompleted?.Invoke(record, panel, operation.DestroyOnComplete);
                            }
                        }
                    }
                }
                catch (Exception exception)
                {
                    LogUtil.Error("UI", $"提交面板 {record.Key} 的{label}状态时发生异常：{exception}");
                }
                finally
                {
                    operation.Dispose();
                }
            }
        }
    }
}
