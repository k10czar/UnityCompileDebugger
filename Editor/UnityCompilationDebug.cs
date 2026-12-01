using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityCompilationDebugger;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

// Based on https://gist.github.com/karljj1/9c6cce803096b5cd4511cf0819ff517b
/// <summary>
/// Times every script compilation and the domain reload after it, then logs one ⏱️ report: the total, how it split,
/// the slowest assemblies and reload steps (read afterwards from Unity's own records, so nothing is slowed down) and
/// how it compares with the recent average. The ⚙️ in the log opens Preferences → K10 → Compilation Report, where
/// the log can be turned off.
/// </summary>
[InitializeOnLoad]
public class UnityCompilationDebug
{
	const string SFXS_FOLDER = "SFXs/";
	const string compilationSuccessSfx = SFXS_FOLDER + "compileSuccess";
	const string compilationFailSfx = SFXS_FOLDER + "compileFail";

	internal const string PendingCompilationReportEditorPref = "PendingCompilationReportKey";
	internal const string CompilationReportEditorPref = "CompilationReportKey";
	internal const string HistoryEditorPref = "K10CompilationReport.History";
	internal const string LogEnabledPref = "AsmdefDebugLogKey";
	internal const string SfxEnabledPref = "AsmdefCompileSfxKey";
	internal const string LINK = "K10CompilationReport";

	private static readonly CompilationReport CompilationReport = new CompilationReport();
	private static readonly Dictionary<object, DateTime> StartTimes = new Dictionary<object, DateTime>();

	private static double compilationTotalTime;

	internal const string TOTAL_COLOR = "#FFA500";
	internal const string COMPILATION_COLOR = "#D0FF14";
	internal const string RELOAD_COLOR = "#87CEFA";
	internal const string NAME_COLOR = "#F0E68C";
	internal const string GRAY_COLOR = "#9A9A9A";
	internal const string GOOD_COLOR = "#7CDB7C";
	internal const string BAD_COLOR = "#FF7A6B";

	static UnityCompilationDebug()
	{
		CompilationPipeline.compilationStarted += CompilationPipelineOnCompilationStarted;
		CompilationPipeline.compilationFinished += CompilationPipelineOnCompilationFinished;
		AssemblyReloadEvents.beforeAssemblyReload += AssemblyReloadEventsOnBeforeAssemblyReload;
		AssemblyReloadEvents.afterAssemblyReload += AssemblyReloadEventsOnAfterAssemblyReload;
		EditorGUI.hyperLinkClicked += OnLinkClicked;
	}

	private static void CompilationPipelineOnCompilationStarted( object assembly )
	{
		StartTimes[assembly] = DateTime.UtcNow;
		if( CompilationReport.compilationStartedUtc == 0 ) CompilationReport.compilationStartedUtc = DateTime.UtcNow.ToBinary();
	}

	private static void CompilationPipelineOnCompilationFinished( object assembly )
	{
		if( !StartTimes.TryGetValue( assembly, out var started ) ) return;
		compilationTotalTime += ( DateTime.UtcNow - started ).TotalMilliseconds;
	}

	private static void AssemblyReloadEventsOnBeforeAssemblyReload()
	{
		CompilationReport.compilationTotalTime = compilationTotalTime / 1000f;
		CompilationReport.reloadEventTimes = DateTime.UtcNow.ToBinary();
		if( CompilationReport.compilationStartedUtc == 0 ) CompilationReport.compilationStartedUtc = DateTime.UtcNow.ToBinary();
		// the reload's own record is written to the editor log after this point
		try { CompilationReport.editorLogOffset = File.Exists( Application.consoleLogPath ) ? new FileInfo( Application.consoleLogPath ).Length : 0; }
		catch( Exception ) { CompilationReport.editorLogOffset = 0; }
		EditorPrefs.SetString( PendingCompilationReportEditorPref, JsonUtility.ToJson( CompilationReport ) );
	}

	private static void AssemblyReloadEventsOnAfterAssemblyReload()
	{
		var reportJson = EditorPrefs.GetString( PendingCompilationReportEditorPref );
		if( string.IsNullOrEmpty( reportJson ) ) return;
		EditorPrefs.DeleteKey( PendingCompilationReportEditorPref );

		var report = JsonUtility.FromJson<CompilationReport>( reportJson );
		report.assemblyReloadTotalTime = ( DateTime.UtcNow - DateTime.FromBinary( report.reloadEventTimes ) ).TotalSeconds;
		report.finishedUtc = DateTime.UtcNow.ToBinary();
		if( EditorPrefs.GetBool( SfxEnabledPref, false ) ) EditorAudioUtils.PlayClip( compilationSuccessSfx );

		// Unity writes the reload's profile to its log after the reload callbacks, and the log reaches the disk a moment
		// later: look for it every half second, for a few seconds, before logging the report
		var since = EditorApplication.timeSinceStartup;
		var attempts = 0;
		void Poll()
		{
			if( EditorApplication.timeSinceStartup - since < .5 ) return;
			since = EditorApplication.timeSinceStartup;
			CompilationReportSources.ReadReload( report );
			if( report.reloadSteps.Count == 0 && ++attempts < 10 ) return;
			EditorApplication.update -= Poll;
			Finish( report );
		}
		EditorApplication.update += Poll;
	}

