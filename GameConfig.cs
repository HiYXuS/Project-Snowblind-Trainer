using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SnowblindTrainer
{
    /// <summary>The game's own video settings: HKCU\Software\Crystal Dynamics\Project: SnowBlind. Read once at game start.</summary>
    internal static class GameRegistry
    {
        private const string KeyPath = @"Software\Crystal Dynamics\Project: SnowBlind";

        public static int Get(string name, int fallback)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(KeyPath))
                    return key?.GetValue(name) is int value ? value : fallback;
            }
            catch
            {
                return fallback;
            }
        }

        public static void Set(string name, int value)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath))
                key.SetValue(name, value, RegistryValueKind.DWord);
        }

        /// <summary>
        /// FullscreenModeID as Snowblind.SP builds it (0x6AD1E3): refresh &lt;&lt; 24 | height &lt;&lt; 12 | width.
        /// </summary>
        public static int EncodeMode(int width, int height, int refresh) =>
            unchecked((int)(((uint)refresh & 0xFF) << 24 | ((uint)height & 0xFFF) << 12 | ((uint)width & 0xFFF)));

        public static void DecodeMode(int id, out int width, out int height, out int refresh)
        {
            uint v = unchecked((uint)id);
            width = (int)(v & 0xFFF);
            height = (int)((v >> 12) & 0xFFF);
            refresh = (int)(v >> 24);
        }
    }

    internal sealed class Resolution
    {
        public Resolution(int width, int height)
        {
            Width = width;
            Height = height;
        }

        public int Width { get; }
        public int Height { get; }
        public SortedSet<int> Rates { get; } = new SortedSet<int>();

        /// <summary>What the unpatched game accepts: 4:3, 480 to 1200 tall (Snowblind.SP 0x6AD1B3).</summary>
        public bool AllowedUnpatched => Width * 3 == Height * 4 && Height >= 480 && Height <= 1200;

        /// <summary>What the widescreen fix can render at: any mode at least 480 tall.</summary>
        public bool AllowedWithFix => Height >= 480;

        public Resolution WithRates(IEnumerable<int> rates)
        {
            var copy = new Resolution(Width, Height);
            copy.Rates.UnionWith(rates);
            return copy;
        }

        public string Label
        {
            get
            {
                string aspect = Aspect(Width, Height);
                return Width + " × " + Height + (aspect == null ? "" : "    " + aspect);
            }
        }

        private static string Aspect(int w, int h)
        {
            int a = w, b = h;
            while (b != 0) { int t = a % b; a = b; b = t; }
            int x = w / a, y = h / a;
            if (x == 8 && y == 5) return "16:10";
            if ((x == 64 && y == 27) || (x == 43 && y == 18) || (x == 12 && y == 5)) return "21:9";
            return x <= 21 && y <= 21 ? x + ":" + y : null;
        }
    }

    internal static class DisplayModes
    {
        /// <summary>The primary monitor's 32-bit modes, biggest first.</summary>
        public static List<Resolution> Enumerate()
        {
            var found = new Dictionary<long, Resolution>();
            var mode = new Native.DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(Native.DEVMODE)) };
            for (int i = 0; Native.EnumDisplaySettings(null, i, ref mode); i++)
            {
                if (mode.dmBitsPerPel != 32 || mode.dmDisplayFrequency <= 1 || mode.dmDisplayFrequency > 255)
                    continue;
                long key = (long)mode.dmPelsWidth << 32 | (uint)mode.dmPelsHeight;
                if (!found.TryGetValue(key, out Resolution r))
                    found[key] = r = new Resolution(mode.dmPelsWidth, mode.dmPelsHeight);
                r.Rates.Add(mode.dmDisplayFrequency);
            }
            return found.Values.OrderByDescending(r => r.Width * r.Height).ThenByDescending(r => r.Width).ToList();
        }
    }

    internal static class GameFolder
    {
        public static string Find()
        {
            foreach (string key in new[]
            {
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 7010",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 7010",
            })
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(key))
                        if (k?.GetValue("InstallLocation") is string path && IsGameFolder(path))
                            return path;
                }
                catch
                {
                }
            }

            try
            {
                if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is string steam)
                {
                    steam = steam.Replace('/', '\\');
                    var libraries = new List<string> { steam };
                    string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                    if (File.Exists(vdf))
                        foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                            libraries.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
                    foreach (string library in libraries)
                    {
                        string path = Path.Combine(library, "steamapps", "common", "Project Snowblind");
                        if (IsGameFolder(path))
                            return path;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        /// <summary>
        /// Snowblind.exe runs the intro and menus, then starts Snowblind.SP (campaign) or Snowblind.MP (multiplayer).
        /// Any of them holds d3d9.dll open.
        /// </summary>
        public static bool GameIsRunning()
        {
            foreach (string name in new[] { "Snowblind", GameMemory.ProcessName, "Snowblind.MP" })
            {
                Process[] running = Process.GetProcessesByName(name);
                foreach (Process p in running)
                    p.Dispose();
                if (running.Length > 0)
                    return true;
            }
            return false;
        }

        private static bool IsGameFolder(string path) =>
            !string.IsNullOrEmpty(path) && File.Exists(Path.Combine(path, "Snowblind.SP"));
    }

    internal enum PatchFileState { Off, On, Unrecognized, Missing }

    /// <summary>
    /// The old way earlier trainer versions unlocked widescreen: removing the game's "4:3 only, 1200 tall max" mode
    /// filter in Snowblind.SP. It only stretched the picture, so the trainer now just puts the original bytes back.
    /// </summary>
    internal static class WidescreenPatch
    {
        private static readonly (int Offset, byte[] Original, byte[] Patched)[] Sites =
        {
            (0x2AD1BE, Cheats.Hex("3D B0 04 00 00"), Cheats.Hex("3D FF 0F 00 00")),          // cmp height, 1200 -> 4095
            (0x2AD1D9, Cheats.Hex("0F 85 C8 00 00 00"), Cheats.Hex("90 90 90 90 90 90")),    // jne (not 4:3) -> nops
        };

        public static PatchFileState Read(string folder)
        {
            string exe = folder == null ? null : Path.Combine(folder, "Snowblind.SP");
            if (exe == null || !File.Exists(exe))
                return PatchFileState.Missing;
            try
            {
                using (var file = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    bool allOriginal = true, allPatched = true;
                    foreach (var site in Sites)
                    {
                        byte[] current = new byte[site.Original.Length];
                        file.Position = site.Offset;
                        if (file.Read(current, 0, current.Length) != current.Length)
                            return PatchFileState.Unrecognized;
                        allOriginal &= current.SequenceEqual(site.Original);
                        allPatched &= current.SequenceEqual(site.Patched);
                    }
                    return allPatched ? PatchFileState.On : allOriginal ? PatchFileState.Off : PatchFileState.Unrecognized;
                }
            }
            catch
            {
                return PatchFileState.Unrecognized;
            }
        }

        public static void Set(string folder, bool on)
        {
            string exe = Path.Combine(folder, "Snowblind.SP");
            string backup = exe + ".backup";
            if (on && !File.Exists(backup))
                File.Copy(exe, backup);

            using (var file = new FileStream(exe, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
            {
                foreach (var site in Sites)
                {
                    byte[] bytes = on ? site.Patched : site.Original;
                    file.Position = site.Offset;
                    file.Write(bytes, 0, bytes.Length);
                }
            }
        }
    }

    /// <summary>The engine's FPS display flag in game.ini.</summary>
    internal static class GameIni
    {
        private static readonly Encoding Ansi = Encoding.GetEncoding(1252);
        private static readonly Regex ShowFps = new Regex(@"(""timing stats flags\\\\show fps""\s*=\s*)(\d+)");

        public static bool? GetShowFps(string folder)
        {
            try
            {
                Match m = ShowFps.Match(File.ReadAllText(Path.Combine(folder, "game.ini"), Ansi));
                return m.Success ? m.Groups[2].Value != "0" : (bool?)false;
            }
            catch
            {
                return null;
            }
        }

        public static void SetShowFps(string folder, bool on)
        {
            string path = Path.Combine(folder, "game.ini");
            string text = File.ReadAllText(path, Ansi);
            string value = on ? "1" : "0";
            if (ShowFps.IsMatch(text))
            {
                text = ShowFps.Replace(text, m => m.Groups[1].Value + value, 1);
            }
            else
            {
                int close = text.LastIndexOf('}');
                if (close < 0)
                    throw new InvalidDataException("game.ini isn't in the expected format");
                string newline = text.Contains("\r\n") ? "\r\n" : "\n";
                text = text.Insert(close, "\tint32 \"timing stats flags\\\\show fps\"=" + value + ";" + newline);
            }
            File.WriteAllText(path, text, Ansi);
        }
    }

    internal enum FixState { NoFolder, Off, On, Foreign }

    /// <summary>
    /// Felix Krull's Project: Snowblind widescreen fix 1.0 (MIT), shipped inside the trainer. It's a d3d9.dll wrapper
    /// in the game folder that swaps in the real resolution, widens the field of view to match, and can run the game
    /// as a borderless window. Settings live next to it in snowblind-widescreen.ini.
    /// The game itself must still be asked for a 4:3 mode it accepts; the wrapper overrides the size afterwards.
    /// </summary>
    internal static class WidescreenFix
    {
        private const string DllName = "d3d9.dll";
        private const string IniName = "snowblind-widescreen.ini";
        private const string ReadmeName = "snowblind-widescreen-readme.txt";

        private static byte[] dll;
        private static byte[] Dll => dll ?? (dll = Resource("widescreen.d3d9.dll"));

        public static FixState Read(string folder)
        {
            if (folder == null)
                return FixState.NoFolder;
            string path = Path.Combine(folder, DllName);
            if (!File.Exists(path))
                return FixState.Off;
            try
            {
                return File.ReadAllBytes(path).SequenceEqual(Dll) ? FixState.On : FixState.Foreign;
            }
            catch
            {
                return FixState.Foreign;
            }
        }

        /// <summary>The wrapper links against the Visual C++ 2013 runtime (32-bit).</summary>
        public static bool RuntimeInstalled =>
            File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), "msvcr120.dll"));

        public static void Install(string folder)
        {
            File.WriteAllBytes(Path.Combine(folder, DllName), Dll);
            string ini = Path.Combine(folder, IniName);
            if (!File.Exists(ini))
                File.WriteAllBytes(ini, Resource("widescreen.ini"));
            File.WriteAllBytes(Path.Combine(folder, ReadmeName), Resource("widescreen.readme"));
        }

        public static void Remove(string folder)
        {
            File.Delete(Path.Combine(folder, DllName));
            File.Delete(Path.Combine(folder, IniName));
            File.Delete(Path.Combine(folder, ReadmeName));
        }

        public static int Get(string folder, string key, int fallback)
        {
            try
            {
                Match m = Regex.Match(File.ReadAllText(Path.Combine(folder, IniName)),
                    @"^[ \t]*" + Regex.Escape(key) + @"[ \t]*=[ \t]*(-?\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                return m.Success ? int.Parse(m.Groups[1].Value) : fallback;
            }
            catch
            {
                return fallback;
            }
        }

        public static void Set(string folder, string key, int value)
        {
            string path = Path.Combine(folder, IniName);
            string text = File.Exists(path) ? File.ReadAllText(path) : "[settings]\r\n";
            var line = new Regex(@"^([ \t]*" + Regex.Escape(key) + @"[ \t]*=)[^\r\n]*", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (line.IsMatch(text))
                text = line.Replace(text, m => m.Groups[1].Value + value, 1);
            else
                text = text.TrimEnd() + "\r\n" + key + "=" + value + "\r\n";
            File.WriteAllText(path, text, Encoding.ASCII);
        }

        private static byte[] Resource(string name)
        {
            using (Stream s = typeof(WidescreenFix).Assembly.GetManifestResourceStream("SnowblindTrainer." + name))
            using (var copy = new MemoryStream())
            {
                s.CopyTo(copy);
                return copy.ToArray();
            }
        }
    }
}
