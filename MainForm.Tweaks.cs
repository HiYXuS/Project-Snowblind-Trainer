using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;

namespace SnowblindTrainer
{
    /// <summary>
    /// The Tweaks tab: the game's video settings (registry), the widescreen fix (d3d9.dll wrapper + its ini)
    /// and the FPS counter (game.ini). The game reads all of it once, when it starts.
    /// </summary>
    internal sealed partial class MainForm
    {
        private const int PickerWidth = 168;
        private static readonly string[] DisplayModeNames = { "Fullscreen", "Borderless window" };
        private static readonly string[] FilterNames =
            { "Point", "Bilinear", "Trilinear", "Anisotropic 1x", "Anisotropic 2x", "Anisotropic 4x", "Anisotropic 8x", "Anisotropic 16x" };
        // Values the game's setup dialog stores for each entry (Snowblind.SP 0xF8A30B).
        private static readonly int[] FilterValues = { 0, 1, 2, 3, 4, 6, 10, 18 };

        private Picker displayPicker, resolutionPicker, refreshPicker, filterPicker;
        private CheatRow displayRow, resolutionRow, widescreenRow, mouseRow, fpsRow, folderRow;
        private readonly List<(CheatRow Row, string Value)> registryToggles = new List<(CheatRow, string)>();
        private List<Resolution> monitorModes = new List<Resolution>();
        private List<Resolution> offeredModes = new List<Resolution>();
        private string gameFolder;
        private FixState fix = FixState.NoFolder;
        // The resolution the game will render at: the registry mode, or the fix's width/height when it's installed.
        private int modeWidth, modeHeight, modeRefresh;

        private bool FixOn => fix == FixState.On;

        private void BuildTweaks()
        {
            displayPicker = new Picker();
            displayPicker.Picked += SetDisplayMode;
            displayRow = new CheatRow("Display mode", "", displayPicker, PickerWidth) { Bounds = Cell(0, 0) };

            resolutionPicker = new Picker();
            resolutionPicker.Picked += i => WriteMode(offeredModes[i], modeRefresh);
            resolutionRow = new CheatRow("Resolution", "", resolutionPicker, PickerWidth) { Bounds = Cell(0, 1) };

            refreshPicker = new Picker { Placeholder = "—" };
            refreshPicker.Picked += i =>
            {
                Resolution current = offeredModes.FirstOrDefault(r => r.Width == modeWidth && r.Height == modeHeight);
                if (current != null)
                    WriteMode(current, current.Rates.ElementAt(i));
            };
            var refreshRow = new CheatRow("Refresh rate", "For that resolution", refreshPicker, PickerWidth) { Bounds = Cell(0, 2) };

            filterPicker = new Picker();
            filterPicker.Picked += i => GameRegistry.Set("BestTextureFilter", FilterValues[i]);
            var filterRow = new CheatRow("Texture filtering", "Sharper textures at angles", filterPicker, PickerWidth) { Bounds = Cell(0, 3) };

            widescreenRow = new CheatRow("Widescreen fix", "Real 16:9, wider view. Adds d3d9.dll") { Bounds = Cell(0, 4) };
            widescreenRow.ToggleRequested += (s, e) => SetWidescreen(!widescreenRow.Checked);

            mouseRow = new CheatRow("Mouse fix", "Crosshair sits on your real pointer") { Bounds = Cell(0, 5), Available = true };
            mouseRow.SetCheckedInstant(settings.MouseFix);
            mouseRow.ToggleRequested += (s, e) =>
            {
                settings.MouseFix = !mouseRow.Checked;
                settings.Save();
                mouseRow.Checked = settings.MouseFix;
                PollCursorFix(); // applies to a running game right away
            };

            AddRegistryToggle("VSync", "Syncs frames to the refresh rate, no tearing", "EnableVSync", Cell(1, 0));
            AddRegistryToggle("Shadows", "Dynamic shadows", "EnableShadows", Cell(1, 1));
            AddRegistryToggle("Fullscreen effects", "Screen-wide post-processing effects", "EnableFullscreenEffects", Cell(1, 2));
            AddRegistryToggle("Depth of field", "Blurs out-of-focus areas", "EnableDepthOfField", Cell(1, 3));

            fpsRow = new CheatRow("FPS counter", "The engine's own frame-rate display (game.ini)") { Bounds = Cell(1, 4) };
            fpsRow.ToggleRequested += (s, e) => ToggleFps();

            var openFolder = new FlatButton("Open");
            openFolder.Click += (s, e) =>
            {
                if (gameFolder != null)
                    Process.Start("explorer.exe", "\"" + gameFolder + "\"");
            };
            folderRow = new CheatRow("Game folder", "", openFolder, 72) { Bounds = Cell(1, 5) };

            tweakControls.AddRange(new Control[] { displayRow, resolutionRow, refreshRow, filterRow, widescreenRow, mouseRow, fpsRow, folderRow });
            tweakControls.AddRange(registryToggles.Select(t => (Control)t.Row));
            foreach (Control c in tweakControls)
                if (c is CheatRow row && row != widescreenRow && row != fpsRow && row != folderRow)
                    row.Available = true;
        }

