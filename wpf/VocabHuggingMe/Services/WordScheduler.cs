using VocabHuggingMe.Models;

namespace VocabHuggingMe.Services;

public sealed class RoundState
{
    public int Rounds { get; set; }
    public bool Complete { get; set; }
    public string Current { get; set; } = "";
    public long Stamp { get; set; }
    public int Seed { get; set; } = Random.Shared.Next();
    public string Token { get; set; } = Guid.NewGuid().ToString("N");
}

public sealed class Hit
{
    public long Count { get; set; }
    public Dictionary<PlaybackOrder, string> Seen { get; set; } = [];
}

public sealed class Ledger
{
    public long Count { get; set; }
    public DateTime Last { get; set; }
    public int Daily { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public int Today => Last.Date == DateTime.Today ? Daily : 0;
    public Dictionary<PlaybackOrder, RoundState> Modes { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public Dictionary<string, Hit> Hits { get; set; } = [];
    public RoundState Round(PlaybackOrder mode)
    {
        if (!Modes.TryGetValue(mode, out var state)) Modes[mode] = state = new();
        return state;
    }
    public bool Seen(string key, PlaybackOrder mode) => Hits.TryGetValue(key, out var h) && h.Seen.GetValueOrDefault(mode) == Round(mode).Token;
    public long Plays(string key) => Hits.GetValueOrDefault(key)?.Count ?? 0;
    public void Start(PlaybackOrder mode) => Modes[mode] = new() { Rounds = Round(mode).Rounds };
}

public sealed class WordScheduler(LocalStore store, AppConfig cfg)
{
    public const string Review = "复习 · ", Full = "全量复习 · ";
    readonly Dictionary<string, Ledger> records = store.All<Ledger>("progress");
    public IEnumerable<KeyValuePair<string, Ledger>> Records => records;
    public Ledger Stats(string scope)
    {
        if (!records.TryGetValue(scope, out var l)) records[scope] = l = new();
        if (l.Count > 0 && l.Hits.Count == 0) l.Hits = store.All<Hit>("hits:" + scope);
        return l;
    }
    readonly List<WordEntry> history = [];
    int pos = -1;
    public WordEntry? Current => pos < 0 ? null : history[pos];
    public bool CanGoBack => pos > 0;
    public bool Finished { get; private set; }
    public List<VocabBook> Sources { get; private set; } = [];
    sealed record Pool(string Name, List<WordEntry> Eligible, Ledger Data, bool Always);
    readonly List<Pool> pools = [];
    public static string ItemKey(string scope, WordEntry word) => scope.StartsWith(Review) ? word.StudyKey : word.Key;
    public static VocabBook ReviewBook(string target, VocabService vocab, AppConfig config)
    {
        var words = vocab.Books.SelectMany(b => b.Words).Where(w => target switch
        {
            "已学" => config.LearnedWords.Contains(w.StudyKey),
            "全部收藏" => config.IsStarred(w.StudyKey),
            _ => config.IsInFolder(w.StudyKey, target)
        }).Where(w => target == "已学" || config.IncludeLearnedInReview || !config.LearnedWords.Contains(w.StudyKey));
        return new() { Name = Review + target, Words = words.DistinctBy(w => w.StudyKey).ToList() };
    }
    public void SetBooks(List<VocabBook> books)
    {
        Sources = books;
        history.Clear(); pos = -1; Finished = false;
        Refresh();
        var saved = pools.Select(p => (p, s: p.Data.Round(cfg.Order))).OrderByDescending(x => x.s.Stamp)
            .Select(x => x.p.Eligible.FirstOrDefault(w => ItemKey(x.p.Name, w) == x.s.Current)).FirstOrDefault(w => w != null);
        if (saved != null) Push(saved);
    }
    public void Refresh()
    {
        pools.Clear();
        Finished = false;
        if (pos + 1 < history.Count) history.RemoveRange(pos + 1, history.Count - pos - 1);
        foreach (var book in Sources)
        {
            bool skip = cfg.SkipLearned && !book.Name.StartsWith(Review);
            var items = book.Words.Where(w => !skip || !cfg.LearnedWords.Contains(w.StudyKey)).ToList();
            bool full = items.Count == 0 && skip;
            if (full) items = book.Words.ToList();
            if (items.Count == 0) continue;
            var scope = full ? Full + book.Name : book.Name;
            var data = Stats(scope);
            var state = data.Round(cfg.Order);
            bool covered = items.All(w => data.Seen(ItemKey(scope, w), cfg.Order));
            if (state.Complete != covered)
            {
                state.Complete = covered;
                if (covered) state.Rounds++;
                store.Put("progress", scope, data);
            }
            if (cfg.Order == PlaybackOrder.ShuffleNoRepeat) Shuffle(items, state.Seed);
            pools.Add(new(scope, items, data, full));
        }
    }
    // Stable ranks preserve the remaining permutation when a word is added or removed.
    static void Shuffle(List<WordEntry> items, int seed)
    {
        uint Rank(WordEntry w)
        {
            uint h = (uint)seed;
            foreach (var c in w.Key) h = (h ^ c) * 16777619u;
            h ^= h >> 16; h *= 0x7feb352d; h ^= h >> 15; h *= 0x846ca68b; return h ^ (h >> 16);
        }
        var sorted = items.OrderBy(Rank).ToArray();
        items.Clear(); items.AddRange(sorted);
    }
    public void Unlearn(IEnumerable<VocabBook> books, HashSet<string> restored)
    {
        if (restored.Count == 0) return;
        store.Atomic(() =>
        {
            foreach (var b in books.Where(b => records.ContainsKey(b.Name)))
            {
                var data = Stats(b.Name);
                foreach (var word in b.Words.Where(w => restored.Contains(w.StudyKey)))
                {
                    if (!data.Hits.TryGetValue(word.Key, out var hit)) continue;
                    hit.Seen.Clear();
                    store.Put("hits:" + b.Name, word.Key, hit);
                    foreach (var s in data.Modes.Values) { s.Complete = false; if (s.Current == word.Key) s.Current = ""; }
                    store.Put("progress", b.Name, data);
                }
            }
        });
    }
    public void Reset(string? scope, bool roundOnly)
    {
        store.Atomic(() =>
        {
            foreach (var name in records.Keys.Where(n => scope == null || scope == n).ToList())
            {
                if (roundOnly)
                {
                    var data = Stats(name);
                    data.Start(cfg.Order); store.Put("progress", name, data);
                }
                else
                {
                    store.Remove("progress", name);
                    store.Clear("hits:" + name);
                    records.Remove(name);
                }
            }
        });
        SetBooks(Sources);
    }
    WordEntry Push(WordEntry w)
    {
        if (history.Count >= 300) history.RemoveAt(0);
        history.Add(w); pos = history.Count - 1; return w;
    }
    public WordEntry? Previous()
    {
        if (pos > 0) pos--;
        return Current;
    }
    // Keep each book's own cursor. Only the choice of the next book is weighted.
    readonly Dictionary<string, int> credit = [];
    string lastWeights = "";
    Pool Pick(List<Pool> active)
    {
        var names = Sources.Select(b => b.Name).ToList();
        var profile = MixProfile.Get(cfg, names);
        var sizes = Sources.ToDictionary(b => b.Name, b => b.Words.Count);
        var weights = profile.Mode == 2 ? profile.Shares : MixProfile.Divide(names, 1000, k => profile.Mode == 1 ? 1 : sizes[k]);
        int Weight(Pool p) => weights[p.Always ? p.Name[Full.Length..] : p.Name];
        var signature = string.Join("\n", active.Select(p => $"{p.Name}:{Weight(p)}"));
        if (signature != lastWeights) { credit.Clear(); lastWeights = signature; }
        foreach (var p in active) credit[p.Name] = credit.GetValueOrDefault(p.Name) + Weight(p);
        var chosen = active.MaxBy(p => credit[p.Name])!;
        credit[chosen.Name] -= active.Sum(Weight);
        return chosen;
    }
    public WordEntry? Next(bool manual = false)
    {
        if (pos + 1 < history.Count) return history[++pos];
        var mode = cfg.Order;
        bool Done(Pool p) => p.Data.Round(mode).Complete || p.Eligible.All(w => p.Data.Seen(ItemKey(p.Name, w), mode));
        var active = pools.Where(p => cfg.Loop || p.Always || !Done(p)).ToList();
        if (active.Count == 0 && manual)
        {
            store.Atomic(() =>
            {
                foreach (var p in pools)
                {
                    p.Data.Start(mode);
                    if (mode == PlaybackOrder.ShuffleNoRepeat) Shuffle(p.Eligible, p.Data.Round(mode).Seed);
                    store.Put("progress", p.Name, p.Data);
                }
            });
            active = pools.ToList();
        }
        if (active.Count == 0) { Finished = true; return null; }
        Finished = false;
        var pool = active.Count == 1 ? active[0] : Pick(active);
        var data = pool.Data;
        if (Done(pool))
        {
            data.Start(mode);
            if (mode == PlaybackOrder.ShuffleNoRepeat) Shuffle(pool.Eligible, data.Round(mode).Seed);
        }
        var state = data.Round(mode);
        var next = mode == PlaybackOrder.Random ? pool.Eligible[Random.Shared.Next(pool.Eligible.Count)]
            : pool.Eligible.First(w => !data.Seen(ItemKey(pool.Name, w), mode));
        string key = ItemKey(pool.Name, next);
        if (!data.Hits.TryGetValue(key, out var hit)) data.Hits[key] = hit = new();
        hit.Count++; hit.Seen[mode] = state.Token;
        data.Count++; data.Daily = data.Today + 1; data.Last = DateTime.Now;
        state.Stamp = DateTime.UtcNow.Ticks; state.Current = key;
        if (Done(pool)) { state.Complete = true; state.Rounds++; }
        store.Atomic(() => { store.Put("hits:" + pool.Name, key, hit); store.Put("progress", pool.Name, data); });
        return Push(next);
    }
}
