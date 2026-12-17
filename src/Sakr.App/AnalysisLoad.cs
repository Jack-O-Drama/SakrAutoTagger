using System.IO;
using Sakr.Project;

namespace Sakr.App;

/// <summary>Carga para os testes de ritmo: repete a análise de todas as roupas até ser encerrada, sem aproveitar nada da rodada anterior.</summary>
internal sealed class AnalysisLoad : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _work;

    /// <summary>Roupas medidas até agora, em todas as rodadas.</summary>
    public int Measured;

    public AnalysisLoad(Analyzer analyzer, IGarmentSource source, int workers, int helpers, string folder) => _work = Task.Run(async () =>
    {
        while (!_stop.IsCancellationRequested)
        {
            // Sem isto, o fim da rodada continuaria na própria thread de análise, que acabaria esperando por ela mesma.
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            string file = Path.Combine(folder, "carga.json");
            File.Delete(file);
            int left = source.Garments.Count;
            using var queue = new AnalysisQueue(analyzer, source, new AnalysisCache(file), workers, helpers);
            queue.Completed += _ => { Interlocked.Increment(ref Measured); if (Interlocked.Decrement(ref left) == 0) done.TrySetResult(); };
            queue.Start();
            try { await done.Task.WaitAsync(_stop.Token); } catch (OperationCanceledException) { }
        }
    });

    public void Dispose()
    {
        _stop.Cancel();
        _work.Wait();
        _stop.Dispose();
    }
}
