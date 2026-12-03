using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ProjectForeman.App.Settings
{
    public sealed class ProbeResult
    {
        public bool Reachable { get; set; }
        public List<string> ModelIds { get; } = new List<string>();
        public string Message { get; set; } = string.Empty;
        public TimeSpan Elapsed { get; set; }
    }

    /// <summary>
    /// Ayarlar ekranındaki "Bağlantıyı test et" için LM Studio'nun /v1/models uç noktasını sorgular.
    /// Kendi HttpClient'ını kullanır; çekirdekteki LocalAiClient'a ve ProjectMemory'ye dokunmaz, model çağrısı yapmaz.
    /// </summary>
    public static class LmStudioProbe
    {
        public static async Task<ProbeResult> CheckAsync(string modelsEndpoint, TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            var result = new ProbeResult();
            var started = DateTime.UtcNow;
            try
            {
                using (var http = new HttpClient { Timeout = timeout })
                using (HttpResponseMessage resp = await http.GetAsync(modelsEndpoint, cancellationToken).ConfigureAwait(false))
                {
                    string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        result.Message = $"Sunucu {(int)resp.StatusCode} döndürdü.";
                        return result;
                    }

                    result.Reachable = true;
                    using (JsonDocument doc = JsonDocument.Parse(body))
                    {
                        if (doc.RootElement.TryGetProperty("data", out JsonElement data) && data.ValueKind == JsonValueKind.Array)
                        {
                            foreach (JsonElement m in data.EnumerateArray())
                            {
                                if (m.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String)
                                {
                                    result.ModelIds.Add(id.GetString() ?? string.Empty);
                                }
                            }
                        }
                    }

                    result.Message = result.ModelIds.Count == 0
                        ? "Sunucuya ulaşıldı ama yüklü model bildirilmedi."
                        : "Sunucuya ulaşıldı.";
                    return result;
                }
            }
            catch (TaskCanceledException)
            {
                result.Message = "Zaman aşımı: LM Studio yanıt vermedi.";
                return result;
            }
            catch (HttpRequestException ex)
            {
                result.Message = "Bağlantı kurulamadı: " + ex.Message;
                return result;
            }
            catch (JsonException ex)
            {
                result.Reachable = true;
                result.Message = "Yanıt ayrıştırılamadı: " + ex.Message;
                return result;
            }
            finally
            {
                result.Elapsed = DateTime.UtcNow - started;
            }
        }
    }
}
