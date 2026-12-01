using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace UnityCompilationDebugger
{
    /// <summary>
    /// Reads what Unity already records about a compilation, after it is over, so nothing is slowed down:
    /// - Library/Bee/backend*.traceevents (Chrome trace of the script build): the time of each assembly's C# compile
    ///   (Csc) and IL post-processing (ILPostProcess);
    /// - the editor log's "Domain Reload Profiling" block: where the reload time went ([InitializeOnLoad], loading
    ///   assemblies, restoring objects...).
    /// </summary>
    internal static class CompilationReportSources
    {
        static readonly Regex TraceEvent = new Regex( "\"ts\":(\\d+), \"dur\":(\\d+), \"ph\":\"X\", \"name\": \"(Csc|ILPostProcess)\",\\s*\"args\": \\{ \"detail\":\"([^\"]*)\"" );
        static readonly Regex AssemblyName = new Regex( @"([^/\\]+)\.dll" );
        static readonly Regex ReloadHeader = new Regex( @"Domain Reload Profiling: (\d+)ms" );
        static readonly Regex ReloadLine = new Regex( @"^(\t+)([^\(]+?) \((\d+)ms\)" );

        /// <summary>Fills the per-assembly times from the newest Bee trace written since the compilation started.</summary>
        public static void ReadAssemblies( CompilationReport report, int keep )
        {
            try
            {
                var bee = Path.Combine( Directory.GetCurrentDirectory(), "Library", "Bee" );
                if( !Directory.Exists( bee ) ) return;
                // a trace written since the compilation started (a moment before, to be safe); no start known: the newest
                var started = report.compilationStartedUtc != 0 ? DateTime.FromBinary( report.compilationStartedUtc ).AddSeconds( -2 ) : DateTime.MinValue;
                var trace = new DirectoryInfo( bee ).GetFiles( "backend*.traceevents" )
                    .Where( f => f.LastWriteTimeUtc >= started ).OrderByDescending( f => f.LastWriteTimeUtc ).FirstOrDefault();
                if( trace == null ) return;

                var csc = new Dictionary<string, double>();
                var ilpp = new Dictionary<string, double>();
                foreach( Match match in TraceEvent.Matches( File.ReadAllText( trace.FullName ) ) )
                {
                    var name = AssemblyName.Match( match.Groups[4].Value );
                    if( !name.Success ) continue;
                    var seconds = long.Parse( match.Groups[2].Value, CultureInfo.InvariantCulture ) / 1e6;
                    var into = match.Groups[3].Value == "Csc" ? csc : ilpp;
                    into.TryGetValue( name.Groups[1].Value, out var before );
                    into[name.Groups[1].Value] = before + seconds;
                }

                var all = csc.Keys.Union( ilpp.Keys ).Select( a =>
                {
                    csc.TryGetValue( a, out var c );
                    ilpp.TryGetValue( a, out var i );
                    return new TimedStep { name = a, seconds = c + i, detail = $"C# {c:F1}s + IL {i:F1}s" };
                } ).OrderByDescending( s => s.seconds ).ToList();
                report.assembliesCompiled = csc.Count;
                report.slowestAssemblies = all.Take( keep ).ToList();
            }
            catch( Exception e )
            {
                Debug.LogWarning( $"⏱️ Compilation report: could not read the Bee trace ({e.Message})" );
            }
        }

        /// <summary>Fills the reload steps from the editor log written since the reload began.</summary>
        public static void ReadReload( CompilationReport report )
        {
            try
            {
                var log = Application.consoleLogPath;
                if( string.IsNullOrEmpty( log ) || !File.Exists( log ) ) return;
                string text;
                using( var stream = new FileStream( log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite ) )
                {
                    var from = report.editorLogOffset > 0 && report.editorLogOffset <= stream.Length ? report.editorLogOffset : Math.Max( 0, stream.Length - 512 * 1024 );
                    stream.Seek( from, SeekOrigin.Begin );
                    using var reader = new StreamReader( stream );
                    text = reader.ReadToEnd();
                }
                var at = text.LastIndexOf( "Domain Reload Profiling:", StringComparison.Ordinal );
                if( at < 0 ) return;

                var lines = text.Substring( at ).Split( '\n' );
                var header = ReloadHeader.Match( lines[0] );
                if( header.Success ) report.unityReloadSeconds = int.Parse( header.Groups[1].Value, CultureInfo.InvariantCulture ) / 1000.0;
                report.reloadSteps.Clear();
                for( int i = 1; i < lines.Length; i++ )
                {
                    var line = ReloadLine.Match( lines[i].TrimEnd( '\r' ) );
                    if( !line.Success ) break;
                    report.reloadSteps.Add( new TimedStep
                    {
                        name = line.Groups[2].Value.Trim(),
                        seconds = int.Parse( line.Groups[3].Value, CultureInfo.InvariantCulture ) / 1000.0,
                        depth = line.Groups[1].Value.Length,
                    } );
                }
            }
            catch( Exception e )
            {
                Debug.LogWarning( $"⏱️ Compilation report: could not read the editor log ({e.Message})" );
            }
        }

        /// <summary>A readable name for one of Unity's reload steps.</summary>
        public static string Friendly( string step )
        {
            switch( step )
            {
                case "ProcessInitializeOnLoadAttributes": return "[InitializeOnLoad]";
                case "ProcessInitializeOnLoadMethodAttributes": return "[InitializeOnLoadMethod]";
                case "AwakeInstancesAfterBackupRestoration": return "Awake after restore";
                case "LoadAllAssembliesAndSetupDomain": return "Load assemblies";
                case "BeginReloadAssembly": return "Unload old domain";
                case "BeforeProcessingInitializeOnLoad": return "Before InitializeOnLoad";
                case "BuildScriptInfoCaches": return "Script info caches";
                case "CreateAndSetChildDomain": return "Create domain";
                case "DisableScriptedObjects": return "Disable objects";
                default: return step;
            }
        }

        /// <summary>The reload steps worth showing: the leaves that took longest (a parent's time is its children's).</summary>
        public static IEnumerable<TimedStep> SlowestReloadLeaves( CompilationReport report, int count )
        {
            var steps = report.reloadSteps;
            var leaves = new List<TimedStep>();
            for( int i = 0; i < steps.Count; i++ )
            {
                var hasChild = i + 1 < steps.Count && steps[i + 1].depth > steps[i].depth;
                if( !hasChild ) leaves.Add( steps[i] );
            }
            return leaves.OrderByDescending( s => s.seconds ).Where( s => s.seconds >= .05 ).Take( count );
        }
    }
}