        private void AddRegistryToggle(string title, string description, string valueName, System.Drawing.Rectangle bounds)
        {
            var row = new CheatRow(title, description) { Bounds = bounds };
            row.ToggleRequested += (s, e) =>
            {
                bool on = !row.Checked;
                GameRegistry.Set(valueName, on ? 1 : 0);
                row.Checked = on;
            };
            registryToggles.Add((row, valueName));
        }

        /// <summary>Reads everything fresh: the user may have changed things in the game's own setup dialog.</summary>
        private void LoadTweaks()
        {
            gameFolder = GameFolder.Find();
            monitorModes = DisplayModes.Enumerate();
            fix = WidescreenFix.Read(gameFolder);
            RepairSettings();

            GameRegistry.DecodeMode(GameRegistry.Get("FullscreenModeID", 0), out modeWidth, out modeHeight, out modeRefresh);
            if (FixOn)
                ReadFixResolution();

            int filter = Array.IndexOf(FilterValues, GameRegistry.Get("BestTextureFilter", 2));
            filterPicker.SetItems(FilterNames, filter);

            foreach (var (row, value) in registryToggles)
                row.SetCheckedInstant(GameRegistry.Get(value, 0) != 0);

            folderRow.Description = gameFolder == null ? "Not found. Is the Steam version installed?" : ShortPath(gameFolder);
            folderRow.Available = gameFolder != null;

            UpdateFileTweaks();
        }

        /// <summary>"…\common\Project Snowblind" rather than a path too long for the row.</summary>
        private static string ShortPath(string path)
        {
            string[] parts = path.TrimEnd('\\').Split('\\');
            return parts.Length <= 2 ? path : "…\\" + parts[parts.Length - 2] + "\\" + parts[parts.Length - 1];
        }

        /// <summary>Hooks or unhooks the crosshair in any running game process (see <see cref="CursorFix"/>).</summary>
        private void PollCursorFix()
        {
            cursorFix.Poll(settings.MouseFix, () =>
            {
                string folder = gameFolder ?? (gameFolder = GameFolder.Find());
                return WidescreenFix.Read(folder) == FixState.On
                       && WidescreenFix.Get(folder, "adjustAspectRatio", 1) != 0
                       && WidescreenFix.Get(folder, "adjustAllUi", 1) != 0;
            });
        }

        /// <summary>
        /// Undoes settings that make the game show its setup dialog on every launch:
        /// Fullscreen = 0 (Snowblind.SP 0xF89A70 opens the dialog whenever it's 0) and a mode that isn't 4:3,
        /// both of which earlier trainer versions could leave behind. Also puts back the old Snowblind.SP patch.
        /// </summary>
        private void RepairSettings()
        {
            if (GameRegistry.Get("Fullscreen", 1) == 0)
                GameRegistry.Set("Fullscreen", 1);

            if (gameFolder == null || GameFolder.GameIsRunning())
                return;

            if (WidescreenPatch.Read(gameFolder) == PatchFileState.On)
            {
                try { WidescreenPatch.Set(gameFolder, false); }
                catch { /* read-only folder: nothing else we can do */ }
            }

            int id = GameRegistry.Get("FullscreenModeID", 0);
            if (id == 0)
                return;
            GameRegistry.DecodeMode(id, out int w, out int h, out int refresh);
            var saved = new Resolution(w, h);
            if (saved.AllowedUnpatched)
                return;
            Resolution carrier = CarrierFor(refresh);
            if (carrier != null)
                GameRegistry.Set("FullscreenModeID", GameRegistry.EncodeMode(carrier.Width, carrier.Height,
                    carrier.Rates.Contains(refresh) ? refresh : carrier.Rates.Max));
            if (FixOn && WidescreenFix.Get(gameFolder, "width", 0) == 0)
            {
                WidescreenFix.Set(gameFolder, "width", w);
                WidescreenFix.Set(gameFolder, "height", h);
            }
        }

