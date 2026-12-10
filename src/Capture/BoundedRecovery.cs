using System;
using System.Threading;

public static class BoundedRecovery
{
    private const int FailureLimit = 6;
    private sealed class Attempt
    {
        internal bool ConfirmedItemOperation;
        internal int CompletedBatches;
    }

    // The existing worker calls the robot synchronously. Ignore progress from
    // diagnostic runs and other threads when judging this run's failures.
    [ThreadStatic] private static Attempt current;

    public static void ItemOperationConfirmed()
    {
        if (current != null) current.ConfirmedItemOperation = true;
    }

    public static void BatchCompleted()
    {
        if (current != null && current.CompletedBatches < 2) current.CompletedBatches++;
    }

    public static void Run(Action work, Action<Exception,int,int> onRetry, Action<int> wait,
                           CancellationToken token, Func<Exception,bool> isRecoverable)
    {
        if (work == null) throw new ArgumentNullException("work");
        if (onRetry == null) throw new ArgumentNullException("onRetry");
        if (wait == null) throw new ArgumentNullException("wait");
        if (isRecoverable == null) throw new ArgumentNullException("isRecoverable");
        int failures = 0;
        var previous = current;
        try {
            while (true) {
                token.ThrowIfCancellationRequested();
                current = new Attempt();
                Exception failure;
                try { work(); return; }
                catch (OperationCanceledException) { throw; }
                catch (Exception error) {
                    token.ThrowIfCancellationRequested();
                    if (!isRecoverable(error)) throw;
                    failure = error;
                }
                token.ThrowIfCancellationRequested();
                // Reopening panels, OCR reads and issued clicks do not confirm
                // progress. One replayed startup scan cannot refill the budget.
                if (current.ConfirmedItemOperation || current.CompletedBatches >= 2) failures = 0;
                failures++;
                if (failures >= FailureLimit) {
                    throw new InvalidOperationException(
                        "连续 " + failures + " 次故障未能恢复稳定运行，已停止自动重试。请检查游戏画面后按 F8 继续。最近原因：" +
                        failure.Message, failure);
                }
                int delay = failures == 1 ? 2000 : failures == 2 ? 5000 : failures == 3 ? 10000 : 30000;
                onRetry(failure, failures, delay);
                token.ThrowIfCancellationRequested();
                wait(delay);
            }
        } finally { current = previous; }
    }
}
