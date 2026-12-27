namespace VocabHuggingMe.Models;

public sealed record SourceChoice(List<string> Books, string Review)
{
    public string Id => Review.Length > 0 ? "R:" + Review : "B:" + Key(Books);
    public static string Key(IEnumerable<string> names) => string.Join("\n", names.Order(StringComparer.Ordinal));
    public static SourceChoice Current(AppConfig cfg) => new([.. cfg.SelectedBooks], cfg.ReviewTarget);
    public static void Remember(AppConfig cfg)
    {
        var now = Current(cfg);
        if (now.Books.Count == 0 && now.Review.Length == 0) return;
        cfg.RecentSources.RemoveAll(s => s.Id == now.Id);
        cfg.RecentSources.Insert(0, now);
        if (cfg.RecentSources.Count > 6) cfg.RecentSources.RemoveRange(6, cfg.RecentSources.Count - 6);
    }
}

// Shares are tenths of one percent. The sum is exactly 1000 after every edit.
public sealed class MixProfile
{
    public int Mode { get; set; }
    public Dictionary<string, int> Shares { get; set; } = [];
    public HashSet<string> Locked { get; set; } = [];
    public MixProfile Copy() => new() { Mode = Mode, Shares = new(Shares), Locked = new(Locked) };
    public static MixProfile Get(AppConfig cfg, List<string> names)
    {
        if (cfg.MixMemory.TryGetValue(SourceChoice.Key(names), out var p) && p.Shares.Count == names.Count &&
           names.All(k => p.Shares.GetValueOrDefault(k) > 0) && p.Shares.Values.Sum() == 1000) return p.Copy();
        return new() { Mode = cfg.EqualMix ? 1 : 0, Shares = Divide(names, 1000, _ => 1) };
    }
    public static Dictionary<string, int> Divide(List<string> keys, int total, Func<string, int> weight)
    {
        Dictionary<string, int> values = [];
        if (keys.Count == 0) return values;
        var sum = keys.Sum(k => (long)Math.Max(1, weight(k)));
        double Exact(string key) => total * (double)Math.Max(1, weight(key)) / sum;
        foreach (var k in keys) values[k] = Math.Max(total >= keys.Count ? 1 : 0, (int)Exact(k));
        var left = total - values.Values.Sum();
        while (left != 0)
        {
            int step = Math.Sign(left);
            var key = keys.Where(k => step > 0 || values[k] > 1).MaxBy(k => step * (Exact(k) - values[k]))!;
            values[key] += step; left -= step;
        }
        return values;
    }
    public bool Set(string key, int value)
    {
        if (Locked.Contains(key)) return false;
        var rest = Shares.Keys.Where(k => k != key && !Locked.Contains(k)).ToList();
        if (rest.Count == 0) return false;
        int amount = 1000 - Locked.Sum(k => Shares[k]);
        value = Math.Clamp(value, 1, amount - rest.Count);
        var split = Divide(rest, amount - value, k => Shares[k]);
        Shares[key] = value;
        foreach (var (k, v) in split) Shares[k] = v;
        return true;
    }
    public MixProfile Resize(List<string> names)
    {
        if (names.Count < 2) return new() { Shares = Divide(names, 1000, _ => 1) };
        var keep = Mode == 2 ? Locked.Intersect(names).ToHashSet() : new HashSet<string>();
        var flexible = names.Except(keep).ToList();
        int budget = 1000 - keep.Sum(k => Shares[k]);
        if (budget < flexible.Count || flexible.Count == 0 && budget > 0)
            throw new InvalidOperationException("请先解锁一项比例，再修改词库。");
        var old = flexible.Where(Shares.ContainsKey).ToList();
        var added = flexible.Except(old).ToList();
        int incoming = old.Count == 0 ? budget : Math.Min(budget - old.Count, (int)Math.Round(1000d * added.Count / names.Count));
        incoming = Math.Max(added.Count, incoming);
        var next = keep.ToDictionary(k => k, k => Shares[k]);
        foreach (var (k, v) in Divide(added, incoming, _ => 1)) next[k] = v;
        foreach (var (k, v) in Divide(old, budget - incoming, k => Shares[k])) next[k] = v;
        return new() { Mode = Mode, Locked = keep, Shares = next };
    }
}

public sealed class MixDraft
{
    public List<string> Names { get; private set; }
    public string Review { get; set; }
    public MixProfile Profile { get; private set; }
    public readonly List<VocabBook> Books;
    public readonly Dictionary<string, int> Sizes;
    readonly AppConfig config;
    readonly Dictionary<string, MixProfile> pending = [];
    public MixDraft(AppConfig cfg, List<VocabBook> books)
    {
        config = cfg; Books = books;
        Sizes = books.ToDictionary(b => b.Name, b => b.Words.Count);
        Names = cfg.SelectedBooks.Where(Sizes.ContainsKey).Distinct().ToList();
        if (Names.Count == 0 && books.Count > 0) Names.Add(Sizes.ContainsKey(cfg.SelectedBook) ? cfg.SelectedBook : books[0].Name);
        Review = cfg.ReviewTarget;
        Profile = MixProfile.Get(cfg, Names);
    }
    public Dictionary<string, int> Percentages() => Profile.Mode == 2 ? Profile.Shares :
        MixProfile.Divide(Names, 1000, k => Profile.Mode == 1 ? 1 : Sizes[k]);
    public void SetMode(int mode)
    {
        if (mode == 2 && Profile.Mode != 2) Profile.Shares = Percentages();
        if (mode != 2) Profile.Locked.Clear();
        Profile.Mode = mode;
    }
    public void Select(IEnumerable<string> names)
    {
        var next = names.Where(k => Sizes.GetValueOrDefault(k) > 0).Distinct().ToList();
        if (next.Count == 0) throw new InvalidOperationException("请至少保留一个非空词库。");
        if (next.Count > 1000) throw new InvalidOperationException("最多同时选择 1,000 个词库。");
        Remember();
        var key = SourceChoice.Key(next);
        Profile = pending.TryGetValue(key, out var edited) ? edited.Copy() :
            config.MixMemory.ContainsKey(key) ? MixProfile.Get(config, next) :
            Names.Count < 2 ? MixProfile.Get(config, next) : Profile.Resize(next);
        Names = next; Review = "";
    }
    void Remember() { if (Names.Count > 1) pending[SourceChoice.Key(Names)] = Profile.Copy(); }
    public void Commit()
    {
        if (Names.Count == 0) return;
        Remember();
        foreach (var (key, value) in pending)
        {
            config.MixMemory.Remove(key);
            config.MixMemory[key] = value;
        }
        while (config.MixMemory.Count > 50) config.MixMemory.Remove(config.MixMemory.Keys.First());
        config.SelectedBooks = [.. Names]; config.SelectedBook = Names[0]; config.ReviewTarget = Review;
        if (Profile.Mode < 2 && Names.Count > 1) config.EqualMix = Profile.Mode == 1;
        SourceChoice.Remember(config);
    }
}