        /// <summary>The fix's width/height; 0 means the desktop resolution.</summary>
        private void ReadFixResolution()
        {
            modeWidth = WidescreenFix.Get(gameFolder, "width", 0);
            modeHeight = WidescreenFix.Get(gameFolder, "height", 0);
            if (modeWidth <= 0 || modeHeight <= 0)
            {
                modeWidth = Screen.PrimaryScreen.Bounds.Width;
                modeHeight = Screen.PrimaryScreen.Bounds.Height;
            }
        }

        /// <summary>The 4:3 mode to ask the game for so it accepts the refresh rate; the fix then swaps in the real size.</summary>
        private Resolution CarrierFor(int refresh) =>
            monitorModes.Where(r => r.AllowedUnpatched && r.Rates.Contains(refresh)).OrderByDescending(r => r.Height).FirstOrDefault()
            ?? monitorModes.Where(r => r.AllowedUnpatched).OrderByDescending(r => r.Height).FirstOrDefault();

        /// <summary>Rows that depend on the game files and on whether the game is running.</summary>
        private void UpdateFileTweaks()
        {
            fix = WidescreenFix.Read(gameFolder);
            bool running = game != null || GameFolder.GameIsRunning();
            bool runtime = WidescreenFix.RuntimeInstalled;

            widescreenRow.SetCheckedInstant(FixOn);
            widescreenRow.Available = !running && (FixOn || (fix == FixState.Off && runtime));
            widescreenRow.Error =
                fix == FixState.NoFolder ? "Game folder not found" :
                fix == FixState.Foreign ? "Another d3d9.dll is in the game folder" :
                running ? "Close the game to change this" :
                !FixOn && !runtime ? "Needs the Visual C++ 2013 x86 runtime" : null;

            bool borderless = FixOn && WidescreenFix.Get(gameFolder, "windowed", 0) != 0;
            displayPicker.SetItems(DisplayModeNames, borderless ? 1 : 0);
            UpdateDisplayDescription(borderless ? 1 : 0);

            bool? fps = gameFolder == null ? null : GameIni.GetShowFps(gameFolder);
            fpsRow.SetCheckedInstant(fps == true);
            fpsRow.Available = fps.HasValue;
            fpsRow.Error = fps.HasValue ? null : "game.ini not found";

            RefreshModePickers();
        }

        private void RefreshModePickers()
        {
            if (FixOn)
            {
                // Only refresh rates some 4:3 mode also has, or the game would refuse to start fullscreen.
                var carrierRates = new HashSet<int>(monitorModes.Where(r => r.AllowedUnpatched).SelectMany(r => r.Rates));
                offeredModes = monitorModes.Where(r => r.AllowedWithFix)
                    .Select(r => r.WithRates(r.Rates.Where(carrierRates.Contains)))
                    .Where(r => r.Rates.Count > 0).ToList();
            }
            else
            {
                offeredModes = monitorModes.Where(r => r.AllowedUnpatched).Select(r => r.WithRates(r.Rates)).ToList();
            }

            if (modeWidth > 0 && !offeredModes.Any(r => r.Width == modeWidth && r.Height == modeHeight))
            {
                // Keep showing what's saved even if this monitor doesn't list it.
                offeredModes.Insert(0, new Resolution(modeWidth, modeHeight).WithRates(new[] { modeRefresh }));
            }

            int selected = offeredModes.FindIndex(r => r.Width == modeWidth && r.Height == modeHeight);
            resolutionPicker.SetItems(offeredModes.Select(r => r.Label).ToArray(), selected);
            resolutionRow.Description = FixOn ? "Any monitor mode" : "4:3 modes only";

            if (selected >= 0)
            {
                Resolution current = offeredModes[selected];
                current.Rates.Add(modeRefresh);
                refreshPicker.SetItems(current.Rates.Select(r => r + " Hz").ToArray(), current.Rates.ToList().IndexOf(modeRefresh));
            }
            else
            {
                refreshPicker.SetItems(new string[0], -1);
            }
        }

