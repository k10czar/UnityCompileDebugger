using System;
using System.Collections.Generic;

namespace UnityCompilationDebugger
{
    /// <summary>One timed piece of a compilation or a domain reload.</summary>
    [Serializable]
    internal class TimedStep
    {
        public string name;
        public double seconds;
        public string detail;
        public int depth;
    }

    [Serializable]
    internal class CompilationReport
    {
        public double compilationTotalTime;
        public long reloadEventTimes;
        public bool assemblyEvaluated;
        public double assemblyReloadTotalTime;

        // when the compilation started (UTC binary), and where the editor log was when the reload began
        public long compilationStartedUtc;
        public long editorLogOffset;
        public long finishedUtc;

        // from Unity's own records, read after the reload (nothing extra is measured)
        public int assembliesCompiled;
        public List<TimedStep> slowestAssemblies = new List<TimedStep>();
        public double unityReloadSeconds;
        public List<TimedStep> reloadSteps = new List<TimedStep>();

        public double TotalSeconds => compilationTotalTime + assemblyReloadTotalTime;
    }

    [Serializable]
    internal class CompilationHistoryEntry
    {
        public long finishedUtc;
        public double compileSeconds;
        public double reloadSeconds;
        public int assemblies;

        public double TotalSeconds => compileSeconds + reloadSeconds;
    }

    [Serializable]
    internal class CompilationHistory
    {
        public const int MAX = 30;
        public List<CompilationHistoryEntry> entries = new List<CompilationHistoryEntry>();
    }
}
