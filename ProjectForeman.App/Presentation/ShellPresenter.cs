using System;
using System.Linq;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.App.Settings;

namespace ProjectForeman.App.Presentation
{
    /// <summary>Kabuk (kenar çubuğu alt bilgisi) için görünüm modelleri.</summary>
    public static class ShellPresenter
    {
        public static CoreVersionViewModel CoreVersion()
        {
            return new CoreVersionViewModel { Label = CoreInfo.VersionLabel, IsExpected = CoreInfo.IsExpectedVersion };
        }

        public static ConnectionViewModel Checking()
        {
            return new ConnectionViewModel { State = ConnectionState.Checking, Text = "LM Studio denetleniyor…" };
        }

        /// <summary>Bağlantı testi sonucunu metne çevirir. Model kimliği yalnızca sunucunun bildirdiği değerdir.</summary>
        public static ConnectionViewModel Connection(ProbeResult r)
        {
            if (r == null) return new ConnectionViewModel();
            if (!r.Reachable)
            {
                return new ConnectionViewModel { State = ConnectionState.Unreachable, Text = "LM Studio ulaşılamıyor", Detail = r.Message };
            }

            string model = r.ModelIds.FirstOrDefault() ?? string.Empty;
            string text = r.ModelIds.Count == 0 ? "LM Studio bağlı · model yok"
                : r.ModelIds.Count == 1 ? "LM Studio · " + model
                : $"LM Studio · {model} (+{r.ModelIds.Count - 1})";
            return new ConnectionViewModel
            {
                State = r.ModelIds.Count == 0 ? ConnectionState.Unreachable : ConnectionState.Connected,
                Text = text,
                Detail = r.Message + (r.ModelIds.Count > 0 ? " Modeller: " + string.Join(", ", r.ModelIds) : string.Empty)
            };
        }
    }
}
