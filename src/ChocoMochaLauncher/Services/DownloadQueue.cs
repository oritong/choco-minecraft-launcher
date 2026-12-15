using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public sealed class DownloadQueue
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed record PersistedDownloadTaskRecord(
        Guid Id,
        string Title,
        DownloadTaskState State,
        long BytesReceived,
        long? TotalBytes,
        string? Source,
        string? Error,
        DateTimeOffset UpdatedAt,
        DateTimeOffset CreatedAt,
        PersistedDownloadSpec? Spec = null);

    private readonly string _logPath;
    private readonly string? _persistencePath;
    private readonly ConcurrentDictionary<Guid, DownloadTaskSnapshot> _tasks = new();
    private readonly ConcurrentDictionary<Guid, object> _taskGates = new();
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _taskCancelCts = new();
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _attemptCts = new();
    private readonly ConcurrentDictionary<Guid, ManualResetEventSlim> _resumeSignals = new();
    private readonly ConcurrentDictionary<Guid, DownloadTaskState> _statesBeforePause = new();
    private readonly ConcurrentDictionary<Guid, bool> _pauseRequested = new();
    private readonly ConcurrentDictionary<Guid, bool> _cancelRequested = new();
    private readonly ConcurrentDictionary<Guid, bool> _pausedExited = new();
    private readonly ConcurrentDictionary<Guid, (string Title, Func<DownloadQueueContext, Task> Operation)> _operations = new();
    private readonly ConcurrentDictionary<Guid, PersistedDownloadSpec> _specs = new();
    private readonly ConcurrentDictionary<Guid, (long Bytes, DateTimeOffset At)> _speedSamples = new();

    private readonly object _concurrencyGate = new();
    private readonly Queue<TaskCompletionSource> _waiters = new();
    private int _maxConcurrency;
    private int _activeCount;

    private readonly object _persistScheduleGate = new();
    private readonly SemaphoreSlim _persistFileGate = new(1, 1);
    private DateTimeOffset _lastPersistUtc = DateTimeOffset.MinValue;
    private bool _persistLoopActive;
    private bool _persistDirty;
    private Func<PersistedDownloadSpec, Func<DownloadQueueContext, Task>?>? _operationFactory;

    public DownloadQueue(string? logPath = null, string? persistencePath = null, int maxConcurrency = 4)
    {
        _logPath = logPath ?? LauncherPaths.DownloadLogPath;
        _persistencePath = persistencePath;
        _maxConcurrency = Math.Clamp(maxConcurrency, 1, 8);
    }

    public event EventHandler? Changed;

    public int MaxConcurrency
    {
        get { lock (_concurrencyGate) return _maxConcurrency; }
    }

    public IReadOnlyList<DownloadTaskSnapshot> Tasks => _tasks.Values
        .OrderBy(task => TaskGroup(task.State))
        .ThenBy(task => task.CreatedAt ?? task.UpdatedAt)
        .ThenBy(task => task.Id)
        .ToArray();

    public void RegisterOperationFactory(Func<PersistedDownloadSpec, Func<DownloadQueueContext, Task>?> factory)
    {
        _operationFactory = factory ?? throw new ArgumentNullException(nameof(factory));
        RehydrateStoredOperations();
    }

    public void SetMaxConcurrency(int maxConcurrency)
    {
        var clamped = Math.Clamp(maxConcurrency, 1, 8);
        lock (_concurrencyGate)
        {
            _maxConcurrency = clamped;
            while (_activeCount < _maxConcurrency && _waiters.Count > 0)
            {
                var candidate = _waiters.Dequeue();
                if (candidate.TrySetResult())
                {
                    _activeCount++;
                }
            }
        }
    }

    public async Task LoadPersistedTasksAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_persistencePath) || !File.Exists(_persistencePath))
            return;

        List<PersistedDownloadTaskRecord>? records;
        try
        {
            var json = await File.ReadAllTextAsync(_persistencePath, cancellationToken).ConfigureAwait(false);
            records = JsonSerializer.Deserialize<List<PersistedDownloadTaskRecord>>(json, JsonOptions);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return;
        }

        if (records is null || records.Count == 0) return;
        var changed = false;
        foreach (var record in records.TakeLast(100))
        {
            if (_tasks.ContainsKey(record.Id)) continue;
            var gate = _taskGates.GetOrAdd(record.Id, _ => new object());
            lock (gate)
            {
                if (_tasks.ContainsKey(record.Id)) continue;
                Func<DownloadQueueContext, Task>? rebuiltOp = null;
                if (record.Spec is not null)
                {
                    _specs[record.Id] = record.Spec;
                    rebuiltOp = TryCreateOperation(record.Spec);
                    if (rebuiltOp is not null) _operations[record.Id] = (record.Title, rebuiltOp);
                }

                var restoredState = record.State;
                var restoredError = record.Error;
                if (IsActiveOrPaused(record.State))
                {
                    if (rebuiltOp is not null)
                    {
                        restoredState = DownloadTaskState.Paused;
                        _pauseRequested[record.Id] = true;
                        _pausedExited[record.Id] = true;
                        _resumeSignals[record.Id] = new ManualResetEventSlim(false);
                    }
                    else
                    {
                        restoredState = DownloadTaskState.Failed;
                        restoredError = "上次关闭时任务未完成（临时 .part 文件已保留，请从原页面重新发起）";
                    }
                }

                _tasks[record.Id] = new DownloadTaskSnapshot(
                    record.Id,
                    record.Title,
                    restoredState,
                    record.BytesReceived,
                    record.TotalBytes,
                    record.Source,
                    restoredError,
                    record.UpdatedAt,
                    CreatedAt: record.CreatedAt);
                changed = true;
            }
        }

        if (changed)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task FlushPersistenceAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_persistencePath)) return;
        await SaveSnapshotToDiskAsync(cancellationToken).ConfigureAwait(false);
    }

    public bool CanRetry(Guid id) => _operations.ContainsKey(id);

    public bool CanResume(Guid id) =>
        _tasks.TryGetValue(id, out var task)
        && task.State == DownloadTaskState.Paused
        && (_operations.ContainsKey(id) || _resumeSignals.ContainsKey(id));

    private static int TaskGroup(DownloadTaskState state) => state switch
    {
        DownloadTaskState.Queued or DownloadTaskState.Resolving or DownloadTaskState.Downloading
            or DownloadTaskState.Verifying or DownloadTaskState.Extracting or DownloadTaskState.Installing
            or DownloadTaskState.Committing => 0,
        DownloadTaskState.Paused => 1,
        DownloadTaskState.Failed => 2,
        _ => 3
    };

    private static bool IsActiveOrPaused(DownloadTaskState state) => state is
        DownloadTaskState.Queued or DownloadTaskState.Resolving or DownloadTaskState.Downloading
        or DownloadTaskState.Verifying or DownloadTaskState.Extracting or DownloadTaskState.Installing
        or DownloadTaskState.Committing or DownloadTaskState.Paused;

    public Guid Enqueue(string title, Func<DownloadQueueContext, Task> operation, PersistedDownloadSpec? persistenceSpec = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var id = Guid.NewGuid();
        var createdAt = DateTimeOffset.UtcNow;
        var taskCancel = new CancellationTokenSource();
        var attemptCancel = CancellationTokenSource.CreateLinkedTokenSource(taskCancel.Token);
        _taskCancelCts[id] = taskCancel;
        _attemptCts[id] = attemptCancel;
        _resumeSignals[id] = new ManualResetEventSlim(true);
        _operations[id] = (title, operation);
        if (persistenceSpec is not null) _specs[id] = persistenceSpec;

        Update(new DownloadTaskSnapshot(id, title, DownloadTaskState.Queued, 0, null, null, null, DateTimeOffset.Now, CreatedAt: createdAt), persistImmediate: true);
        _ = RunAsync(id, title, operation, taskCancel, attemptCancel);
        return id;
    }

    public bool Cancel(Guid id)
    {
        var gate = _taskGates.GetOrAdd(id, _ => new object());
        CancellationTokenSource? taskCancel = null;
        CancellationTokenSource? attemptCancel = null;
        ManualResetEventSlim? signal = null;
        var canceledDirectly = false;

        lock (gate)
        {
            if (!_tasks.TryGetValue(id, out var task)
                || task.State is DownloadTaskState.Committing or DownloadTaskState.Completed or DownloadTaskState.Failed or DownloadTaskState.Canceled)
                return false;

            _cancelRequested[id] = true;
            _pauseRequested.TryRemove(id, out _);
            _statesBeforePause.TryRemove(id, out _);
            _taskCancelCts.TryGetValue(id, out taskCancel);
            _attemptCts.TryGetValue(id, out attemptCancel);
            _resumeSignals.TryGetValue(id, out signal);

            if (_pausedExited.TryRemove(id, out _) || taskCancel is null)
            {
                canceledDirectly = true;
                UpdateLocked(task with { State = DownloadTaskState.Canceled, UpdatedAt = DateTimeOffset.Now, BytesPerSecond = 0, EstimatedRemaining = null }, persistImmediate: true);
            }
        }

        TryCancel(taskCancel);
        TryCancel(attemptCancel);
        try { signal?.Set(); } catch (ObjectDisposedException) { }
        return canceledDirectly || taskCancel is not null;
    }

    public bool Pause(Guid id)
    {
        var gate = _taskGates.GetOrAdd(id, _ => new object());
        CancellationTokenSource? attemptToCancel = null;
        ManualResetEventSlim? signalToReset = null;

        lock (gate)
        {
            if (!_tasks.TryGetValue(id, out var task)
                || task.State is DownloadTaskState.Paused or DownloadTaskState.Completed or DownloadTaskState.Failed or DownloadTaskState.Canceled
                    or DownloadTaskState.Verifying or DownloadTaskState.Extracting or DownloadTaskState.Installing or DownloadTaskState.Committing)
                return false;

            if (_pauseRequested.ContainsKey(id) || _cancelRequested.ContainsKey(id)) return false;

            _statesBeforePause[id] = task.State;
            _pauseRequested[id] = true;
            signalToReset = _resumeSignals.GetOrAdd(id, _ => new ManualResetEventSlim(true));
            _attemptCts.TryGetValue(id, out attemptToCancel);
            UpdateLocked(task with
            {
                State = DownloadTaskState.Paused,
                UpdatedAt = DateTimeOffset.Now,
                BytesPerSecond = 0,
                EstimatedRemaining = null
            }, persistImmediate: true);
        }

        try { signalToReset?.Reset(); } catch (ObjectDisposedException) { }
        // Cancel the active HTTP/async attempt so sockets and queue slots release immediately while preserving .part on disk.
        TryCancel(attemptToCancel);
        return true;
    }

    public bool Resume(Guid id)
    {
        var gate = _taskGates.GetOrAdd(id, _ => new object());
        ManualResetEventSlim? signalToSet = null;
        (string Title, Func<DownloadQueueContext, Task> Operation) op = default;
        CancellationTokenSource? newTaskCancel = null;
        CancellationTokenSource? newAttemptCancel = null;

        lock (gate)
        {
            if (!_tasks.TryGetValue(id, out var task) || task.State != DownloadTaskState.Paused)
                return false;

            var exitedWhilePaused = _pausedExited.ContainsKey(id);
            if (exitedWhilePaused && !_operations.TryGetValue(id, out op))
                return false;
            if (!exitedWhilePaused && !_resumeSignals.ContainsKey(id))
                return false;

            _pauseRequested.TryRemove(id, out _);
            _speedSamples.TryRemove(id, out _);
            var previous = _statesBeforePause.TryRemove(id, out var saved) ? saved : DownloadTaskState.Downloading;
            signalToSet = _resumeSignals.GetOrAdd(id, _ => new ManualResetEventSlim(true));

            if (_pausedExited.TryRemove(id, out _))
            {
                newTaskCancel = new CancellationTokenSource();
                newAttemptCancel = CancellationTokenSource.CreateLinkedTokenSource(newTaskCancel.Token);
                _taskCancelCts[id] = newTaskCancel;
                _attemptCts[id] = newAttemptCancel;
                UpdateLocked(task with { State = DownloadTaskState.Queued, Error = null, UpdatedAt = DateTimeOffset.Now }, persistImmediate: true);
            }
            else
            {
                UpdateLocked(task with { State = previous, UpdatedAt = DateTimeOffset.Now }, persistImmediate: true);
            }
        }

        try { signalToSet?.Set(); } catch (ObjectDisposedException) { }
        if (newTaskCancel is not null && newAttemptCancel is not null && op.Operation is not null)
        {
            _ = RunAsync(id, op.Title ?? taskTitleFallback(id), op.Operation, newTaskCancel, newAttemptCancel);
        }
        return true;

        string taskTitleFallback(Guid taskId) => _tasks.TryGetValue(taskId, out var snap) ? snap.Title : "下载任务";
    }

    public bool Retry(Guid id)
    {
        var gate = _taskGates.GetOrAdd(id, _ => new object());
        (string Title, Func<DownloadQueueContext, Task> Operation) operation;
        CancellationTokenSource taskCancel;
        CancellationTokenSource attemptCancel;

        lock (gate)
        {
            if (!_operations.TryGetValue(id, out operation)) return false;
            if (_tasks.TryGetValue(id, out var current) && current.State is not (DownloadTaskState.Failed or DownloadTaskState.Canceled))
                return false;

            _cancelRequested.TryRemove(id, out _);
            _pauseRequested.TryRemove(id, out _);
            _pausedExited.TryRemove(id, out _);
            _statesBeforePause.TryRemove(id, out _);
            _speedSamples.TryRemove(id, out _);

            taskCancel = new CancellationTokenSource();
            attemptCancel = CancellationTokenSource.CreateLinkedTokenSource(taskCancel.Token);
            _taskCancelCts[id] = taskCancel;
            _attemptCts[id] = attemptCancel;
            _resumeSignals.GetOrAdd(id, _ => new ManualResetEventSlim(true)).Set();

            var createdAt = current?.CreatedAt ?? DateTimeOffset.UtcNow;
            UpdateLocked(new DownloadTaskSnapshot(id, operation.Title, DownloadTaskState.Queued, 0, null, null, null, DateTimeOffset.Now, CreatedAt: createdAt), persistImmediate: true);
        }

        _ = RunAsync(id, operation.Title, operation.Operation, taskCancel, attemptCancel);
        return true;
    }

    public bool Remove(Guid id)
    {
        var gate = _taskGates.GetOrAdd(id, _ => new object());
        ManualResetEventSlim? removedSignal = null;
        lock (gate)
        {
            if (!_tasks.TryGetValue(id, out var task) || task.State is not (DownloadTaskState.Completed or DownloadTaskState.Failed or DownloadTaskState.Canceled))
                return false;

            _tasks.TryRemove(id, out _);
            _operations.TryRemove(id, out _);
            _specs.TryRemove(id, out _);
            _speedSamples.TryRemove(id, out _);
            _statesBeforePause.TryRemove(id, out _);
            _pauseRequested.TryRemove(id, out _);
            _cancelRequested.TryRemove(id, out _);
            _pausedExited.TryRemove(id, out _);
            _resumeSignals.TryRemove(id, out removedSignal);
            SchedulePersist(immediate: true);
        }
        removedSignal?.Dispose();
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public DownloadTaskSnapshot? Get(Guid id) => _tasks.TryGetValue(id, out var task) ? task : null;

    private async Task RunAsync(
        Guid id,
        string title,
        Func<DownloadQueueContext, Task> operation,
        CancellationTokenSource taskCancel,
        CancellationTokenSource attemptCancel)
    {
        var gate = _taskGates.GetOrAdd(id, _ => new object());
        try
        {
            while (true)
            {
                try
                {
                    await AcquireSlotAsync(attemptCancel.Token).ConfigureAwait(false);
                    try
                    {
                        WaitIfPaused(id, taskCancel.Token);
                        await operation(new DownloadQueueContext(this, id, title, attemptCancel.Token, () => WaitIfPaused(id, taskCancel.Token))).ConfigureAwait(false);
                        WaitIfPaused(id, taskCancel.Token);
                    }
                    finally
                    {
                        ReleaseSlot();
                    }

                    lock (gate)
                    {
                        if (_cancelRequested.ContainsKey(id) || taskCancel.IsCancellationRequested)
                        {
                            SetStateLocked(id, DownloadTaskState.Canceled, persistImmediate: true);
                        }
                        else if (_pauseRequested.ContainsKey(id))
                        {
                            _pausedExited[id] = true;
                        }
                        else
                        {
                            SetStateLocked(id, DownloadTaskState.Completed, persistImmediate: true);
                        }
                    }
                    break;
                }
                catch (OperationCanceledException)
                {
                    CancellationTokenSource? nextAttempt = null;
                    lock (gate)
                    {
                        _attemptCts.TryRemove(id, out _);
                        if (_cancelRequested.ContainsKey(id) || taskCancel.IsCancellationRequested)
                        {
                            SetStateLocked(id, DownloadTaskState.Canceled, persistImmediate: true);
                        }
                        else if (_pauseRequested.ContainsKey(id))
                        {
                            _pausedExited[id] = true;
                        }
                        else if (_tasks.TryGetValue(id, out var snap) && snap.State != DownloadTaskState.Canceled)
                        {
                            // Resume raced with pause cancellation; restart cleanly with a fresh token.
                            nextAttempt = CancellationTokenSource.CreateLinkedTokenSource(taskCancel.Token);
                            _attemptCts[id] = nextAttempt;
                        }
                    }

                    if (nextAttempt is null) break;
                    attemptCancel.Dispose();
                    attemptCancel = nextAttempt;
                }
                catch (Exception exception)
                {
                    lock (gate)
                    {
                        var previous = _tasks.GetValueOrDefault(id);
                        UpdateLocked((previous ?? new DownloadTaskSnapshot(id, title, DownloadTaskState.Failed, 0, null, null, null, DateTimeOffset.Now))
                            with { State = DownloadTaskState.Failed, Error = exception.Message, UpdatedAt = DateTimeOffset.Now, BytesPerSecond = 0, EstimatedRemaining = null },
                            persistImmediate: true);
                    }
                    LogTaskFailure(id, title, exception);
                    break;
                }
            }
        }
        finally
        {
            lock (gate)
            {
                if (_attemptCts.TryGetValue(id, out var activeAttempt) && ReferenceEquals(activeAttempt, attemptCancel))
                    _attemptCts.TryRemove(id, out _);
                if (_taskCancelCts.TryGetValue(id, out var activeTaskCancel) && ReferenceEquals(activeTaskCancel, taskCancel))
                    _taskCancelCts.TryRemove(id, out _);
                _statesBeforePause.TryRemove(id, out _);
                _speedSamples.TryRemove(id, out _);
                if (!_pausedExited.ContainsKey(id) && _resumeSignals.TryGetValue(id, out var signal))
                {
                    try { signal.Set(); } catch (ObjectDisposedException) { }
                }
            }
            attemptCancel.Dispose();
            taskCancel.Dispose();
        }
    }

    internal void SetState(Guid id, DownloadTaskState state, string? source = null)
    {
        var gate = _taskGates.GetOrAdd(id, _ => new object());
        lock (gate)
        {
            SetStateLocked(id, state, source, persistImmediate: state is DownloadTaskState.Completed or DownloadTaskState.Failed or DownloadTaskState.Canceled or DownloadTaskState.Paused);
        }
    }

    internal void SetProgress(Guid id, long received, long? total, string? source)
    {
        if (!_tasks.TryGetValue(id, out var task)) return;
        if (task.State == DownloadTaskState.Paused) return;

        var now = DateTimeOffset.UtcNow;
        var previous = _speedSamples.GetOrAdd(id, (received, now));
        var elapsed = Math.Max(0.001, (now - previous.At).TotalSeconds);
        var speed = Math.Max(0, received - previous.Bytes) / elapsed;
        if (elapsed >= 0.5) _speedSamples[id] = (received, now);
        TimeSpan? remaining = total is > 0 && speed > 0 ? TimeSpan.FromSeconds(Math.Max(0, total.Value - received) / speed) : null;
        var updated = task with { State = DownloadTaskState.Downloading, BytesReceived = received, TotalBytes = total, Source = source, UpdatedAt = now, BytesPerSecond = speed, EstimatedRemaining = remaining };
        if (elapsed >= 0.1 || (total is not null && received >= total.Value))
            Update(updated, persistImmediate: false);
        else
            _tasks[id] = updated;
    }

    private void SetStateLocked(Guid id, DownloadTaskState state, string? source = null, bool persistImmediate = false)
    {
        if (!_tasks.TryGetValue(id, out var task)) return;
        if (task.State == DownloadTaskState.Paused && _pauseRequested.ContainsKey(id) && state != DownloadTaskState.Canceled)
            return;
        UpdateLocked(task with
        {
            State = state,
            Source = source ?? task.Source,
            UpdatedAt = DateTimeOffset.Now,
            BytesPerSecond = state is DownloadTaskState.Completed or DownloadTaskState.Failed or DownloadTaskState.Canceled or DownloadTaskState.Paused ? 0 : task.BytesPerSecond,
            EstimatedRemaining = state is DownloadTaskState.Completed or DownloadTaskState.Failed or DownloadTaskState.Canceled or DownloadTaskState.Paused ? null : task.EstimatedRemaining
        }, persistImmediate);
    }

    private void Update(DownloadTaskSnapshot task, bool persistImmediate = false)
    {
        _tasks[task.Id] = task;
        SchedulePersist(persistImmediate);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateLocked(DownloadTaskSnapshot task, bool persistImmediate)
    {
        _tasks[task.Id] = task;
        SchedulePersist(persistImmediate);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void WaitIfPaused(Guid id, CancellationToken cancellationToken)
    {
        if (_resumeSignals.TryGetValue(id, out var resumeSignal)) resumeSignal.Wait(cancellationToken);
    }

    private async Task AcquireSlotAsync(CancellationToken cancellationToken)
    {
        TaskCompletionSource waiter;
        lock (_concurrencyGate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_activeCount < _maxConcurrency)
            {
                _activeCount++;
                return;
            }
            waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Enqueue(waiter);
        }

        using var registration = cancellationToken.Register(static state => ((TaskCompletionSource)state!).TrySetCanceled(), waiter);
        await waiter.Task.ConfigureAwait(false);
    }

    private void ReleaseSlot()
    {
        lock (_concurrencyGate)
        {
            while (_waiters.Count > 0)
            {
                var candidate = _waiters.Dequeue();
                if (candidate.TrySetResult())
                {
                    return;
                }
            }
            if (_activeCount > 0) _activeCount--;
        }
    }

    private void RehydrateStoredOperations()
    {
        if (_operationFactory is null) return;
        foreach (var (id, spec) in _specs)
        {
            if (_operations.ContainsKey(id) || !_tasks.TryGetValue(id, out var task)) continue;
            var op = TryCreateOperation(spec);
            if (op is null) continue;
            _operations[id] = (task.Title, op);
            if (task.State == DownloadTaskState.Failed && task.Error is not null && task.Error.StartsWith("上次关闭时", StringComparison.Ordinal))
            {
                _tasks[id] = task with { State = DownloadTaskState.Paused, Error = null };
                _pauseRequested[id] = true;
                _pausedExited[id] = true;
                _resumeSignals.GetOrAdd(id, _ => new ManualResetEventSlim(false));
            }
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private Func<DownloadQueueContext, Task>? TryCreateOperation(PersistedDownloadSpec spec)
    {
        try { return _operationFactory?.Invoke(spec); }
        catch { return null; }
    }

    private void SchedulePersist(bool immediate)
    {
        if (string.IsNullOrWhiteSpace(_persistencePath)) return;
        lock (_persistScheduleGate)
        {
            _persistDirty = true;
            if (!immediate && (DateTimeOffset.UtcNow - _lastPersistUtc).TotalMilliseconds < 800)
            {
                if (_persistLoopActive) return;
                _persistLoopActive = true;
                _ = FlushLoopAsync(delayBeforeFirstWrite: true);
                return;
            }
            if (_persistLoopActive) return;
            _persistLoopActive = true;
            _ = FlushLoopAsync(delayBeforeFirstWrite: false);
        }
    }

    private async Task FlushLoopAsync(bool delayBeforeFirstWrite)
    {
        if (delayBeforeFirstWrite) await Task.Delay(800).ConfigureAwait(false);
        while (true)
        {
            lock (_persistScheduleGate)
            {
                if (!_persistDirty)
                {
                    _persistLoopActive = false;
                    return;
                }
                _persistDirty = false;
            }

            await SaveSnapshotToDiskAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task SaveSnapshotToDiskAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_persistencePath)) return;
        await _persistFileGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var directory = Path.GetDirectoryName(_persistencePath);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);

            var payload = _tasks.Values
                .OrderByDescending(t => t.CreatedAt ?? t.UpdatedAt)
                .Take(100)
                .Select(t => new PersistedDownloadTaskRecord(
                    t.Id,
                    t.Title,
                    t.State,
                    t.BytesReceived,
                    t.TotalBytes,
                    t.Source,
                    t.Error,
                    t.UpdatedAt,
                    t.CreatedAt ?? t.UpdatedAt,
                    _specs.TryGetValue(t.Id, out var spec) ? spec : null))
                .ToList();

            var tempPath = _persistencePath + ".tmp";
            var json = JsonSerializer.Serialize(payload, JsonOptions);
            await File.WriteAllTextAsync(tempPath, json, cancellationToken).ConfigureAwait(false);
            File.Move(tempPath, _persistencePath, overwrite: true);
            _lastPersistUtc = DateTimeOffset.UtcNow;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
        finally
        {
            _persistFileGate.Release();
        }
    }

    private static void TryCancel(CancellationTokenSource? cts)
    {
        if (cts is null) return;
        try { cts.Cancel(); } catch (ObjectDisposedException) { }
    }

    private void LogTaskFailure(Guid id, string title, Exception exception)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var directory = Path.GetDirectoryName(_logPath) ?? LauncherPaths.LogsDirectory;
                Directory.CreateDirectory(directory);
                var line = $"{DateTimeOffset.UtcNow:O}\t任务失败\t{id:N}\t{title}\t{exception.GetType().Name}: {exception.Message}{Environment.NewLine}";
                await File.AppendAllTextAsync(_logPath, line);
            }
            catch { }
        });
    }
}

public sealed class DownloadQueueContext
{
    private readonly DownloadQueue _queue;
    private readonly Action _waitIfPaused;
    internal DownloadQueueContext(DownloadQueue queue, Guid id, string title, CancellationToken cancellationToken, Action waitIfPaused)
    {
        _queue = queue; Id = id; Title = title; CancellationToken = cancellationToken; _waitIfPaused = waitIfPaused;
    }
    public Guid Id { get; }
    public string Title { get; }
    public CancellationToken CancellationToken { get; }
    public void SetState(DownloadTaskState state)
    {
        _waitIfPaused();
        _queue.SetState(Id, state);
    }
    public void Report(long received, long? total = null, string? source = null)
    {
        _waitIfPaused();
        _queue.SetProgress(Id, received, total, source);
    }
}
