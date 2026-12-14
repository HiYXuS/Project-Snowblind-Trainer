using System;
using System.IO;
using System.Media;
using System.Text;

namespace SnowblindTrainer
{
    /// <summary>Hotkey scheme, sound and mouse-fix preferences, kept in %AppData%\SnowblindTrainer\settings.ini.</summary>
    internal sealed class Settings
    {
        public bool UseFunctionKeys;
        public bool Sounds = true;
        public int Tab;
        public bool MouseFix = true;

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnowblindTrainer", "settings.ini");

        public static Settings Load()
        {
            var settings = new Settings();
            try
            {
                if (!File.Exists(FilePath))
                    return settings;
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    string[] pair = line.Split('=');
                    if (pair.Length != 2)
                        continue;
                    string value = pair[1].Trim();
                    switch (pair[0].Trim())
                    {
                        case "hotkeys": settings.UseFunctionKeys = value == "fkeys"; break;
                        case "sounds": settings.Sounds = value != "off"; break;
                        case "tab": settings.Tab = value == "tweaks" ? 1 : 0; break;
                        case "mousefix": settings.MouseFix = value != "off"; break;
                    }
                }
            }
            catch
            {
                // Unreadable settings just mean defaults.
            }
            return settings;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, new[]
                {
                    "hotkeys=" + (UseFunctionKeys ? "fkeys" : "numpad"),
                    "sounds=" + (Sounds ? "on" : "off"),
                    "tab=" + (Tab == 1 ? "tweaks" : "cheats"),
                    "mousefix=" + (MouseFix ? "on" : "off"),
                });
            }
            catch
            {
                // Not being able to save a preference isn't worth interrupting anyone over.
            }
        }
    }

    /// <summary>Short rising/falling chirps so you can hear a hotkey toggle while in game.</summary>
    internal sealed class Blip : IDisposable
    {
        private readonly SoundPlayer up = Make(740, 1180);
        private readonly SoundPlayer down = Make(700, 420);

        public void Play(bool enabled)
        {
            try { (enabled ? up : down).Play(); }
            catch { /* no audio device */ }
        }

        public void Dispose()
        {
            up.Dispose();
            down.Dispose();
        }

        private static SoundPlayer Make(double startHz, double endHz)
        {
            const int rate = 44100;
            int samples = rate * 90 / 1000;
            var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            w.Write(Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + samples * 2);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16);
            w.Write((short)1);     // PCM
            w.Write((short)1);     // mono
            w.Write(rate);
            w.Write(rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data"));
            w.Write(samples * 2);

            double phase = 0;
            for (int i = 0; i < samples; i++)
            {
                double t = (double)i / samples;
                phase += 2 * Math.PI * (startHz + (endHz - startHz) * t) / rate;
                double envelope = Math.Min(1.0, i / (rate * 0.004)) * (1 - t) * (1 - t);
                w.Write((short)(Math.Sin(phase) * envelope * 0.2 * short.MaxValue));
            }

            stream.Position = 0;
            var player = new SoundPlayer(stream);
            player.Load();
            return player;
        }
    }
}
