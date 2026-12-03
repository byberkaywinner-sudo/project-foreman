using System.Globalization;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.App.Settings;

namespace ProjectForeman.App.Presentation
{
    public static class TaskPresenter
    {
        public static RunConditionsViewModel RunConditions()
        {
            return new RunConditionsViewModel
            {
                Endpoint = CoreInfo.ApiEndpoint,
                Model = CoreInfo.ModelName,
                Temperature = CoreInfo.Temperature.ToString("0.0", CultureInfo.InvariantCulture),
                Timeout = $"{CoreInfo.TimeoutSeconds} sn / model çağrısı",
                MaxAttempts = $"{CoreInfo.MaxAttempts} deneme",
                CoreLabel = CoreInfo.VersionLabel,
                CoreIsExpected = CoreInfo.IsExpectedVersion
            };
        }

        public static OutputFolderViewModel OutputFolder(string? path)
        {
            OutputDirectoryCheck c = OutputDirectoryPolicy.Check(path);
            return new OutputFolderViewModel
            {
                Path = c.Ok ? c.FullPath : (path ?? string.Empty),
                IsValid = c.Ok,
                Message = c.Ok ? "Üretilen dosyalar ve denetim raporu bu klasöre yazılır." : c.Reason
            };
        }

        /// <summary>Çalıştır düğmesinin etkin olup olmayacağı ve nedeni.</summary>
        public static (bool CanRun, string Reason) CanRun(string? task, OutputFolderViewModel folder, bool isRunning)
        {
            if (isRunning) return (false, "Bir görev çalışıyor. Tamamlanmasını bekleyin (iptal desteklenmez).");
            if (string.IsNullOrWhiteSpace(task)) return (false, "Görev metni girin.");
            if (task.Trim().Equals("exit", System.StringComparison.OrdinalIgnoreCase)) return (false, "'exit' görev olarak çalıştırılmaz.");
            if (!folder.IsValid) return (false, folder.Message);
            return (true, string.Empty);
        }
    }
}
