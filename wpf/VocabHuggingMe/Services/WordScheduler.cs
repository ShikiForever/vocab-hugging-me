using VocabHuggingMe.Models;

namespace VocabHuggingMe.Services;

public sealed class WordScheduler
{
    private readonly Random _rng = new();
    private List<WordEntry> _pool = [];
    private List<int> _shuffled = [];
    private int _cursor;
    private readonly List<WordEntry> _history = [];
    private int _historyPos = -1;

    public WordEntry? Current { get; private set; }
    public bool CanGoBack => _historyPos > 0;

    private List<WordEntry> _all = [];
    private HashSet<string>? _learned;
    private HashSet<string> _snapshot = [];

    public void SetPool(List<WordEntry> words, PlaybackOrder order, bool skipLearned, HashSet<string> learned)
    {
        _all = words;
        _learned = skipLearned ? learned : null;
        RefreshEligible(order);
        _history.Clear();
        _historyPos = -1;
        Current = null;
    }

    private void RefreshEligible(PlaybackOrder order)
    {
        _snapshot = _learned is null ? [] : new(_learned);
        _pool = _all.Where(w => !_snapshot.Contains(w.StudyKey)).ToList();
        if (_pool.Count == 0) _pool = _all;
        RebuildOrder(order);
    }

    private void RebuildOrder(PlaybackOrder order)
    {
        _cursor = 0;
        _shuffled = Enumerable.Range(0, _pool.Count).ToList();
        if (order == PlaybackOrder.ShuffleNoRepeat)
        {
            for (int i = _shuffled.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (_shuffled[i], _shuffled[j]) = (_shuffled[j], _shuffled[i]);
            }
        }
    }

    public WordEntry? Next(PlaybackOrder order)
    {
        if (_learned is not null && !_snapshot.SetEquals(_learned))
        {
            RefreshEligible(order);
            if (_historyPos + 1 < _history.Count)
                _history.RemoveRange(_historyPos + 1, _history.Count - _historyPos - 1);
        }
        if (_pool.Count == 0) return null;
        if (_historyPos + 1 < _history.Count)
        {
            Current = _history[++_historyPos];
            return Current;
        }

        int idx;
        if (order == PlaybackOrder.Random)
        {
            idx = _rng.Next(_pool.Count);
        }
        else
        {
            if (_cursor >= _shuffled.Count) RebuildOrder(order);
            idx = _shuffled[_cursor++];
        }

        var next = _pool[idx];
        if (_history.Count >= 300)
        {
            _history.RemoveAt(0);
            _historyPos = Math.Max(0, _historyPos - 1);
        }
        _history.Add(next);
        _historyPos = _history.Count - 1;
        Current = next;
        return Current;
    }

    public WordEntry? Previous()
    {
        if (_historyPos <= 0) return Current;
        Current = _history[--_historyPos];
        return Current;
    }
}
