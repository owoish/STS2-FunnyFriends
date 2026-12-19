namespace FunnyFriends;

/// <summary>
/// Shares one settlement's actual completion, including faults, with every caller.
/// The promise is published before starting the operation so synchronous re-entry is safe too.
/// Execution stays on the caller's context; this does not schedule gameplay on a worker thread.
/// Failed partial mutations are never retried automatically.
/// </summary>
internal sealed class AsyncSettlement
{
    private readonly object _gate = new();
    private TaskCompletionSource? _completion;

    public bool IsCompleted => _completion?.Task.IsCompleted == true;

    public Task Run(Func<Task> operation)
    {
        TaskCompletionSource completion;
        lock (_gate)
        {
            if (_completion != null) return _completion.Task;
            completion = new TaskCompletionSource();
            _completion = completion;
        }
        _ = Complete(operation, completion);
        return completion.Task;
    }

    private static async Task Complete(Func<Task> operation, TaskCompletionSource completion)
    {
        try
        {
            await operation();
            completion.SetResult();
        }
        catch (OperationCanceledException error)
        {
            completion.SetCanceled(error.CancellationToken);
        }
        catch (Exception error)
        {
            completion.SetException(error);
        }
    }
}
