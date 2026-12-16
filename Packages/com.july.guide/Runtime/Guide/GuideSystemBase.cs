using July.Logging;
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using July.Arch;
using UnityEngine;

namespace July.Guide
{
    /// <summary>
    /// 执行一段满足条件的引导直至结束；项目就绪后调用，清理前等待 StopAsync 完成。
    /// 引导定义、临时执行状态和持久结果分别管理。
    /// 所有调用均在 Unity 主线程执行。
    /// </summary>
    public abstract class GuideSystemBase : SystemBase, IGuideSystem
    {
        private readonly Dictionary<int, GuidePlan> _guides = new();
        private GuideStore _store;
        private GuidePlan _current;
        private CancellationTokenSource _runCancellation;
        private UniTaskCompletionSource<GuideExitReason?> _finished;
        private GuideExitReason? _requestedExit;
        private GuideStepContext _currentStepContext;
        private bool _shuttingDown;
        private bool _finishing;

        public bool IsRunning => _current != null;
        public int CurrentGuideId => _current?.Id ?? 0;
        public int CurrentStepId { get; private set; }
        public string WaitingFor { get; private set; }
        public Exception LastFailure { get; private set; }

        protected sealed override UniTask OnInitializeAsync()
        {
            _store = GetStore<GuideStore>();
            var initialPlans = CreatePlans();
            if (initialPlans != null)
            {
                foreach (var guide in ValidatePlans(initialPlans))
                {
                    _guides.Add(guide.Id, guide);
                }
            }

            OnGuideInitialized();
            return UniTask.CompletedTask;
        }

        /// <summary>
        /// GuideStore 和引导计划已初始化；可注册监听。场景和 UI 尚未就绪。
        /// </summary>
        protected virtual void OnGuideInitialized() { }

        /// <summary>
        /// 初始化时构造静态引导计划；若采用运行时动态挂载（<see cref="ReplacePlansAsync"/>），可保留默认空实现。
        /// </summary>
        protected virtual IEnumerable<GuidePlan> CreatePlans() => Array.Empty<GuidePlan>();

        protected abstract ProcedureBase CreateStepProcedure(GuideStepContext context);

        /// <summary>
        /// 停止当前引导（若有），再替换全部候选计划。退出场景或切换可插拔玩法作用域时使用；
        /// 若传入计划存在空值或重复 ID，将立即抛异常且不中断当前引导。
        /// </summary>
        public async UniTask ReplacePlansAsync(IEnumerable<GuidePlan> plans)
        {
            if (_shuttingDown)
                throw new InvalidOperationException("Cannot replace guide plans while shutting down.");
            if (plans == null)
                throw new ArgumentNullException(nameof(plans));

            var validated = ValidatePlans(plans);
            await StopAsync();
            if (_shuttingDown)
                throw new InvalidOperationException("Cannot replace guide plans while shutting down.");

            _guides.Clear();
            for (var i = 0; i < validated.Count; i++)
            {
                var guide = validated[i];
                _guides.Add(guide.Id, guide);
            }
        }

        /// <summary>
        /// 停止当前引导（若有）并清空全部候选计划，释放 StartCondition 对场景/业务对象的闭包引用。
        /// 不影响 GuideStore 中已持久化的完成/跳过记录。
        /// </summary>
        public async UniTask ClearPlansAsync()
        {
            if (IsRunning)
            {
                await StopAsync();
            }

            _guides.Clear();
        }

        private static List<GuidePlan> ValidatePlans(IEnumerable<GuidePlan> plans)
        {
            var result = new List<GuidePlan>();
            var seen = new HashSet<int>();
            foreach (var guide in plans)
            {
                if (guide == null || !seen.Add(guide.Id))
                    throw new InvalidOperationException("Guide definitions must be non-null and have unique ids.");
                result.Add(guide);
            }

            return result;
        }

        /// <summary>
        /// 评估一次候选，执行优先级最高且满足条件的引导；返回 null 表示本次未启动引导。
        /// 已有引导执行时直接忽略本次请求并返回 null，不等待当前执行，也不排队。
        /// 再次触发需要在上次执行结束后显式调用；未完成计划从第一个步骤重新执行。
        /// 项目须先准备或重建该教学所需的业务状态，框架不会回滚玩法或恢复步骤进度。
        /// </summary>
        public UniTask<GuideExitReason?> RunAsync()
        {
            if (_shuttingDown)
                throw new InvalidOperationException("Cannot start a guide while shutting down.");
            if (IsRunning)
                return UniTask.FromResult<GuideExitReason?>(null);

            GuidePlan selected = null;
            foreach (var guide in _guides.Values)
            {
                if (_store.IsFinished(guide.Id)) continue;
                if (!guide.StartCondition.CanStart()) continue;
                if (selected == null || guide.Priority > selected.Priority ||
                    guide.Priority == selected.Priority && guide.Id < selected.Id)
                    selected = guide;
            }

            if (selected == null) return UniTask.FromResult<GuideExitReason?>(null);

            _current = selected;
            _requestedExit = null;
            LastFailure = null;
            _runCancellation = new CancellationTokenSource();
            var finished = new UniTaskCompletionSource<GuideExitReason?>();
            _finished = finished;
            // 执行可能同步结束并清空字段，返回值仍使用本轮的完成任务。
            ExecuteRunAsync(selected, _runCancellation, finished).Forget(JLogger.LogException);
            return finished.Task;
        }

