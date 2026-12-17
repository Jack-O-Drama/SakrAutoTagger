using System.Collections.Concurrent;

namespace Sakr.Project;

/// <summary>
/// Roda a medição em threads de prioridade baixa, em número fixo. No grupo de threads comum do .NET ela ocuparia todos os
/// núcleos com a mesma prioridade da janela, e a tela engasgaria.
/// </summary>
public sealed class QuietScheduler : TaskScheduler, IDisposable
{
    private readonly BlockingCollection<Task> _tasks = [];
    private readonly Thread[] _threads;

    /// <param name="threads">Zero deixa tudo na thread que chamou.</param>
    public QuietScheduler(int threads)
    {
        _threads = [.. Enumerable.Range(0, Math.Max(0, threads)).Select(i => new Thread(() => { foreach (var task in _tasks.GetConsumingEnumerable()) TryExecuteTask(task); })
            { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = $"Medição {i + 1}" })];
        foreach (var thread in _threads) thread.Start();
    }

    public override int MaximumConcurrencyLevel => _threads.Length + 1;

    /// <summary>Roda na thread atual, e o que for dividido lá dentro vai para as threads daqui.</summary>
    public T Run<T>(Func<T> work)
    {
        var task = new Task<T>(work);
        task.RunSynchronously(this);
        return task.GetAwaiter().GetResult();
    }

    protected override void QueueTask(Task task)
    {
        if (_threads.Length == 0) TryExecuteTask(task); else _tasks.Add(task);
    }

    protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => TryExecuteTask(task);

    protected override IEnumerable<Task> GetScheduledTasks() => [.. _tasks];

    public void Dispose()
    {
        _tasks.CompleteAdding();
        foreach (var thread in _threads) thread.Join();
        _tasks.Dispose();
    }
}
