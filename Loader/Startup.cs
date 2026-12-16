using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Astrolabe.UI;

// Godot calls GodotPlugins.Game.Main.InitializeFromGameProject in the assembly that the project setting
// dotnet/project/assembly_name names. override.cfg sets that name to ours, so the engine calls this method
// and we start the game ourselves, then the mods.
namespace GodotPlugins.Game
{
    internal static class Main
    {
        // Must not touch Godot or game types: their assemblies only resolve after Startup.Begin installs the resolver.
        [UnmanagedCallersOnly(EntryPoint = "godotsharp_game_main_init")]
        private static byte InitializeFromGameProject(nint godotDll, nint outCallbacks, nint inCallbacks, int inCallbacksSize)
        {
            try
            {
                MelvorModLoader.Startup.Begin(godotDll, outCallbacks, inCallbacks, inCallbacksSize);
                return 1;
            }
            catch (Exception e)
            {
                MelvorModLoader.Log.Write("Could not start: " + e);
                return 0;
            }
        }
    }
}

namespace MelvorModLoader
{
    internal static class Startup
    {
        internal const string GameAssembly = GameDataFolder.GameAssembly;

        internal static string Home = "", GameFolder = "", GameData = "", ModsFolder = "";
        internal static AssemblyLoadContext Context = null!;

        internal static string Version =>
            typeof(Startup).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0";
        static readonly List<string> s_lookIn = new();

        internal static void Begin(nint godotDll, nint outCallbacks, nint inCallbacks, int inCallbacksSize)
        {
            Assembly me = typeof(Startup).Assembly;
            Home = Path.GetDirectoryName(Path.GetFullPath(me.Location))!;
            GameFolder = Path.GetDirectoryName(Home)!;
            // The same folder the kit finds from Godot's executable path; on Mac it is outside Melvor2.app.
            // On Windows and Linux that is GameFolder/mods, since the loader folder sits next to the executable.
            string? exe = Environment.ProcessPath;
            ModsFolder = exe != null ? ModsPath.ForExecutable(exe) : Path.Combine(GameFolder, "mods");
            Log.Open(Path.GetDirectoryName(ModsFolder)!);
            Log.Write($"{Loader.Name} {Version} on .NET {Environment.Version}");
            if (exe == null) Log.Write("No executable path, so the mods folder is next to the loader: " + ModsFolder);

            GameData = GameDataFolder.Locate(GameFolder, RuntimeInformation.ProcessArchitecture);
            Context = AssemblyLoadContext.GetLoadContext(me)!;
            LookIn(GameData);
            Context.Resolving += OnResolving;

            BootGodot(godotDll, outCallbacks, inCallbacks, inCallbacksSize);
            Log.Write("Game started from " + GameData);
            QueueLoader();
        }

        // What Godot's generated entry point does for every C# game, with the game's DLL as the script assembly
        // (GodotPlugins.Game.Main in the game's DLL; keep this in step with it after a Godot update).
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void BootGodot(nint godotDll, nint outCallbacks, nint inCallbacks, int inCallbacksSize)
        {
            Godot.NativeInterop.NativeFuncs.Initialize(inCallbacks, inCallbacksSize);
            InitMarshaling();
            NativeLibrary.SetDllImportResolver(typeof(Godot.GodotObject).Assembly,
                new Godot.NativeInterop.GodotDllImportResolver(godotDll).OnResolveDllImport);
            Godot.Bridge.ManagedCallbacks.Create(outCallbacks);
            Godot.Bridge.ScriptManagerBridge.LookupScriptsInAssembly(typeof(GamesByMalcs.Melvor2.Game).Assembly);
        }

        // Godot 4.8 (game 0.11.9) reads the engine's string and array layout here; without it the game's autoload
        // scripts look like they don't inherit from Node and the game quits at start. Older Godot has no such method,
        // so it is looked up rather than called, and the loader still builds and runs against either.
        static void InitMarshaling()
        {
            MethodInfo? init = typeof(Godot.GodotObject).Assembly.GetType("Godot.NativeInterop.Marshaling")
                ?.GetMethod("Initialize", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, Type.EmptyTypes);
            init?.Invoke(null, null);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void QueueLoader() => Loader.Queue();

        internal static void LookIn(string dir)
        {
            if (!s_lookIn.Contains(dir)) s_lookIn.Add(dir);
        }

        static Assembly? OnResolving(AssemblyLoadContext ctx, AssemblyName name)
        {
            foreach (string dir in s_lookIn)
            {
                string file = Path.Combine(dir, name.Name + ".dll");
                if (File.Exists(file)) return ctx.LoadFromAssemblyPath(file);
            }
            return null;
        }
    }

    /// <summary>The loader's log file (AstrolabeLoader.log in the game folder), started fresh each run.</summary>
    public static class Log
    {
        static readonly object s_gate = new();
        public static string FilePath { get; private set; } = Path.Combine(Path.GetTempPath(), "AstrolabeLoader.log");

        internal static void Open(string folder)
        {
            string file = Path.Combine(folder, "AstrolabeLoader.log");
            try { File.WriteAllText(file, ""); FilePath = file; }
            catch { try { File.WriteAllText(FilePath, ""); } catch { } }
        }

        public static void Write(string message)
        {
            lock (s_gate)
            {
                try { File.AppendAllText(FilePath, DateTime.Now.ToString("HH:mm:ss ") + message + Environment.NewLine); }
                catch { }
            }
        }
    }
}
