using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace UnityCompilationDebugger
{
    /// <summary>
    /// K10 → Unity Compilation Debugger: the last compilation's report (compile and reload times, the slowest
    /// assemblies, every reload step) and the recent history with its average.
    /// </summary>
    public class UnityCompilationDebugWindow : EditorWindow
    {
        static CompilationReport report;
        static bool dirty = true;
        Vector2 scroll;
        GUIStyle rich, hint, big, section;

        [MenuItem( "K10/Unity Compilation Debugger" )]
        internal static void Init()
        {
            var window = GetWindow<UnityCompilationDebugWindow>( false, "⏱️ Compilation" );
            window.minSize = new Vector2( 380, 300 );
            window.Show();
        }

        internal static void Refresh()
        {
            dirty = true;
            foreach( var window in Resources.FindObjectsOfTypeAll<UnityCompilationDebugWindow>() ) window.Repaint();
        }

        static string Paint( string text, string color ) => $"<color={color}>{text}</color>";

        void Styles()
        {
            if( rich != null ) return;
            rich = new GUIStyle( EditorStyles.label ) { richText = true };
            hint = new GUIStyle( EditorStyles.miniLabel ) { richText = true, wordWrap = true, normal = { textColor = new Color( .6f, .6f, .6f ) } };
            big = new GUIStyle( EditorStyles.boldLabel ) { richText = true, fontSize = 18 };
            section = new GUIStyle( EditorStyles.boldLabel ) { richText = true, fontSize = 12 };
        }

        void OnGUI()
        {
            Styles();
            if( dirty )
            {
                var json = EditorPrefs.GetString( UnityCompilationDebug.CompilationReportEditorPref );
                report = string.IsNullOrEmpty( json ) ? null : JsonUtility.FromJson<CompilationReport>( json );
                dirty = false;
            }

            using( new EditorGUILayout.HorizontalScope() )
            {
                GUILayout.FlexibleSpace();
                if( GUILayout.Button( "⚙️ Preferences", EditorStyles.miniButton, GUILayout.Width( 100 ) ) ) UnityCompilationDebugSettings.Open();
            }
            if( report == null )
            {
                EditorGUILayout.HelpBox( "No compilation report yet. Change a script to trigger a compilation.", MessageType.Info );
                return;
            }

            scroll = EditorGUILayout.BeginScrollView( scroll );
            var finished = report.finishedUtc != 0 ? DateTime.FromBinary( report.finishedUtc ).ToLocalTime().ToString( "HH:mm:ss" ) : "?";
            GUILayout.Label( $"⏱️ {Paint( $"{report.TotalSeconds:F2}s", UnityCompilationDebug.TOTAL_COLOR )}", big );
            GUILayout.Label( $"🛠 compile {Paint( $"{report.compilationTotalTime:F2}s", UnityCompilationDebug.COMPILATION_COLOR )}   🔄 reload {Paint( $"{report.assemblyReloadTotalTime:F2}s", UnityCompilationDebug.RELOAD_COLOR )}   📦 {report.assembliesCompiled} assemblies   🕒 {finished}", rich );
            Bar( report.compilationTotalTime, report.assemblyReloadTotalTime );

            if( report.slowestAssemblies.Count > 0 )
            {
                EditorGUILayout.Space( 8 );
                GUILayout.Label( "🐢 Slowest assemblies", section );
                var max = report.slowestAssemblies.Max( s => s.seconds );
                foreach( var step in report.slowestAssemblies ) Row( step.name, step.seconds, max, step.detail, UnityCompilationDebug.COMPILATION_COLOR );
                GUILayout.Label( "C# compile + IL post-processing, from Library/Bee's trace. Assemblies build in parallel, so these add up to more than the compile time.", hint );
            }

            if( report.reloadSteps.Count > 0 )
            {
                EditorGUILayout.Space( 8 );
                GUILayout.Label( $"🔄 Domain reload {Paint( $"(Unity: {report.unityReloadSeconds:F2}s)", "#9A9A9A" )}", section );
                var max = report.reloadSteps.Max( s => s.seconds );
                foreach( var step in report.reloadSteps.Where( s => s.seconds >= .01 ) )
                    Row( new string( ' ', ( step.depth - 1 ) * 4 ) + CompilationReportSources.Friendly( step.name ), step.seconds, max, null, UnityCompilationDebug.RELOAD_COLOR );
                GUILayout.Label( "From the editor log's Domain Reload Profiling. [InitializeOnLoad] is editor code running at every reload.", hint );
            }

            var history = UnityCompilationDebug.History().entries;
            if( history.Count > 1 )
            {
                EditorGUILayout.Space( 8 );
                var average = history.Average( e => e.TotalSeconds );
                GUILayout.Label( $"📈 Last {history.Count} compilations  {Paint( $"avg {average:F1}s · best {history.Min( e => e.TotalSeconds ):F1}s · worst {history.Max( e => e.TotalSeconds ):F1}s", "#9A9A9A" )}", section );
                var maxTotal = history.Max( e => e.TotalSeconds );
                foreach( var entry in Enumerable.Reverse( history ).Take( 12 ) )
                {
                    var when = DateTime.FromBinary( entry.finishedUtc ).ToLocalTime().ToString( "dd/MM HH:mm" );
                    Row( when, entry.TotalSeconds, maxTotal, $"🛠 {entry.compileSeconds:F1}s + 🔄 {entry.reloadSeconds:F1}s", UnityCompilationDebug.TOTAL_COLOR );
                }
            }
            EditorGUILayout.EndScrollView();
        }

        // compile and reload as one split bar
        void Bar( double compile, double reload )
        {
            var rect = GUILayoutUtility.GetRect( 10, 10, GUILayout.ExpandWidth( true ) );
            var total = Math.Max( .001, compile + reload );
            var split = rect.width * (float)( compile / total );
            EditorGUI.DrawRect( new Rect( rect.x, rect.y, split, rect.height ), Hex( UnityCompilationDebug.COMPILATION_COLOR ) * new Color( 1, 1, 1, .8f ) );
            EditorGUI.DrawRect( new Rect( rect.x + split, rect.y, rect.width - split, rect.height ), Hex( UnityCompilationDebug.RELOAD_COLOR ) * new Color( 1, 1, 1, .8f ) );
        }

        // a name, its time, a bar against the longest and a gray detail
        void Row( string name, double seconds, double max, string detail, string color )
        {
            using( new EditorGUILayout.HorizontalScope() )
            {
                GUILayout.Label( name, rich, GUILayout.Width( 210 ) );
                GUILayout.Label( Paint( $"{seconds:F2}s", color ), rich, GUILayout.Width( 52 ) );
                var rect = GUILayoutUtility.GetRect( 10, 8, GUILayout.ExpandWidth( true ) );
                rect.y += 5;
                EditorGUI.DrawRect( new Rect( rect.x, rect.y, rect.width * (float)( seconds / Math.Max( .001, max ) ), rect.height ), Hex( color ) * new Color( 1, 1, 1, .7f ) );
            }
            if( !string.IsNullOrEmpty( detail ) )
                using( new EditorGUILayout.HorizontalScope() )
                {
                    GUILayout.Space( 12 );
                    GUILayout.Label( detail, hint );
                }
        }

        static Color Hex( string hex ) => ColorUtility.TryParseHtmlString( hex, out var color ) ? color : Color.gray;
    }
}
