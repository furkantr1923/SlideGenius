using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SlideGenius.Ai;

public sealed record AiProvider(string Id, string Name, string Endpoint, string DefaultModel, bool NeedsKey, string KeyUrl, string LimitsUrl, string Terms);
public sealed class AiException(string m) : Exception(m);

/// <summary>İsteğe bağlı yapay zekâ servisleri. Hiçbiri zorunlu değildir; anahtar kullanıcınındır.</summary>
public static class AiProviders
{
    public static readonly AiProvider[] All =
    [
        new("gemini", "Google Gemini", "https://generativelanguage.googleapis.com/v1beta/openai", "gemini-flash-latest", true, "https://aistudio.google.com/apikey", "https://ai.google.dev/gemini-api/docs/rate-limits", "Ücretsiz katmanı var. Google, ücretsiz katmanda gönderilen içeriği ürünlerini geliştirmek için kullanabilir; gizli belge gönderme. Dakikalık ve günlük istek sınırı modele göre değişir."),
        new("groq", "Groq", "https://api.groq.com/openai/v1", "openai/gpt-oss-120b", true, "https://console.groq.com/keys", "https://console.groq.com/docs/rate-limits", "Ücretsiz plan kredi kartı istemez. Günlük istek ve jeton sınırı modele göre değişir ve zaman zaman düşürülür; güncel değer hesabının sınırlar sayfasındadır."),
        new("openrouter", "OpenRouter (ücretsiz modeller)", "https://openrouter.ai/api/v1", "openrouter/free", true, "https://openrouter.ai/keys", "https://openrouter.ai/docs/api/reference/limits", "Adı :free ile biten modeller ücretsizdir. Kredi satın almamış hesapta günde yaklaşık 50, dakikada 20 istek sınırı bulunur. Veri koşulları seçilen modelin sağlayıcısına göre değişir."),
        new("ollama", "Ollama (bilgisayarında)", "http://localhost:11434/v1", "", false, "https://ollama.com/download", "https://ollama.com", "Tamamen yerel ve ücretsizdir, istek sınırı yoktur. Ollama ve bir model kurulu olmalı; metin bilgisayardan çıkmaz. Hız donanıma bağlıdır."),
        new("ozel", "Özel (OpenAI uyumlu)", "", "", true, "", "", "Kendi sunucunun veya başka bir servisin adresini gir. Ücret ve veri koşulları o servise aittir."),
    ];
    public static AiProvider? Find(string id) => All.FirstOrDefault(p => p.Id == id);
}

/// <summary>OpenAI uyumlu sohbet istemcisi.</summary>
public sealed class AiClient(HttpClient http, AiProvider p, string? key, string? model, string? endpoint = null)
{
    string Url => (string.IsNullOrWhiteSpace(endpoint) ? p.Endpoint : endpoint).TrimEnd('/');
    HttpRequestMessage Req(HttpMethod m, string path) { if (!Uri.TryCreate(Url + path, UriKind.Absolute, out var u) || (u.Scheme != "https" && !u.IsLoopback)) throw new AiException("Servis adresi geçersiz. https ile başlamalı (yerel adres hariç)."); var r = new HttpRequestMessage(m, u); if (!string.IsNullOrWhiteSpace(key)) r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key); return r; }
    async Task<JsonNode> Send(HttpRequestMessage r, CancellationToken ct)
    {
        try
        {
            using var res = await http.SendAsync(r, ct); var body = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode) throw new AiException(res.StatusCode switch { HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "API anahtarı kabul edilmedi. Ayarlardan anahtarı kontrol et.", HttpStatusCode.TooManyRequests => "Ücretsiz kullanım sınırına ulaşıldı. Biraz bekleyip yeniden dene ya da başka servis seç.", HttpStatusCode.NotFound => "Model bulunamadı. Ayarlardan model listesini yenileyip başka model seç.", HttpStatusCode.BadRequest when body.Contains("API key", StringComparison.OrdinalIgnoreCase) => "API anahtarı kabul edilmedi. Ayarlardan anahtarı kontrol et.", _ => $"Servis hata verdi ({(int)res.StatusCode}). Daha sonra yeniden dene." });
            return JsonNode.Parse(body) ?? throw new AiException("Servisten boş yanıt geldi.");
        }
        catch (HttpRequestException) { throw new AiException(p.Id == "ollama" ? "Ollama'ya bağlanılamadı. Programın açık olduğundan emin ol." : "Servise bağlanılamadı. İnternet bağlantını kontrol et."); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new AiException("Servis zamanında yanıt vermedi."); }
        catch (JsonException) { throw new AiException("Servisin yanıtı anlaşılamadı."); }
    }
    public async Task<string> ChatAsync(string system, string user, bool json, CancellationToken ct)
    {
        var m = string.IsNullOrWhiteSpace(model) ? p.DefaultModel : model; if (string.IsNullOrWhiteSpace(m)) throw new AiException("Önce Yapay zekâ ayarlarından bir model seç."); var b = new JsonObject { ["model"] = m, ["temperature"] = .6, ["messages"] = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = system }, new JsonObject { ["role"] = "user", ["content"] = user }) }; if (json) b["response_format"] = new JsonObject { ["type"] = "json_object" }; var r = Req(HttpMethod.Post, "/chat/completions"); r.Content = JsonContent.Create(b); var n = await Send(r, ct); var t = (string?)n["choices"]?[0]?["message"]?["content"]; return string.IsNullOrWhiteSpace(t) ? throw new AiException("Servis boş yanıt verdi. Yeniden dene.") : t.Trim();
    }
    public async Task<List<string>> ModelsAsync(CancellationToken ct) { var n = await Send(Req(HttpMethod.Get, "/models"), ct); var l = (n["data"] as JsonArray)?.Select(x => ((string?)x?["id"] ?? "").Replace("models/", "")).Where(x => x.Length > 0 && !x.Contains("embed") && !x.Contains("tts") && !x.Contains("whisper") && !x.Contains("image")).Order().ToList() ?? []; return p.Id == "openrouter" ? l.Where(x => x.EndsWith(":free") || x == "openrouter/free").ToList() : l; }
}
