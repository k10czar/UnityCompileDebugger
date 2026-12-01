using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace UnityCompilationDebugger
{
    /// <summary>
    /// Preferences → K10 → Compilation Report: whether the report is logged after each reload, and what it holds.
    /// The console log links here (⚙️). Per user (EditorPrefs), so each person chooses for themselves.
    /// </summary>
    internal static class UnityCompilationDebugSettings
    {
        public const string PATH = "Preferences/K10/Compilation Report";
        const string SLOWEST_PREF = "K10CompilationReport.Slowest";
        const string RELOAD_PREF = "K10CompilationReport.ReloadSteps";

        public static bool Log
        {
            get => EditorPrefs.GetBool( UnityCompilationDebug.LogEnabledPref, true );
            set => EditorPrefs.SetBool( UnityCompilationDebug.LogEnabledPref, value );
        }

        /// <summary>How many of the slowest assemblies the log names (0: none).</summary>
        public static int Slowest
        {
            get => EditorPrefs.GetInt( SLOWEST_PREF, 3 );
            set => EditorPrefs.SetInt( SLOWEST_PREF, Mathf.Clamp( value, 0, 10 ) );
        }

        /// <summary>How many of the slowest reload steps the log names (0: none).</summary>
        public static int ReloadSteps
        {
            get => EditorPrefs.GetInt( RELOAD_PREF, 3 );
            set => EditorPrefs.SetInt( RELOAD_PREF, Mathf.Clamp( value, 0, 10 ) );
        }

        public static bool Sfx
        {
            get => EditorPrefs.GetBool( UnityCompilationDebug.SfxEnabledPref, false );
            set => EditorPrefs.SetBool( UnityCompilationDebug.SfxEnabledPref, value );
        }

        public static void Open() => SettingsService.OpenUserPreferences( PATH );

        [SettingsProvider]
        static SettingsProvider Provider() => new SettingsProvider( PATH, SettingsScope.User )
        {
            label = "Compilation Report",
            keywords = new HashSet<string> { "compile", "compilation", "reload", "domain", "time", "K10" },
            guiHandler = _ =>
            {
                EditorGUIUtility.labelWidth = 230;
                EditorGUILayout.HelpBox( "After every script compilation, a ⏱️ line in the Console tells how long it took: compiling, then reloading the domain, with the slowest assemblies and reload steps read from Unity's own records.", MessageType.None );
                Log = EditorGUILayout.Toggle( new GUIContent( "⏱️ Log the report in the Console" ), Log );
                using( new EditorGUI.DisabledScope( !Log ) )
                {
                    Slowest = EditorGUILayout.IntSlider( new GUIContent( "🐢 Slowest assemblies named", "From Library/Bee's trace: C# compile + IL post-processing per assembly" ), Slowest, 0, 10 );
                    ReloadSteps = EditorGUILayout.IntSlider( new GUIContent( "🔄 Slowest reload steps named", "From the editor log's Domain Reload Profiling" ), ReloadSteps, 0, 10 );
                }
                Sfx = EditorGUILayout.Toggle( new GUIContent( "🔊 Play a sound when a compilation is over" ), Sfx );
                EditorGUILayout.Space();
                if( GUILayout.Button( "📊 Open the last report", GUILayout.Width( 200 ) ) ) UnityCompilationDebugWindow.Init();
            },
        };
    }
}
