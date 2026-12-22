using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Enjune.Misc;

public class UniqueQueue<T> where T : IEquatable<T> {
    private readonly HashSet<T> _set = new();
    private readonly Queue<T> _queue = new();

    public int Count => _set.Count;

    public void Clear() {
        _set.Clear();
        _queue.Clear();
    }
    
    public bool Contains(T item) {
        return _set.Contains(item);
    }

    public bool Enqueue(T item) {
        if (_set.Add(item)) {
            _queue.Enqueue(item);
            return true;
        }

        return false;
    }

    public bool Remove(T item) => _set.Remove(item);

    public bool TryDequeue([MaybeNullWhen(false)] out T result)
    {
        // trying to deque until it was in set
        while (true)
        {
            if (!_queue.TryDequeue(out result)) 
                return false;
            
            if (_set.Remove(result))
                return true;
        }
    }
}