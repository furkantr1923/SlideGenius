using SlideGenius.Core.Model;

namespace SlideGenius.Core.History;

public sealed record DocumentChange(string Label, IReadOnlySet<string> SlideIds, bool Structure, bool Meta);

/// <summary>
/// Çok seviyeli geri al/yinele. Yalnız değişen slaytların önceki ve sonraki hâli saklanır; medya dosyaları kopyalanmaz.
/// </summary>
public sealed class DocumentHistory(Presentation doc, int limit = 200)
{
    sealed class Entry
    {
        public string Label = ""; public string? Key; public DateTime Time;
        public List<string> OrderBefore = [], OrderAfter = [];
        public Dictionary<string, (string? Before, string? After)> Slides = [];
        public string MetaBefore = "", MetaAfter = "";
        public long Cost => Slides.Values.Sum(v => (v.Before?.Length ?? 0) + (v.After?.Length ?? 0)) * 2L;
    }
    sealed class Meta
    {
        public string Title { get; set; } = ""; public string Author { get; set; } = ""; public double Width { get; set; } public double Height { get; set; }
        public Theme Theme { get; set; } = new(); public PresentationSettings Settings { get; set; } = new(); public List<MediaAsset> Media { get; set; } = [];
    }
    const long MaxCost = 160L << 20;
    readonly List<Entry> _undo = [], _redo = [];
    Scope? _open;
    public Presentation Doc { get; } = doc;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string? UndoLabel => _undo.LastOrDefault()?.Label;
    public string? RedoLabel => _redo.LastOrDefault()?.Label;
    public IEnumerable<string> UndoLabels => _undo.AsEnumerable().Reverse().Select(e => e.Label);
    /// <summary>Her değişiklikte artar; kaydedildi mi denetimi için.</summary>
    public long Revision { get; private set; }
    public event Action<DocumentChange>? Changed;

    string MetaJson() => Json.To(new Meta { Title = Doc.Title, Author = Doc.Author, Width = Doc.Width, Height = Doc.Height, Theme = Doc.Theme, Settings = Doc.Settings, Media = Doc.Media });
    void ApplyMeta(string j)
    {
        var m = Json.From<Meta>(j);
        Doc.Title = m.Title; Doc.Author = m.Author; Doc.Width = m.Width; Doc.Height = m.Height; Doc.Theme = m.Theme; Doc.Settings = m.Settings; Doc.Media = m.Media;
    }

    /// <summary>Değişikliği uygular ve kaydeder. slideIds boş bırakılırsa bütün slaytlar izlenir.</summary>
    public bool Edit(string label, Action change, IEnumerable<string>? slideIds = null, string? coalesce = null)
    {
        if (_open != null) { change(); return true; }
        using var s = Begin(label, slideIds, coalesce);
        try { change(); } catch { s.Cancel(); throw; }
        return s.Commit();
    }
    public Scope Begin(string label, IEnumerable<string>? slideIds = null, string? coalesce = null)
    {
        _open?.Commit();
        return _open = new Scope(this, label, slideIds, coalesce);
    }

    public sealed class Scope : IDisposable
    {
        readonly DocumentHistory _h; readonly string _label; readonly string? _key;
        readonly Dictionary<string, string> _before = []; readonly List<string> _order; readonly Dictionary<string, Slide> _refs; readonly string _meta; bool _done;
        internal Scope(DocumentHistory h, string label, IEnumerable<string>? ids, string? key)
        {
            _h = h; _label = label; _key = key; _order = h.Doc.Slides.Select(s => s.Id).ToList(); _refs = h.Doc.Slides.ToDictionary(s => s.Id); _meta = h.MetaJson();
            foreach (var id in ids?.Distinct() ?? _order) if (_refs.TryGetValue(id, out var s)) _before[id] = Json.To(s);
        }
        public bool Commit()
        {
            if (_done) return false; _done = true; if (_h._open == this) _h._open = null;
            var e = new Entry { Label = _label, Key = _key, Time = DateTime.UtcNow, OrderBefore = _order, OrderAfter = _h.Doc.Slides.Select(s => s.Id).ToList(), MetaBefore = _meta, MetaAfter = _h.MetaJson() };
            var now = _h.Doc.Slides.ToDictionary(s => s.Id);
            foreach (var (id, b) in _before) { var a = now.TryGetValue(id, out var s) ? Json.To(s) : null; if (a != b) e.Slides[id] = (b, a); }
            foreach (var id in _order) if (!now.ContainsKey(id) && !_before.ContainsKey(id)) e.Slides[id] = (Json.To(_refs[id]), null);
            foreach (var id in e.OrderAfter) if (!_refs.ContainsKey(id)) e.Slides[id] = (null, Json.To(now[id]));
            bool structure = !e.OrderBefore.SequenceEqual(e.OrderAfter), meta = e.MetaBefore != e.MetaAfter;
            if (e.Slides.Count == 0 && !structure && !meta) return false;
            _h.Push(e);
            _h.Changed?.Invoke(new(_label, e.Slides.Keys.ToHashSet(), structure, meta));
            return true;
        }
        /// <summary>Kapsam içindeki değişiklikleri geri sarar.</summary>
        public void Cancel()
        {
            if (_done) return; _done = true; if (_h._open == this) _h._open = null;
            _h.ApplyMeta(_meta);
            _h.Doc.Slides.Clear();
            foreach (var id in _order) _h.Doc.Slides.Add(_before.TryGetValue(id, out var j) ? Json.From<Slide>(j) : _refs[id]);
            _h.Changed?.Invoke(new(_label, _before.Keys.ToHashSet(), true, true));
        }
        public void Dispose() => Commit();
    }

    void Push(Entry e)
    {
        Revision++; _redo.Clear();
        if (e.Key != null && _undo.LastOrDefault() is { } l && l.Key == e.Key && (e.Time - l.Time).TotalSeconds < 1.5 && l.OrderAfter.SequenceEqual(e.OrderAfter))
        {
            foreach (var (id, v) in e.Slides) l.Slides[id] = (l.Slides.TryGetValue(id, out var o) ? o.Before : v.Before, v.After);
            l.MetaAfter = e.MetaAfter; l.Time = e.Time; return;
        }
        _undo.Add(e);
        while (_undo.Count > limit || (_undo.Count > 20 && _undo.Sum(x => x.Cost) > MaxCost)) _undo.RemoveAt(0);
    }
    void Apply(Entry e, bool undo)
    {
        var cur = Doc.Slides.ToDictionary(s => s.Id);
        foreach (var (id, v) in e.Slides) { var j = undo ? v.Before : v.After; if (j == null) cur.Remove(id); else cur[id] = Json.From<Slide>(j); }
        ApplyMeta(undo ? e.MetaBefore : e.MetaAfter);
        var order = undo ? e.OrderBefore : e.OrderAfter;
        Doc.Slides.Clear(); Doc.Slides.AddRange(order.Where(cur.ContainsKey).Select(id => cur[id]));
        Revision++;
        Changed?.Invoke(new(e.Label, e.Slides.Keys.ToHashSet(), !e.OrderBefore.SequenceEqual(e.OrderAfter), e.MetaBefore != e.MetaAfter));
    }
    public bool Undo()
    {
        _open?.Commit(); if (_undo.Count == 0) return false;
        var e = _undo[^1]; _undo.RemoveAt(_undo.Count - 1); _redo.Add(e); e.Key = null; Apply(e, true); return true;
    }
    public bool Redo()
    {
        if (_redo.Count == 0) return false;
        var e = _redo[^1]; _redo.RemoveAt(_redo.Count - 1); _undo.Add(e); Apply(e, false); return true;
    }
}