	private static void Finish( CompilationReport report )
	{
		CompilationReportSources.ReadAssemblies( report, 10 );

		var history = History();
		var previous = history.entries.ToList();
		history.entries.Add( new CompilationHistoryEntry { finishedUtc = report.finishedUtc, compileSeconds = report.compilationTotalTime, reloadSeconds = report.assemblyReloadTotalTime, assemblies = report.assembliesCompiled } );
		while( history.entries.Count > CompilationHistory.MAX ) history.entries.RemoveAt( 0 );
		EditorPrefs.SetString( HistoryEditorPref, JsonUtility.ToJson( history ) );
		EditorPrefs.SetString( CompilationReportEditorPref, JsonUtility.ToJson( report ) );
		UnityCompilationDebugWindow.Refresh();

		if( UnityCompilationDebugSettings.Log ) Debug.Log( Format( report, previous ) );
	}

	internal static CompilationHistory History()
	{
		var json = EditorPrefs.GetString( HistoryEditorPref );
		return string.IsNullOrEmpty( json ) ? new CompilationHistory() : JsonUtility.FromJson<CompilationHistory>( json ) ?? new CompilationHistory();
	}

	static string Paint( string text, string color ) => $"<color={color}>{text}</color>";
	static string Seconds( double seconds, string color ) => Paint( $"{seconds:F1}s", color );

	private static string Format( CompilationReport report, List<CompilationHistoryEntry> previous )
	{
		var recent = previous.Skip( Math.Max( 0, previous.Count - 10 ) ).ToList();
		var trend = "";
		if( recent.Count >= 3 )
		{
			var average = recent.Average( e => e.TotalSeconds );
			var delta = report.TotalSeconds - average;
			trend = Math.Abs( delta ) < .3 ? Paint( $"≈ avg {average:F1}s", GRAY_COLOR )
				: delta > 0 ? Paint( $"▲ +{delta:F1}s vs avg {average:F1}s", BAD_COLOR ) : Paint( $"▼ {delta:F1}s vs avg {average:F1}s", GOOD_COLOR );
		}
		var assemblies = report.assembliesCompiled > 0 ? $" · 📦 {Paint( report.assembliesCompiled.ToString(), NAME_COLOR )} assemblies" : "";
		var text = $"⏱️ Compile + reload {Paint( $"<b>{report.TotalSeconds:F2}s</b>", TOTAL_COLOR )}  🛠 {Seconds( report.compilationTotalTime, COMPILATION_COLOR )} · 🔄 {Seconds( report.assemblyReloadTotalTime, RELOAD_COLOR )}{assemblies}  {trend}  <a href=\"{LINK}\">⚙️</a>";

		var slowest = UnityCompilationDebugSettings.Slowest;
		if( slowest > 0 && report.slowestAssemblies.Count > 0 )
			text += "\n🐢 " + string.Join( "  ·  ", report.slowestAssemblies.Take( slowest ).Select( s => $"{Paint( s.name, NAME_COLOR )} {Seconds( s.seconds, COMPILATION_COLOR )} {Paint( $"({s.detail})", GRAY_COLOR )}" ) );
		var steps = UnityCompilationDebugSettings.ReloadSteps;
		if( steps > 0 && report.reloadSteps.Count > 0 )
			text += "\n🔄 " + string.Join( "  ·  ", CompilationReportSources.SlowestReloadLeaves( report, steps ).Select( s => $"{Paint( CompilationReportSources.Friendly( s.name ), NAME_COLOR )} {Seconds( s.seconds, RELOAD_COLOR )}" ) );
		text += $"\n{Paint( "⚙️ Preferences → K10 → Compilation Report · 📊 K10 → Unity Compilation Debugger", GRAY_COLOR )}";
		return text;
	}

	private static void OnLinkClicked( EditorWindow window, HyperLinkClickedEventArgs args )
	{
		if( args.hyperLinkData != null && args.hyperLinkData.TryGetValue( "href", out var href ) && href == LINK ) UnityCompilationDebugSettings.Open();
	}
}
