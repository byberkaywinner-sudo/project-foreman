using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ProjectForeman;

namespace ForemanAppTests
{
    /// <summary>Sahte LM Studio yanıtı: HTTP durum kodu + içerik.</summary>
    internal sealed class ScriptedReply
    {
        public ScriptedReply(int status, string content)
        {
            Status = status;
            Content = content;
        }

        public int Status { get; }
        public string Content { get; }

        public static ScriptedReply Ok(string content) => new ScriptedReply(200, content);
        public static ScriptedReply ServerError() => new ScriptedReply(500, "sahte sunucu hatası");
    }

    /// <summary>
    /// Çekirdeğin LocalAiClient'ının KENDİ HttpClient'ına süreç içinde takılan sahte mesaj işleyicisi (yalnızca test).
    /// İstekler çekirdeğin gerçek kodundan geçer (istek gövdesi, durum kodu işleme, JSON ayrıştırma) ama ağa çıkmaz:
    /// LM Studio açık da olsa kapalı da olsa sonuç aynıdır ve gerçek modele hiçbir istek gitmez. Port kullanılmaz,
    /// bu yüzden test "atlanmaz". Takma işlemi başarısız olursa test BAŞARISIZ olur.
    ///
    /// Not: Çekirdek kodu değiştirilmez. Yansıma (reflection) ile yalnızca test sürecinde LocalAiClient._httpClient
    /// nesnesinin iç işleyicisi (HttpMessageInvoker._handler) değiştirilir ve test sonunda geri konur.
    /// </summary>
    internal sealed class FakeLmHandler : HttpMessageHandler
    {
        private readonly object _lock = new object();
        private Queue<ScriptedReply> _script = new Queue<ScriptedReply>();

        public List<string> RequestBodies { get; } = new List<string>();
        public List<string> RequestUris { get; } = new List<string>();
        public int UnscriptedRequests { get; private set; }

        public void Load(IEnumerable<ScriptedReply> replies)
        {
            lock (_lock)
            {
                _script = new Queue<ScriptedReply>(replies);
                RequestBodies.Clear();
                RequestUris.Clear();
                UnscriptedRequests = 0;
            }
        }

        public int Remaining
        {
            get { lock (_lock) { return _script.Count; } }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            ScriptedReply? reply = null;
            lock (_lock)
            {
                RequestBodies.Add(body);
                RequestUris.Add(request.Method + " " + request.RequestUri);
                if (_script.Count > 0) reply = _script.Dequeue();
                else UnscriptedRequests++;
            }

            reply ??= new ScriptedReply(500, "senaryo bitti");
            string json = reply.Status == 200
                ? JsonSerializer.Serialize(new { choices = new[] { new { message = new { role = "assistant", content = reply.Content } } } })
                : reply.Content;
            return new HttpResponseMessage((HttpStatusCode)reply.Status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
                RequestMessage = request
            };
        }

        // ------------------------------------------------------------------ takma / geri alma

        private static FieldInfo HandlerField()
        {
            return typeof(HttpMessageInvoker).GetField("_handler", BindingFlags.NonPublic | BindingFlags.Instance)
                   ?? throw new InvalidOperationException("HttpMessageInvoker._handler alanı bulunamadı (.NET sürümü farklı olabilir).");
        }

        private static HttpClient CoreClient()
        {
            FieldInfo f = typeof(LocalAiClient).GetField("_httpClient", BindingFlags.NonPublic | BindingFlags.Static)
                          ?? throw new InvalidOperationException("LocalAiClient._httpClient alanı bulunamadı (çekirdek değişmiş olabilir).");
            return (HttpClient)(f.GetValue(null) ?? throw new InvalidOperationException("LocalAiClient._httpClient null."));
        }

        /// <summary>Sahte işleyiciyi takar; dönen nesne Dispose edilince özgün işleyici geri konur.</summary>
        public static IDisposable Install(FakeLmHandler fake)
        {
            HttpClient client = CoreClient();
            FieldInfo h = HandlerField();
            object original = h.GetValue(client) ?? throw new InvalidOperationException("Özgün işleyici null.");
            h.SetValue(client, fake);
            if (!ReferenceEquals(h.GetValue(client), fake)) throw new InvalidOperationException("Sahte işleyici takılamadı.");
            return new Restore(client, h, original);
        }

        private sealed class Restore : IDisposable
        {
            private readonly HttpClient _client;
            private readonly FieldInfo _field;
            private readonly object _original;

            public Restore(HttpClient client, FieldInfo field, object original)
            {
                _client = client;
                _field = field;
                _original = original;
            }

            public void Dispose()
            {
                _field.SetValue(_client, _original);
            }
        }
    }
}
