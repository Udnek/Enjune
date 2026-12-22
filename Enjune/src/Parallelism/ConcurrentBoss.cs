using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Enjune.Logger;
using Enjune.Misc;

namespace Enjune.Parallelism;

/// <summary>
/// Enqueues jobs into boss' queue.
/// Item in that queue can be canceled. But once they got into workers' hands they can not be canceled.
/// Boss's queue contains only jobs with unique key 
/// </summary>
[LogParams(logCallingMethod: true)]
public class ConcurrentBoss<TJobKey, TIn, TOut> : AbstractDisposable where TJobKey : IEquatable<TJobKey>
{
    private readonly UniqueQueue<TJobKey> _bossQueue = new();
    private readonly Dictionary<TJobKey, TIn> _bossQueueData = new();
    private readonly Dictionary<TJobKey, int> _keyToWorkingOnCount = new();
    private readonly Queue<(TJobKey, TOut)> _done = new();
    
    private readonly ConcurrentWorkers<TJobKey, TIn, TOut> _workers;
    private readonly int _numWorkers;
    private readonly int _numJobsAtWorkersQueue;

    #region Public Api

    public ConcurrentBoss(int numWorkers, int numJobsAtWorkersQueue,
        ConcurrentWorkers<TJobKey, TIn, TOut> workers)
    {
        _numWorkers = numWorkers;
        _numJobsAtWorkersQueue = numJobsAtWorkersQueue;
        _workers = workers;
    }

    /// <summary>
    /// Enqueues job into boss' queue if job with same key is not queued already
    /// </summary>
    public bool TryEnqueue(TJobKey jobKey, TIn input)
    {
        if (!_bossQueue.Enqueue(jobKey)) 
            return false;
        
        _bossQueueData[jobKey] = input;
        return true;
    }
    
    /// <summary>
    /// Removes job from boss' queue, but not from worker's
    /// </summary>
    public bool TryRemoveFromBossQueue(TJobKey jobKey, [MaybeNullWhen(false)] out TIn input)
    {
        if (_bossQueue.Remove(jobKey))
        {
            input = _bossQueueData[jobKey];
            _bossQueueData.Remove(jobKey); // we don't need to store it anymore
            return true;
        }

        input = default;
        return false;
    }
    
    public bool TryDequeueDone([MaybeNullWhen(false)] out TJobKey key, [MaybeNullWhen(false)] out TOut output)
    {
        PullFromWorkers();   
        
        var dequeued = _done.TryDequeue(out var tuple);
        (key, output) = tuple;
        return dequeued;
    }

    public bool IsJobQueued(TJobKey key) => _bossQueue.Contains(key);

    public bool IsJobWorking(TJobKey key)
        => _keyToWorkingOnCount.GetValueOrDefault(key, 0) > 0;

    /// <summary>
    /// Dispatches queued jobs into worker
    /// Returns true if all jobs in boss' queue were dispatched
    /// </summary>
    public bool DispatchJobs()
    {
        if (!_workers.HasStarted)
            _workers.Start(_numWorkers);
            
        while (_workers.PendingJobsCount < _numJobsAtWorkersQueue)
        {
            if (!_bossQueue.TryDequeue(out var key))
                break;
            var sameJobs = _keyToWorkingOnCount.GetValueOrDefault(key, 0);
            if (sameJobs == 1)
                _keyToWorkingOnCount.Remove(key);
            else
                _keyToWorkingOnCount[key] = sameJobs - 1;
            bool removed = _bossQueueData.Remove(key, out var job);
            Debug.Assert(removed);
            _workers.Enqueue(key, job!);
        }

        return _bossQueue.Count == 0;
    }
    
    public void Stop()
    {
        if (_workers.HasStarted)
            _workers.Stop();
    }

    #endregion
    
    #region Private Api

    private void PullFromWorkers()
    {
        while (_workers.TryDequeueDone(out var key, out var output))
        {
            _done.Enqueue((key, output));
            _keyToWorkingOnCount[key] = _keyToWorkingOnCount.GetValueOrDefault(key, 0) + 1;
        }
    }
    
    protected override void DisposeData() => _workers.Dispose();

    #endregion
}