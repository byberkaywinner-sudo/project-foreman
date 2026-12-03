using System;
using System.Collections.Generic;
using ProjectForeman.App.Events;
using ProjectForeman.App.Orchestration;

namespace ProjectForeman.App.Presentation
{
    /// <summary>
    /// Arayüzün izlediği tek çalıştırma: gelen olaylar ve (bitince) çekirdeğin sonucu. Arayüz iş parçacığında
    /// güncellenir (Progress&lt;T&gt; olayları oraya taşır); yine de kilitle korunur.
    /// </summary>
    public sealed class RunSession
    {
        private readonly object _lock = new object();
        private readonly List<PipelineEvent> _events = new List<PipelineEvent>();

        public RunSession(string task, string outputDirectory)
        {
            Task = (task ?? string.Empty).Trim();
            OutputDirectory = outputDirectory ?? string.Empty;
            StartedUtc = DateTime.UtcNow;
        }

        public string Task { get; }
        public string OutputDirectory { get; }
        public DateTime StartedUtc { get; }
        public RunOutcome? Outcome { get; private set; }

        public bool IsFinished
        {
            get { lock (_lock) { return Outcome != null; } }
        }

        public void Add(PipelineEvent e)
        {
            if (e == null) return;
            lock (_lock) { _events.Add(e); }
        }

        public void Complete(RunOutcome outcome)
        {
            lock (_lock) { Outcome = outcome ?? throw new ArgumentNullException(nameof(outcome)); }
        }

        public List<PipelineEvent> EventsSnapshot()
        {
            lock (_lock) { return new List<PipelineEvent>(_events); }
        }
    }
}
