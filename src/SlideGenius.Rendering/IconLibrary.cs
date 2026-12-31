using System.Collections.Concurrent;
using System.Text.Json;
using SkiaSharp;

namespace SlideGenius.Rendering;

/// <summary>Lucide (ISC lisanslı) ikon kitaplığı; Türkçe aramayı destekler.</summary>
public static class IconLibrary
{
    sealed class Raw { public string D { get; set; } = ""; public string[] T { get; set; } = []; public string? A { get; set; } }
    static readonly Lazy<Dictionary<string, Raw>> Data = new(() =>
    {
        using var s = typeof(IconLibrary).Assembly.GetManifestResourceStream("lucide.json")!;
        var all = JsonSerializer.Deserialize<Dictionary<string, Raw>>(s, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        foreach (var (k, v) in all.Where(x => x.Value.A != null).ToList()) { Aliases[k] = v.A!; all.Remove(k); } return all;
    });
    static readonly ConcurrentDictionary<string, SKPath> Paths = new(); static readonly Dictionary<string, string> Aliases = [];
    public static IEnumerable<string> Names => Data.Value.Keys;
    public static bool Exists(string n) => Data.Value.ContainsKey(n) || Aliases.ContainsKey(n);
    public static string PathData(string name) => Data.Value.TryGetValue(name, out var r) || (Aliases.TryGetValue(name, out var al) && Data.Value.TryGetValue(al, out r)) ? r.D : Data.Value["star"].D;
    public static SKPath GetPath(string name) => Paths.GetOrAdd(name, n => SKPath.ParseSvgPathData(PathData(n)) ?? new SKPath());

    public static readonly (string Name, string[] Words)[] Categories =
    [
        ("İş", ["business", "work", "office", "meeting", "briefcase", "presentation"]), ("Finans", ["money", "finance", "currency", "payment", "bank", "economy"]), ("Grafik", ["chart", "graph", "statistics", "analytics"]),
        ("İnsanlar", ["person", "people", "user", "users", "account", "face"]), ("Teknoloji", ["computer", "device", "technology", "code", "server", "electronics"]), ("İletişim", ["message", "mail", "phone", "chat", "email"]),
        ("Eğitim", ["education", "school", "book", "learning", "science", "university"]), ("Sağlık", ["health", "medical", "hospital", "heart", "medicine"]), ("Doğa", ["nature", "plant", "tree", "weather", "animal", "leaf"]),
        ("Ulaşım", ["transport", "travel", "car", "vehicle", "plane", "ship"]), ("Harita", ["map", "location", "navigation", "gps", "place"]), ("Alışveriş", ["shopping", "shop", "store", "cart", "ecommerce"]),
        ("Oklar", ["arrow", "direction", "chevron"]), ("Yiyecek", ["food", "drink", "restaurant", "kitchen", "fruit"]), ("Güvenlik", ["security", "lock", "shield", "protection", "privacy"])
    ];
    // Türkçe arama sözlüğü
    static readonly Dictionary<string, string> Tr = """
        araba:car|araç:car vehicle|otomobil:car|kamyon:truck|uçak:plane|gemi:ship|tren:train|bisiklet:bike|roket:rocket|yol:road route|harita:map|konum:map-pin location|pusula:compass|ev:house home|bina:building|ofis:building office|fabrika:factory|okul:school|üniversite:university graduation|mezuniyet:graduation|kitap:book|kalem:pen pencil|defter:notebook|öğrenci:student graduation|öğretmen:teacher presentation|bilim:science flask|deney:flask|atom:atom|para:money coins banknote|dolar:dollar|euro:euro|banka:bank landmark|cüzdan:wallet|kart:card|kumbara:piggy|yatırım:trending-up investment|grafik:chart|istatistik:chart statistics|pasta:pie cake|artış:trending-up increase|azalış:trending-down decrease|hedef:target goal|ödül:award trophy|kupa:trophy|madalya:medal|yıldız:star|kalp:heart|sağlık:health heart-pulse|hastane:hospital|doktor:stethoscope|ilaç:pill|insan:person user|kişi:user person|kullanıcı:user|takım:users team|ekip:users team|grup:users group|el sıkışma:handshake|anlaşma:handshake|toplantı:meeting presentation|çanta:briefcase bag|iş:briefcase work|takvim:calendar|saat:clock time|zaman:clock timer hourglass|telefon:phone smartphone|bilgisayar:computer monitor laptop|dizüstü:laptop|sunucu:server|veritabanı:database|bulut:cloud|kod:code|yazılım:code software|robot:bot|yapay zeka:brain bot sparkles|beyin:brain|işlemci:cpu|internet:globe wifi|dünya:globe earth|ağ:network|güvenlik:shield security|kilit:lock|anahtar:key|kalkan:shield|posta:mail|mesaj:message|sohbet:message chat|bildirim:bell|zil:bell|kamera:camera|fotoğraf:image camera|video:video film|film:film clapperboard|müzik:music|ses:volume mic|mikrofon:mic|kulaklık:headphones|oyun:gamepad|ağaç:tree|yaprak:leaf|çiçek:flower|doğa:leaf mountain tree|dağ:mountain|deniz:waves|su:droplet|ateş:flame|güneş:sun|ay:moon|yağmur:rain|kar:snowflake|rüzgar:wind|şimşek:zap|enerji:zap battery|pil:battery|fikir:lightbulb idea|ampul:lightbulb|ayar:settings|dişli:cog settings|araçlar:wrench tool|tamir:wrench hammer|çekiç:hammer|arama:search|büyüteç:search zoom|onay:check|tik:check|çarpı:x cancel|uyarı:alert warning|soru:help question|bilgi:info|ekle:plus|sil:trash|çöp:trash|düzenle:edit pencil|kaydet:save|indir:download|yükle:upload|paylaş:share|bağlantı:link|dosya:file|klasör:folder|belge:file document|yazıcı:printer|sepet:shopping-cart|alışveriş:shopping|mağaza:store|hediye:gift|kargo:package truck|paket:package|yemek:food utensils|kahve:coffee|çay:cup coffee|meyve:apple fruit|ekmek:bread wheat|pizza:pizza|kedi:cat|köpek:dog|kuş:bird|balık:fish|göz:eye|el:hand|beğen:thumbs-up|bayrak:flag|ok:arrow|sağ:right|sol:left|yukarı:up|aşağı:down|döngü:refresh repeat|yenile:refresh|katman:layers|yapboz:puzzle|elmas:gem diamond|taç:crown|bomba:bomb|çapa:anchor|şemsiye:umbrella|adalet:scale gavel|hukuk:scale gavel|terazi:scale|devlet:landmark|spor:dumbbell trophy|futbol:goal volleyball|pazarlama:megaphone|duyuru:megaphone|reklam:megaphone|gazete:newspaper|kare:square|daire:circle|üçgen:triangle|menü:menu|liste:list|tablo:table|filtre:filter funnel|sıralama:sort arrow-up-down|çocuk:baby|aile:users baby|tarım:tractor wheat|inşaat:construction hard-hat|petrol:fuel|geri dönüşüm:recycle|çevre:leaf recycle|uydu:satellite|uzay:rocket orbit|deprem:activity|kampüs:university school|diploma:scroll graduation|portföy:briefcase folder|tasarım:palette pen-tool|boya:palette paintbrush|fırça:brush
        """.Split('|', StringSplitOptions.TrimEntries).Select(x => x.Split(':')).Where(x => x.Length == 2).GroupBy(x => x[0]).ToDictionary(g => g.Key, g => g.First()[1]);
    static readonly System.Globalization.CultureInfo TrC = new("tr-TR");

    public static List<string> Search(string? q, int max = 400)
    {
        var d = Data.Value; q = (q ?? "").Trim().ToLower(TrC);
        if (q.Length == 0) return d.Keys.Take(max).ToList();
        var terms = new List<string> { q.Replace(' ', '-'), q.ToLowerInvariant() };
        foreach (var (k, v) in Tr) if (k.StartsWith(q) || q.StartsWith(k) && k.Length > 2) terms.AddRange(v.Split(' '));
        terms = terms.Distinct().ToList();
        return Rank(terms).Take(max).ToList();
    }
    public static List<string> ByCategory(string[] words, int max = 400) => Rank(words).Take(max).ToList();
    static IEnumerable<string> Rank(IReadOnlyList<string> terms) => Data.Value.Select(kv =>
    {
        int s = 0; foreach (var t in terms)
        {
            if (kv.Key == t) s = Math.Max(s, 100); else if (kv.Key.StartsWith(t + "-")) s = Math.Max(s, 80); else if (kv.Key.Split('-').Contains(t)) s = Math.Max(s, 60);
            else if (kv.Value.T.Contains(t)) s = Math.Max(s, 40); else if (t.Length > 2 && kv.Key.Contains(t)) s = Math.Max(s, 20);
        }
        return (kv.Key, s);
    }).Where(x => x.s > 0).OrderByDescending(x => x.s).ThenBy(x => x.Key.Length).Select(x => x.Key);
}
