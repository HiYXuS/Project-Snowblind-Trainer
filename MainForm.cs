using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SnowblindTrainer
{
    internal sealed partial class MainForm : Form
    {
        // Layout in 96-DPI units; Ui.Px scales them.
        private const int W = 720;
        private const int H = 562;
        private const int HeaderHeight = 64;
        private const int TabsTop = 140;
        private const int ListTop = 184;
        private const int RowHeight = 48;
        private const int RowStep = 54;
        private const int FooterTop = 516;
        private const int ColumnWidth = (W - 32 - 12) / 2;
        private const int ObjectColorSlot = 10;

        private static readonly int[] NumpadKeys = { 0x61, 0x62, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69, 0x60 };
        private static readonly int[] FunctionKeys = { 0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79 };
        private static readonly string[] NumpadLabels = { "NUM 1", "NUM 2", "NUM 3", "NUM 4", "NUM 5", "NUM 6", "NUM 7", "NUM 8", "NUM 9", "NUM 0" };
        private static readonly string[] FunctionLabels = { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10" };

        private const string WaitingHeadline = "Waiting for Project: Snowblind";
        private const string WaitingDetail = "Start the game and load a mission. The trainer attaches automatically.";
        private const string CheatsHint = "Click a card, or press its key while in game";
        private const string TweaksHint = "Saved to the game's settings. Applies the next time it starts.";

        private readonly CheatRow[] rows = new CheatRow[Cheats.Toggles.Length];
        private readonly CheatRow colorRow;
        private readonly Segmented colorChoice;
        private readonly Segmented tabs;
        private readonly StatusCard status;
        private readonly FlatButton allOffButton;
        private readonly List<Control> cheatControls = new List<Control>();
        private readonly List<Control> tweakControls = new List<Control>();
        private readonly Timer attachTimer = new Timer { Interval = 1000 };
        private readonly Timer keyTimer = new Timer { Interval = 25 };
        private readonly bool[] keyWasDown = new bool[10];
        private readonly Settings settings = Settings.Load();
        private readonly Blip blip = new Blip();
        private readonly CursorFix cursorFix = new CursorFix();
        private GameMemory game;
        private bool roundedByDwm;

        public MainForm()
        {
            Text = "Project Snowblind Trainer";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            Font = Theme.Body;
            DoubleBuffered = true;
            ClientSize = new Size(Ui.Px(W), Ui.Px(H));
            Icon = Logo.CreateIcon(64);

            var close = new GlyphButton(GlyphButton.Glyph.Close) { Bounds = Ui.Rect(W - 46, 0, 46, 34) };
            close.Click += (s, e) => Close();
            var minimize = new GlyphButton(GlyphButton.Glyph.Minimize) { Bounds = Ui.Rect(W - 92, 0, 46, 34) };
            minimize.Click += (s, e) => WindowState = FormWindowState.Minimized;

            status = new StatusCard { Bounds = Ui.Rect(16, 72, W - 32, 58) };
            status.Hotkeys.Selected = settings.UseFunctionKeys ? 1 : 0;
            status.Hotkeys.Picked += i =>
            {
                status.Hotkeys.Selected = i;
                settings.UseFunctionKeys = i == 1;
                settings.Save();
                ShowKeyLabels();
            };

            tabs = new Segmented(new[] { "Cheats", "Tweaks" }) { Bounds = Ui.Rect(16, TabsTop, 200, 34) };
            tabs.Picked += i =>
            {
                ShowTab(i);
                settings.Tab = i;
                settings.Save();
            };

            // Cheats: keys 1-5 on the left, 6-0 on the right, object color across the bottom.
            for (int i = 0; i < rows.Length; i++)
            {
                Cheat cheat = Cheats.Toggles[i];
                var row = new CheatRow(cheat.Name, cheat.Description) { Bounds = Cell(i / 5, i % 5) };
                int index = i;
                row.ToggleRequested += (s, e) => Toggle(index, fromHotkey: false);
                rows[i] = row;
            }

            colorChoice = new Segmented(new[] { "Off", "Green", "Purple" });
            colorChoice.Picked += SetObjectColor;
            colorRow = new CheatRow("Object Highlight", "Recolors some objects. Reload a save after switching it off.", colorChoice, 204)
            {
                Bounds = Ui.Rect(16, ListTop + 5 * RowStep, W - 32, RowHeight),
                Key = "CLICK",
            };

            allOffButton = new FlatButton("Turn all off") { Bounds = Ui.Rect(16, FooterTop, 116, 30) };
            allOffButton.Click += (s, e) => TurnAllOff();

            var sounds = new ChipToggle("Hotkey sounds") { Bounds = Ui.Rect(148, FooterTop, 150, 30), Checked = settings.Sounds };
            sounds.CheckedChanged += (s, e) =>
            {
                settings.Sounds = sounds.Checked;
                settings.Save();
            };

            cheatControls.AddRange(rows);
            cheatControls.Add(colorRow);
            cheatControls.Add(allOffButton);
            cheatControls.Add(sounds);

            BuildTweaks();

            Controls.Add(close);
            Controls.Add(minimize);
            Controls.Add(status);
            Controls.Add(tabs);
            Controls.AddRange(cheatControls.ToArray());
            Controls.AddRange(tweakControls.ToArray());

            ShowKeyLabels();
            SetDetached();
            LoadTweaks();
            ShowTab(settings.Tab);

            attachTimer.Tick += (s, e) =>
            {
                PollGame();
                PollCursorFix();
            };
            keyTimer.Tick += (s, e) => PollKeys();
            Shown += (s, e) =>
            {
                PollGame();
                attachTimer.Start();
                keyTimer.Start();
            };
        }

        private static Rectangle Cell(int column, int line) =>
            Ui.Rect(16 + column * (ColumnWidth + 12), ListTop + line * RowStep, ColumnWidth, RowHeight);

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000;          // CS_DROPSHADOW
                cp.Style |= 0x00020000 | 0x00080000;  // WS_MINIMIZEBOX | WS_SYSMENU: taskbar minimize/restore
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                Native.DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));            // immersive dark mode
                int round = 2;
                roundedByDwm = Native.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int)) == 0; // Windows 11 rounded corners
                if (roundedByDwm)
                {
                    int border = ColorTranslator.ToWin32(Theme.Border);
                    Native.DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int));
                }
            }
            catch (DllNotFoundException)
            {
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.Y < Ui.Px(HeaderHeight))
            {
                Native.ReleaseCapture();
                Native.SendMessage(Handle, 0xA1 /* WM_NCLBUTTONDOWN */, (IntPtr)2 /* HTCAPTION */, IntPtr.Zero);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

            Logo.Draw(g, new RectangleF(Ui.Px(18), Ui.Px(16), Ui.Px(34), Ui.Px(34)));
            TextRenderer.DrawText(g, "Project: Snowblind", Theme.Title, Ui.Rect(64, 13, 300, 22), Theme.Fg, Theme.Bg, flags);
            TextRenderer.DrawText(g, "+11 Trainer   ·   for game v1.0.0.1 (Steam)", Theme.Small, Ui.Rect(64, 35, 360, 16),
                Theme.Muted, Theme.Bg, flags);

            TextRenderer.DrawText(g, tabs.Selected == 0 ? CheatsHint : TweaksHint, Theme.Small,
                Ui.Rect(W - 16 - 440, TabsTop, 440, 34), Theme.Faint, Theme.Bg, flags | TextFormatFlags.Right);

            TextRenderer.DrawText(g, "Cheat tables by SeryogaSK   ·   UI v2.1", Theme.Small, Ui.Rect(W - 16 - 360, FooterTop, 360, 30),
                Theme.Faint, Theme.Bg, flags | TextFormatFlags.Right);

            if (!roundedByDwm)
                using (var pen = new Pen(Theme.Border))
                    g.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            attachTimer.Stop();
            keyTimer.Stop();
            TurnAllOff();
            game?.Dispose();
            game = null;
            cursorFix.Dispose();
            blip.Dispose();
            base.OnFormClosing(e);
        }

        private void ShowTab(int index)
        {
            tabs.Selected = index;
            SuspendLayout();
            foreach (Control c in cheatControls)
                c.Visible = index == 0;
            foreach (Control c in tweakControls)
                c.Visible = index == 1;
            ResumeLayout();
            if (index == 1)
                LoadTweaks();
            Invalidate(Ui.Rect(W - 16 - 440, TabsTop, 440, 34));
        }

        private void ShowKeyLabels()
        {
            string[] labels = settings.UseFunctionKeys ? FunctionLabels : NumpadLabels;
            for (int i = 0; i < rows.Length; i++)
                rows[i].Key = labels[i];
        }

        private void PollGame()
        {
            if (game != null)
            {
                if (!game.IsAlive)
                {
                    game.Dispose();
                    game = null;
                    SetDetached();
                    UpdateFileTweaks();
                }
                return;
            }

            GameMemory candidate = GameMemory.Open(out string error);
            if (candidate == null)
            {
                if (error != null)
                    status.SetStatus(StatusKind.Error, "Can't access the game", error);
                else
                    status.SetStatus(StatusKind.Waiting, WaitingHeadline, WaitingDetail);
                return;
            }

            Patch[] patches = new Patch[rows.Length + 1];
            for (int i = 0; i < rows.Length; i++)
                patches[i] = Cheats.Toggles[i].Patch;
            patches[ObjectColorSlot] = Cheats.ObjectColor;

            var states = new PatchState[patches.Length];
            for (int i = 0; i < patches.Length; i++)
            {
                states[i] = candidate.Check(patches[i]);
                if (states[i] == PatchState.Unreadable)
                {
                    candidate.Dispose();
                    status.SetStatus(StatusKind.Waiting, "Game is starting…", "Waiting for Snowblind.SP to finish loading.");
                    return;
                }
            }

            int ready = 0;
            for (int i = 0; i < patches.Length; i++)
            {
                if (states[i] == PatchState.Hooked)
                    candidate.Unhook(patches[i]); // left over from an earlier session that didn't clean up
                bool supported = states[i] != PatchState.Unknown;
                if (supported)
                    ready++;
                CheatRow row = i < rows.Length ? rows[i] : colorRow;
                row.SetCheckedInstant(false);
                row.Available = supported;
                row.Error = supported ? null : "Not supported by this game version";
            }
            colorChoice.Selected = 0;

            game = candidate;
            allOffButton.Enabled = true;
            UpdateFileTweaks();
            if (ready == patches.Length)
                status.SetStatus(StatusKind.Attached, "Attached to Snowblind.SP",
                    "Process " + game.ProcessId + "   ·   all " + ready + " cheats ready");
            else
                status.SetStatus(StatusKind.Warning, "Attached, but this game version is different",
                    ready + " of " + patches.Length + " cheats match it. The rest are turned off.");
        }

        private void SetDetached()
        {
            foreach (CheatRow row in rows)
            {
                row.SetCheckedInstant(false);
                row.Available = false;
                row.Error = null;
            }
            colorRow.SetCheckedInstant(false);
            colorChoice.Selected = 0;
            colorRow.Available = false;
            colorRow.Error = null;
            allOffButton.Enabled = false;
            status.SetStatus(StatusKind.Waiting, WaitingHeadline, WaitingDetail);
        }

        private void PollKeys()
        {
            int[] keys = settings.UseFunctionKeys ? FunctionKeys : NumpadKeys;
            for (int i = 0; i < keys.Length; i++)
            {
                bool down = (Native.GetAsyncKeyState(keys[i]) & 0x8000) != 0;
                // Toggle once per press, not on every tick the key is held.
                if (down && !keyWasDown[i] && game != null)
                    Toggle(i, fromHotkey: true);
                keyWasDown[i] = down;
            }
        }

        private void Toggle(int index, bool fromHotkey)
        {
            CheatRow row = rows[index];
            if (game == null || !row.Available)
                return;

            Cheat cheat = Cheats.Toggles[index];
            bool turnOn = !row.Checked;
            string error = null;
            bool ok = turnOn ? game.Hook(cheat.Patch, cheat.Cave, index, out error) : game.Unhook(cheat.Patch);
            if (!ok)
            {
                row.Error = error ?? "Couldn't write to game memory";
                return;
            }

            row.Error = null;
            row.Checked = turnOn;
            if (fromHotkey && settings.Sounds)
                blip.Play(turnOn);
        }

        private void SetObjectColor(int choice)
        {
            if (game == null || !colorRow.Available)
                return;

            string error = null;
            bool ok = choice == 0
                ? game.Unhook(Cheats.ObjectColor)
                : game.Hook(Cheats.ObjectColor, choice == 1 ? Cheats.GreenCave : Cheats.PurpleCave, ObjectColorSlot, out error);
            if (!ok)
            {
                colorRow.Error = error ?? "Couldn't write to game memory";
                return;
            }
            colorRow.Error = null;
            colorChoice.Selected = choice;
            colorRow.Checked = choice != 0;
        }

        private void TurnAllOff()
        {
            if (game == null)
                return;
            for (int i = 0; i < rows.Length; i++)
                if (rows[i].Checked && game.Unhook(Cheats.Toggles[i].Patch))
                    rows[i].Checked = false;
            if (colorChoice.Selected != 0 && game.Unhook(Cheats.ObjectColor))
            {
                colorChoice.Selected = 0;
                colorRow.Checked = false;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                attachTimer.Dispose();
                keyTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