        private void WriteMode(Resolution resolution, int preferredRefresh)
        {
            int refresh = resolution.Rates.Contains(preferredRefresh) ? preferredRefresh : resolution.Rates.Max;
            try
            {
                if (FixOn)
                {
                    Resolution carrier = CarrierFor(refresh);
                    if (carrier != null)
                        GameRegistry.Set("FullscreenModeID", GameRegistry.EncodeMode(carrier.Width, carrier.Height, refresh));
                    WidescreenFix.Set(gameFolder, "width", resolution.Width);
                    WidescreenFix.Set(gameFolder, "height", resolution.Height);
                }
                else
                {
                    GameRegistry.Set("FullscreenModeID", GameRegistry.EncodeMode(resolution.Width, resolution.Height, refresh));
                }
                resolutionRow.Error = null;
            }
            catch (Exception ex)
            {
                resolutionRow.Error = "Couldn't save: " + ex.Message;
                return;
            }
            modeWidth = resolution.Width;
            modeHeight = resolution.Height;
            modeRefresh = refresh;
            RefreshModePickers();
        }

        private void SetDisplayMode(int index)
        {
            displayRow.Error = null;
            if (index == 1 && !FixOn)
            {
                // Borderless is the fix's "windowed" mode, so it needs the fix.
                if (!widescreenRow.Available)
                {
                    displayRow.Error = "Needs the widescreen fix: " + (widescreenRow.Error ?? "can't install it");
                    return;
                }
                if (!SetWidescreen(true))
                    return;
            }
            try
            {
                if (FixOn)
                    WidescreenFix.Set(gameFolder, "windowed", index == 1 ? 1 : 0);
            }
            catch (Exception ex)
            {
                displayRow.Error = "Couldn't save: " + ex.Message;
                return;
            }
            displayPicker.SetItems(DisplayModeNames, index);
            UpdateDisplayDescription(index);
        }

        private void UpdateDisplayDescription(int index)
        {
            displayRow.Description = index == 1 ? "Alt-tab friendly" : "Exclusive fullscreen";
        }

        /// <summary>Installs or removes the widescreen fix. Returns false if it couldn't.</summary>
        private bool SetWidescreen(bool on)
        {
            if (gameFolder == null)
                return false;
            if (GameFolder.GameIsRunning())
            {
                UpdateFileTweaks();
                return false;
            }

            try
            {
                if (on)
                {
                    WidescreenFix.Install(gameFolder);
                    fix = FixState.On;
                    // Start at the monitor's own resolution, which is what people turn this on for.
                    Resolution native = monitorModes.FirstOrDefault(r =>
                        r.Width == Screen.PrimaryScreen.Bounds.Width && r.Height == Screen.PrimaryScreen.Bounds.Height);
                    RefreshModePickers();
                    Resolution target = native == null ? null : offeredModes.FirstOrDefault(r => r.Width == native.Width && r.Height == native.Height);
                    if (target != null)
                        WriteMode(target, modeRefresh);
                    else
                        ReadFixResolution();
                }
                else
                {
                    WidescreenFix.Remove(gameFolder);
                    fix = FixState.Off;
                    // Back to whatever 4:3 mode the game is set to.
                    GameRegistry.DecodeMode(GameRegistry.Get("FullscreenModeID", 0), out modeWidth, out modeHeight, out modeRefresh);
                }
            }
            catch (Exception ex)
            {
                UpdateFileTweaks();
                widescreenRow.Error = "Couldn't change the game folder: " + ex.Message;
                return false;
            }
            UpdateFileTweaks();
            return true;
        }

        private void ToggleFps()
        {
            if (gameFolder == null)
                return;
            bool on = !fpsRow.Checked;
            try
            {
                GameIni.SetShowFps(gameFolder, on);
            }
            catch (Exception ex)
            {
                fpsRow.Error = "Couldn't change game.ini: " + ex.Message;
                return;
            }
            fpsRow.Error = null;
            fpsRow.Checked = on;
        }
    }
}
