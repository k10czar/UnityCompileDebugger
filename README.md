# Unity Assemblies Debugger

Small utility to show the time it takes to compile and assembly reload.

## Usage

Just by installing this in your project it will load itself on every reload, and log one report after each script compilation:

```
⏱️ Compile + reload 16.99s  🛠 6.2s · 🔄 10.8s · 📦 5 assemblies  ▲ +0.3s vs avg 16.7s  ⚙️
🐢 Assembly-CSharp 5.3s (C# 1.5s + IL 3.9s)  ·  Assembly-CSharp-Editor 2.5s (C# 0.7s + IL 1.8s)  ·  ...
🔄 Awake after restore 3.1s  ·  [InitializeOnLoad] 2.4s  ·  Create domain 0.6s
```

- **Total, compile and reload**: timed with Unity's compilation and assembly reload events.
- **Slowest assemblies**: C# compile and IL post-processing per assembly, read from `Library/Bee/backend*.traceevents` (the script build's own trace).
- **Slowest reload steps**: read from the editor log's `Domain Reload Profiling` block (`[InitializeOnLoad]` is editor code running at every reload).
- **Trend**: compared with the average of the last 10 compilations.

The details are read from files Unity already writes, after the reload is over, so nothing is slowed down.

### Settings

Click the ⚙️ in the log, or open `Preferences > K10 > Compilation Report`: turn the log on or off and choose how many assemblies and reload steps it names. The settings are per user (EditorPrefs).

### Window

`K10 > Unity Compilation Debugger` shows the last report with bars (every reload step, the slowest assemblies) and the last 30 compilations with their average, best and worst.

## Installation

### Add as submodule on your Unity project repository

``git submodule add https://github.com/k10czar/UnityCompileDebugger.git "Assets/Plugins/K10/UnityCompileDebugger"``

## How To remove the submodule

1.  Delete from the  _.gitmodules_  file:

	`[submodule "Assets/Plugins/UnityCompileDebugger"]`
	
	`path = Assets/Plugins/UnityCompileDebugger`
	
	`url = https://github.com/k10czar/UnityCompileDebugger.git`
	
2.  Delete from  _.git/config_:

	`[submodule "Assets/Plugins/UnityCompileDebugger"]`
	
	`url = https://github.com/k10czar/UnityCompileDebugger.git`
	
	`active = true`
	
3.  Run:

	`git rm --cached "Assets/Plugins/UnityCompileDebugger"`

4.  Commit the superproject.

5.  Delete the submodule folder _`Assets/Plugins/UnityCompileDebugger`_.
