using System.Collections.Concurrent;
using SmartDesktop.Shell.Windows.Interop;

namespace SmartDesktop.Shell.Windows;

/// <summary>
/// 专用 STA 线程 + 消息泵 + 串行工作队列：所有 Shell COM 调用只在此线程执行，
/// 消息专用窗口也挂在这个泵上（B-02 的显示环境事件）。
/// </summary>
internal sealed class StaDispatcher : IAsyncDisposable
{
    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly ManualResetEventSlim _ready = new(false);
    private readonly ManualResetEventSlim _stopped = new(false);
    private readonly Thread _thread;
    private uint _threadId;
    private volatile bool _shutdown;

    internal StaDispatcher(string threadName)
    {
        _thread = new Thread(ThreadMain)
        {
            IsBackground = true,
            Name = threadName
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        if (!_ready.Wait(TimeSpan.FromSeconds(10)))
        {
            throw new TimeoutException("STA 线程未能在 10 秒内启动。");
        }
    }

    internal uint ThreadId => _threadId;

    internal bool IsShutdown => _shutdown;

    internal Task<T> InvokeAsync<T>(Func<T> work, TimeSpan timeout, CancellationToken cancellationToken = default,
        Action? onStarted = null, Action? onAbandoned = null)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var completionGate = new object();
        if (_shutdown)
        {
            completion.TrySetException(new ObjectDisposedException(nameof(StaDispatcher),
                "STA 调度器已释放，拒绝新的 Shell 调用。"));
            return completion.Task;
        }

        if (timeout > TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
        {
            var timer = new Timer(_ =>
            {
                lock (completionGate)
                {
                    if (completion.Task.IsCompleted) return;
                    onAbandoned?.Invoke();
                    completion.TrySetException(
                        new TimeoutException($"Shell 调用超过 {timeout.TotalSeconds:0.###} 秒未完成。"));
                }
            }, null, timeout, Timeout.InfiniteTimeSpan);
            _ = completion.Task.ContinueWith(_ => timer.Dispose(), TaskScheduler.Default);
        }

        if (cancellationToken.CanBeCanceled)
        {
            var registration = cancellationToken.Register(() =>
            {
                lock (completionGate)
                {
                    if (completion.Task.IsCompleted) return;
                    onAbandoned?.Invoke();
                    completion.TrySetCanceled(cancellationToken);
                }
            });
            _ = completion.Task.ContinueWith(_ => registration.Dispose(), TaskScheduler.Default);
        }

        _queue.Enqueue(() =>
        {
            try
            {
                lock (completionGate)
                {
                    if (_shutdown) { completion.TrySetException(new ObjectDisposedException(nameof(StaDispatcher))); return; }
                    if (completion.Task.IsCompleted) return;
                    onStarted?.Invoke();
                }

                var result = work();
                lock (completionGate) { completion.TrySetResult(result); }
            }
            catch (Exception exception)
            {
                lock (completionGate) { completion.TrySetException(exception); }
            }
        });
        PostDrain();

        return completion.Task;
    }

    internal Task<T> InvokeAsync<T>(Func<T> work, CancellationToken cancellationToken = default) =>
        InvokeAsync(work, Timeout.InfiniteTimeSpan, cancellationToken);

    internal Task InvokeAsync(Action work, TimeSpan timeout, CancellationToken cancellationToken = default) =>
        InvokeAsync(() =>
        {
            work();
            return true;
        }, timeout, cancellationToken);

    private void PostDrain()
    {
        if (_threadId != 0)
        {
            NativeMethods.PostThreadMessage(_threadId, NativeMethods.WmDrain, IntPtr.Zero, IntPtr.Zero);
        }
    }

    private void ThreadMain()
    {
        var initialized = NativeMethods.CoInitializeEx(IntPtr.Zero, NativeMethods.CoinitApartmentThreaded);
        try
        {
            _threadId = (uint)NativeMethods.GetCurrentThreadId();
            // PostThreadMessage requires an existing queue before callers observe readiness.
            NativeMethods.PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
            _ready.Set();
            while (true)
            {
                if (NativeMethods.GetMessage(out var message, IntPtr.Zero, 0, 0) <= 0)
                {
                    break;
                }

                if (message.Message == NativeMethods.WmDrain)
                {
                    Drain();
                    if (!_queue.IsEmpty)
                    {
                        PostDrain();
                    }
                }
                else
                {
                    NativeMethods.TranslateMessage(ref message);
                    NativeMethods.DispatchMessage(ref message);
                }
            }
        }
        finally
        {
            Drain();
            if (initialized >= 0)
            {
                NativeMethods.CoUninitialize();
            }

            _ready.Set();
            _stopped.Set();
        }
    }

    private void Drain()
    {
        while (_queue.TryDequeue(out var workItem))
        {
            workItem();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_shutdown)
        {
            return;
        }

        _shutdown = true;
        if (_threadId != 0)
        {
            const uint wmQuit = 0x0012;
            NativeMethods.PostThreadMessage(_threadId, wmQuit, IntPtr.Zero, IntPtr.Zero);
        }

        await Task.Run(() => _stopped.Wait(TimeSpan.FromSeconds(5))).ConfigureAwait(false);
        while (_queue.TryDequeue(out var pending))
        {
            _ = pending;
        }
    }
}