        /// <summary>取消当前引导并等待其清理完成；不标记引导完成。</summary>
        public async UniTask StopAsync()
        {
            if (!IsRunning) return;
            var finished = _finished.Task;
            RequestExit(GuideExitReason.Aborted);
            await finished;
        }

        public async UniTask<bool> SkipCurrentGuideAsync()
        {
            if (!IsRunning || _finishing || !_current.CanSkip) return false;
            var finished = _finished.Task;
            RequestExit(GuideExitReason.Skipped);
            return await finished == GuideExitReason.Skipped;
        }

        private async UniTask ExecuteRunAsync(GuidePlan guide,
            CancellationTokenSource cancellation,
            UniTaskCompletionSource<GuideExitReason?> finished)
        {
            Exception failure = null;
            var reason = GuideExitReason.Completed;
            var activeStep = 0;
            try
            {
                Publish(new GuideStartedEvent(guide.Id));
                foreach (var step in guide.Steps)
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    CurrentStepId = activeStep = step.Id;
                    WaitingFor = null;
                    var context = new GuideStepContext(this, guide, step, cancellation.Token);
                    _currentStepContext = context;
                    Publish(new GuideStepEnteredEvent(guide.Id, step.Id));
                    cancellation.Token.ThrowIfCancellationRequested();
                    await RunProcedure(CreateStepProcedure(context), cancellation.Token);
                    cancellation.Token.ThrowIfCancellationRequested();
                    _currentStepContext = null;
                    CurrentStepId = activeStep = 0;
                    WaitingFor = null;
                    Publish(new GuideStepExitedEvent(guide.Id, step.Id, GuideExitReason.Completed));
                }

                cancellation.Token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                reason = _requestedExit ?? GuideExitReason.Aborted;
            }
            catch (Exception error)
            {
                failure = error;
                reason = GuideExitReason.Faulted;
            }

            _finishing = true;
            _currentStepContext = null;
            CurrentStepId = 0;
            WaitingFor = null;

            try
            {
                if (reason == GuideExitReason.Completed || reason == GuideExitReason.Skipped)
                    _store.Commit(guide.Id, reason);
            }
            catch (Exception error)
            {
                // 持久结果已在内存中提交。保存通知失败不能撤销已完成的教学。
                failure = error;
                if (!_store.IsFinished(guide.Id)) reason = GuideExitReason.Faulted;
            }

            try
            {
                cancellation.Dispose();
                LastFailure = failure;
                if (!_shuttingDown)
                {
                    if (activeStep != 0)
                        Publish(new GuideStepExitedEvent(guide.Id, activeStep, reason));
                    Publish(new GuideExitedEvent(guide.Id, reason, failure));
                }
            }
            catch (Exception error)
            {
                failure = error;
            }
            finally
            {
                _current = null;
                _finished = null;
                _runCancellation = null;
                _finishing = false;
                LastFailure = failure;
                // 完成任务可能同步启动下一次执行，此后不得再访问本次运行状态。
                if (failure == null) finished.TrySetResult(reason);
                else finished.TrySetException(failure);
            }
        }

        private void RequestExit(GuideExitReason reason)
        {
            // 已有退出请求生效时，不再更改退出原因。
            if (_finishing || _runCancellation.IsCancellationRequested) return;
            _requestedExit = reason;
            _runCancellation.Cancel();
        }

        internal void RequestSkip(GuideStepContext context)
        {
            if (!IsCurrent(context) || !context.CanSkip) return;
            RequestExit(GuideExitReason.Skipped);
        }

        internal void SetWaitingFor(GuideStepContext context, string description)
        {
            context.RunToken.ThrowIfCancellationRequested();
            if (!IsCurrent(context)) throw new InvalidOperationException("This guide execution has ended.");
            WaitingFor = description;
        }

        private bool IsCurrent(GuideStepContext context) =>
            ReferenceEquals(context, _currentStepContext);

        protected sealed override void OnShutdown()
        {
            _shuttingDown = true;
            if (IsRunning)
            {
                // 正常退出场景或应用前，必须先等待 StopAsync 完成。
                // 不要销毁仍被清理中的 Procedure 持有的视图。
                RequestExit(GuideExitReason.Aborted);
            }
        }
    }
}
