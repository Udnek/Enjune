using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;
using Enjune.Logger;
using Enjune.Misc;

namespace Enjune.Parallelism;

/// <summary>
/// Dispatches tasks between threads from PendingQueue and returns into DoneQueue
/// </summary>
[LogParams(logCallingMethod: true)]
public abstract class ConcurrentWorkers<TJobKey, TIn, TOut> : AbstractDisposable where TJobKey : IEquatable<TJobKey>
{
    private int _maxParallelWorkers;
    
    private readonly ConcurrentQueue<(TJobKey Key, TOut Output)> 
        _done = [];
    private readonly BlockingCollection<(TJobKey Key, TIn Input)>
        _pendingJobs = new(new ConcurrentQueue<(TJobKey Key, TIn Input)>());
    
    private SemaphoreSlim? _taskSlots;
    private Task? _dispatcherTask;
    private CancellationTokenSource? _dispatcherCanceller;
    
    #region Public Api
    
    public void Start(int maxParallelWorkers)
    {
        if (HasStarted)
        {
            Logger.Logger.Error(this, "Worker has started already");
            return;
        }

        if (maxParallelWorkers <= 0)
        {
            Logger.Logger.Error(this, $"{nameof(maxParallelWorkers)} must be > 0");
            return;
        }
        
        _maxParallelWorkers = maxParallelWorkers;
        _taskSlots = new(maxParallelWorkers, maxParallelWorkers);
        _dispatcherCanceller = new CancellationTokenSource();
        _dispatcherTask = Task.Run(async () =>
        {
            try
            {
                var token = _dispatcherCanceller.Token;
                foreach (var job in _pendingJobs.GetConsumingEnumerable(token))
                {
                    await _taskSlots.WaitAsync(token);
                    ThreadPool.QueueUserWorkItem(DoJob, job);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Logger.Logger.Error(this, $"Error in dispatcher loop: {e}");
            }
        });
    }
    
    public void Stop()
    {
        if (!HasStarted)
        {
            Logger.Logger.Error(this, "Worker has not started yet");
            return;
        }

        // cancel
        _dispatcherCanceller!.Cancel();
        // wait for dispatcher
        _dispatcherTask!.Wait();
        // wait for tasks to finish 
        for (int _ = 0; _ < _maxParallelWorkers; _++)
            _taskSlots!.Wait();
        
        // dispose
        _dispatcherCanceller.Dispose();
        _taskSlots!.Dispose();
        while (_pendingJobs.TryTake(out _)) { } // clear pending jobs
        _dispatcherTask = null;
        _dispatcherCanceller = null;
        
        Logger.Logger.Info(this, "Successfully stopped");
    }
    
    /// <summary>
    /// Has parallel task dispatcher started
    /// </summary>
    public bool HasStarted => _dispatcherTask != null;

    /// <summary>
    /// Amount of jobs being currently in queue
    /// </summary>
    public int PendingJobsCount => _pendingJobs.Count;  
    
    /// <summary>
    /// Add new job for worker in FIFO order
    /// </summary>
    public void Enqueue(TJobKey key, TIn input)
    {
        if (!HasStarted)
        {
            Logger.Logger.Error(this, "Worker hasn't started yet");
            return;
        }
        _pendingJobs.Add((key, input));
    }
    
    
    private void DoJob(object? rawJob)
    {
        var job = ((TJobKey Key, TIn Input)) rawJob!;

        // trying to execute job
        try
        {
            var res = Work(job.Input); // working
            _done.Enqueue((job.Key, res));
        }
        catch (Exception e)
        {
            Logger.Logger.Error(this, $"Exception during work: \n{e}");
        }
        finally
        {
            _taskSlots!.Release();
        }
    }
    
    /// <summary>
    /// Tries to deque done works if any
    /// </summary>
    public bool TryDequeueDone([MaybeNullWhen(false)] out TJobKey key, [MaybeNullWhen(false)] out TOut output)
    {
        var dequeued = _done.TryDequeue(out var tuple);
        (key, output) = tuple;
        return dequeued;
    }
    
    #endregion

    #region Private

    protected abstract TOut Work(TIn job);

    protected override void DisposeData() => Utils.DisposeAllFields(this);

    #endregion
}