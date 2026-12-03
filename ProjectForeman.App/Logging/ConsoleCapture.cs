using System;
using System.IO;
using System.Text;

namespace ProjectForeman.App.Logging
{
    /// <summary>
    /// Çekirdeğin Console.Write çıktısını yakalar (ham günlük paneli ve console.log kaydı için).
    /// Yalnızca GÖSTERİM içindir: adım durumu bu metinden ayrıştırılmaz (durum StepObserver olaylarından gelir).
    /// İş parçacığına güvenlidir; arayüz <see cref="Drain"/> ile birikmiş metni toplu alır.
    /// </summary>
    public sealed class ConsoleCapture : TextWriter
    {
        private readonly object _lock = new object();
        private readonly StringBuilder _all = new StringBuilder();
        private readonly StringBuilder _pending = new StringBuilder();
        private readonly TextWriter? _tee;

        public ConsoleCapture(TextWriter? tee = null)
        {
            _tee = tee;
        }

        public override Encoding Encoding
        {
            get { return Encoding.UTF8; }
        }

        public override void Write(char value)
        {
            lock (_lock)
            {
                _all.Append(value);
                _pending.Append(value);
            }

            _tee?.Write(value);
        }

        public override void Write(string? value)
        {
            if (value == null) return;
            lock (_lock)
            {
                _all.Append(value);
                _pending.Append(value);
            }

            _tee?.Write(value);
        }

        public override void Write(char[] buffer, int index, int count)
        {
            Write(new string(buffer, index, count));
        }

        // Temel TextWriter.WriteLine metni ve satır sonunu iki ayrı yazımda gönderir; paralel yazımda satırlar
        // birbirine karışmasın diye tek parça yazılır.
        public override void WriteLine(string? value)
        {
            Write((value ?? string.Empty) + new string(CoreNewLine));
        }

        public override void WriteLine()
        {
            Write(new string(CoreNewLine));
        }

        /// <summary>Son Drain'den bu yana yazılan metni döndürür ve bekleyen tamponu boşaltır.</summary>
        public string Drain()
        {
            lock (_lock)
            {
                string s = _pending.ToString();
                _pending.Clear();
                return s;
            }
        }

        public string GetAllText()
        {
            lock (_lock)
            {
                return _all.ToString();
            }
        }

        public int Length
        {
            get { lock (_lock) { return _all.Length; } }
        }

        /// <summary>Tüm metni ve bekleyen tamponu siler (yeni çalıştırma başında).</summary>
        public void Reset()
        {
            lock (_lock)
            {
                _all.Clear();
                _pending.Clear();
            }
        }
    }
}
