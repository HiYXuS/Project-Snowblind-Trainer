using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnowblindTrainer
{
    /// <summary>Base for the owner-drawn controls: double buffered, no double-click swallowing.</summary>
    internal abstract class PaintedControl : Control
    {
        protected PaintedControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            // Rapid clicks should each count, not turn into a double-click.
            SetStyle(ControlStyles.StandardDoubleClick, false);
            BackColor = Theme.Bg;
        }

        protected bool Hover { get; private set; }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            Hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            Hover = false;
            Invalidate();
        }

        protected static void DrawText(Graphics g, string text, Font font, Rectangle bounds, Color color, Color back,
            TextFormatFlags align = TextFormatFlags.Left)
        {
            TextRenderer.DrawText(g, text, font, bounds, color, back,
                align | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        protected static void DrawSwitch(Graphics g, RectangleF track, float on, bool enabled)
        {
            Color trackColor = enabled ? Theme.Blend(Theme.Track, Theme.Accent, on) : Theme.Border;
            Theme.FillRound(g, track, track.Height / 2f, trackColor);

            float inset = Math.Max(2f, track.Height * 0.15f);
            float d = track.Height - inset * 2;
            float x = track.X + inset + on * (track.Width - inset * 2 - d);
            Color knob = enabled ? Theme.Blend(Color.FromArgb(176, 186, 198), Color.White, on) : Theme.Faint;
            using (var brush = new SolidBrush(knob))
                g.FillEllipse(brush, x, track.Y + inset, d, d);
        }
    }

    /// <summary>Controls a CheatRow can host on its right and switch on/off with the row.</summary>
    internal interface IAvailable
    {
        bool Available { get; set; }
    }

    /// <summary>A pill of mutually exclusive options.</summary>
    internal sealed class Segmented : PaintedControl, IAvailable
    {
        private readonly string[] items;
        private int selected;
        private int hot = -1;
        private bool available = true;

        public Segmented(string[] items)
        {
            this.items = items;
            Cursor = Cursors.Hand;
        }

        /// <summary>Raised when the user clicks an option other than the selected one.</summary>
        public event Action<int> Picked;

        public int Selected
        {
            get => selected;
            set { selected = value; Invalidate(); }
        }

        public bool Available
        {
            get => available;
            set { available = value; Cursor = value ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        private Rectangle Segment(int i)
        {
            int pad = Ui.Px(3);
            var inner = new Rectangle(pad, pad, Width - pad * 2, Height - pad * 2);
            int w = inner.Width / items.Length;
            int x = inner.X + i * w;
            return new Rectangle(x, inner.Y, i == items.Length - 1 ? inner.Right - x : w, inner.Height);
        }

        private int HitTest(Point p)
        {
            for (int i = 0; i < items.Length; i++)
                if (Segment(i).Contains(p))
                    return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(e.Location);
            if (h != hot)
            {
                hot = h;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hot = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = HitTest(e.Location);
            if (available && e.Button == MouseButtons.Left && i >= 0 && i != selected)
                Picked?.Invoke(i);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.FillRound(g, Theme.Card(Size), Ui.Px(8), Theme.Bg, Theme.Border);

            for (int i = 0; i < items.Length; i++)
            {
                Rectangle r = Segment(i);
                bool isSelected = i == selected;
                Color back = Theme.Bg;
                if (isSelected)
                {
                    back = available ? Theme.AccentSoft : Theme.Border;
                    Theme.FillRound(g, r, Ui.Px(6), back);
                }
                else if (available && i == hot)
                {
                    back = Theme.SurfaceHover;
                    Theme.FillRound(g, r, Ui.Px(6), back);
                }

                Color color = isSelected
                    ? (available ? Theme.Accent : Theme.Muted)
                    : (available ? (i == hot ? Theme.Fg : Theme.Muted) : Theme.Faint);
                DrawText(g, items[i], isSelected ? Theme.SmallBold : Theme.Small, r, color, back,
                    TextFormatFlags.HorizontalCenter);
            }
        }
    }

    /// <summary>
    /// A card: optional key badge, name, description, and on the right either an on/off switch or
    /// another control (choices, a picker, a button).
    /// </summary>
    internal sealed class CheatRow : PaintedControl
    {
        private readonly string title;
        private readonly Control accessory;
        private readonly int accessoryWidth;
        private readonly Timer animation = new Timer { Interval = 15 };
        private string description;
        private string key;
        private string error;
        private bool isOn;
        private bool available;
        private float on;

        public CheatRow(string title, string description, Control accessory = null, int accessoryWidth = 0)
        {
            this.title = title;
            this.description = description;
            this.accessory = accessory;
            this.accessoryWidth = accessoryWidth;
            animation.Tick += (s, e) =>
            {
                float target = isOn ? 1f : 0f;
                on += (target - on) * 0.35f;
                if (Math.Abs(target - on) < 0.02f)
                {
                    on = target;
                    animation.Stop();
                }
                Invalidate();
            };

            if (accessory != null)
            {
                accessory.BackColor = Theme.Surface;
                Controls.Add(accessory);
            }
        }

        public event EventHandler ToggleRequested;

        private bool Clickable => accessory == null;

        /// <summary>Badge text; null for no badge.</summary>
        public string Key
        {
            get => key;
            set { key = value; Invalidate(); }
        }

        public string Description
        {
            get => description;
            set { description = value; Invalidate(); }
        }

        /// <summary>Shown in red in place of the description.</summary>
        public string Error
        {
            get => error;
            set { error = value; Invalidate(); }
        }

        /// <summary>On/off; animates the switch. For rows with an accessory it only tints the card.</summary>
        public bool Checked
        {
            get => isOn;
            set
            {
                if (isOn == value)
                    return;
                isOn = value;
                animation.Start();
                Invalidate();
            }
        }

        public bool Available
        {
            get => available;
            set
            {
                available = value;
                Cursor = value && Clickable ? Cursors.Hand : Cursors.Default;
                if (accessory is IAvailable a)
                    a.Available = value;
                else if (accessory != null)
                    accessory.Enabled = value;
                Invalidate();
            }
        }

        public void SetCheckedInstant(bool value)
        {
            isOn = value;
            on = value ? 1f : 0f;
            animation.Stop();
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (accessory != null)
            {
                int w = Ui.Px(accessoryWidth), h = Ui.Px(30);
                accessory.Bounds = new Rectangle(Width - Ui.Px(9) - w, (Height - h) / 2, w, h);
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (available && Clickable && e.Button == MouseButtons.Left)
                ToggleRequested?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill = available && Hover && Clickable ? Theme.SurfaceHover : Theme.Surface;
            Theme.FillRound(g, Theme.Card(Size), Ui.Px(9), fill, Theme.Blend(Theme.Border, Theme.AccentLine, on));

            int x = Ui.Px(14);
            if (key != null)
            {
                var badge = new Rectangle(Ui.Px(11), (Height - Ui.Px(24)) / 2, Ui.Px(50), Ui.Px(24));
                Color badgeFill = available ? Theme.Blend(Theme.Bg, Theme.AccentSoft, on) : Theme.Bg;
                Theme.FillRound(g, badge, Ui.Px(6), badgeFill);
                DrawText(g, key, Theme.Badge, badge,
                    available ? Theme.Blend(Theme.Muted, Theme.Accent, on) : Theme.Faint, badgeFill,
                    TextFormatFlags.HorizontalCenter);
                x = badge.Right + Ui.Px(12);
            }

            int right = accessory != null ? accessory.Left - Ui.Px(12) : Width - Ui.Px(12 + 40 + 12);
            DrawText(g, title, Theme.BodyBold, new Rectangle(x, Height / 2 - Ui.Px(19), right - x, Ui.Px(20)),
                available ? Theme.Fg : Theme.Faint, fill);
            DrawText(g, error ?? description, Theme.Small, new Rectangle(x, Height / 2 + Ui.Px(1), right - x, Ui.Px(17)),
                error != null ? Theme.Danger : (available ? Theme.Muted : Theme.Faint), fill);

            if (accessory == null)
            {
                var track = new RectangleF(Width - Ui.Px(12 + 40), (Height - Ui.Px(22)) / 2f, Ui.Px(40), Ui.Px(22));
                DrawSwitch(g, track, on, available);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                animation.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>A dropdown field: shows the current value, opens a dark menu of options.</summary>
    internal sealed class Picker : PaintedControl, IAvailable
    {
        private string[] items = new string[0];
        private int selected = -1;
        private bool available = true;
        private bool open;
        // When a click on this field closes the menu, the same click must not open it again.
        private bool closedByOwnClick;
        private int closedAt;

        public Picker()
        {
            Cursor = Cursors.Hand;
        }

        /// <summary>Raised when the user picks an option other than the selected one.</summary>
        public event Action<int> Picked;

        public string Placeholder { get; set; } = "Choose…";

        public bool Available
        {
            get => available;
            set { available = value; Cursor = value ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        public void SetItems(string[] newItems, int newSelected)
        {
            items = newItems ?? new string[0];
            selected = newSelected;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (!available || items.Length == 0 || e.Button != MouseButtons.Left)
                return;
            if (closedByOwnClick)
            {
                closedByOwnClick = false;
                if (unchecked(Environment.TickCount - closedAt) < 500)
                    return;
            }

            var menu = new ContextMenuStrip
            {
                Renderer = DarkMenu.Renderer,
                ShowImageMargin = false,
                ShowCheckMargin = true,
                Font = Theme.Body,
                BackColor = Theme.Surface,
                ForeColor = Theme.Fg,
                MinimumSize = new Size(Width, 0),
            };
            for (int i = 0; i < items.Length; i++)
                menu.Items.Add(new ToolStripMenuItem(items[i]) { Checked = i == selected, Tag = i, Padding = new Padding(0, Ui.Px(2), 0, Ui.Px(2)) });
            menu.ItemClicked += (s, ev) =>
            {
                int index = (int)ev.ClickedItem.Tag;
                if (index != selected)
                    Picked?.Invoke(index);
            };
            menu.Closed += (s, ev) =>
            {
                closedByOwnClick = ev.CloseReason == ToolStripDropDownCloseReason.AppClicked
                    && ClientRectangle.Contains(PointToClient(Cursor.Position));
                closedAt = Environment.TickCount;
                open = false;
                Invalidate();
                BeginInvoke((Action)menu.Dispose);
            };
            open = true;
            Invalidate();
            menu.Show(this, new Point(0, Height + Ui.Px(4)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            bool hot = available && (Hover || open);
            Color fill = hot ? Theme.SurfaceHover : Theme.Bg;
            Theme.FillRound(g, Theme.Card(Size), Ui.Px(8), fill, hot ? Theme.AccentLine : Theme.Border);

            bool hasValue = selected >= 0 && selected < items.Length;
            string text = hasValue ? items[selected] : Placeholder;
            Color color = !available ? Theme.Faint : hasValue ? Theme.Fg : Theme.Muted;
            DrawText(g, text, Theme.Small, new Rectangle(Ui.Px(10), 0, Width - Ui.Px(34), Height), color, fill);

            float cx = Width - Ui.Px(15), cy = Height / 2f, h = Ui.S * 3.5f;
            using (var pen = new Pen(available ? Theme.Muted : Theme.Faint, Math.Max(1f, Ui.S * 1.3f)))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLines(pen, new[] { new PointF(cx - h, cy - h / 2), new PointF(cx, cy + h / 2), new PointF(cx + h, cy - h / 2) });
            }
        }
    }

    /// <summary>Dark colors and an accent check mark for dropdown menus.</summary>
    internal static class DarkMenu
    {
        public static readonly ToolStripRenderer Renderer = new DarkRenderer();

        private sealed class DarkColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Theme.Surface;
            public override Color MenuBorder => Theme.Border;
            public override Color MenuItemBorder => Theme.AccentLine;
            public override Color MenuItemSelected => Theme.AccentSoft;
            public override Color MenuItemSelectedGradientBegin => Theme.AccentSoft;
            public override Color MenuItemSelectedGradientEnd => Theme.AccentSoft;
            public override Color ImageMarginGradientBegin => Theme.Surface;
            public override Color ImageMarginGradientMiddle => Theme.Surface;
            public override Color ImageMarginGradientEnd => Theme.Surface;
            public override Color CheckBackground => Theme.Surface;
            public override Color CheckSelectedBackground => Theme.AccentSoft;
            public override Color CheckPressedBackground => Theme.AccentSoft;
            public override Color SeparatorDark => Theme.Border;
            public override Color SeparatorLight => Theme.Border;
        }

        private sealed class DarkRenderer : ToolStripProfessionalRenderer
        {
            public DarkRenderer() : base(new DarkColors())
            {
                RoundedEdges = false;
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                bool isChecked = e.Item is ToolStripMenuItem m && m.Checked;
                e.TextColor = isChecked ? Theme.Accent : e.Item.Selected ? Theme.Fg : Theme.Muted;
                base.OnRenderItemText(e);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                Rectangle r = e.ImageRectangle;
                Graphics g = e.Graphics;
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Theme.Accent, Math.Max(1.4f, Ui.S * 1.6f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[]
                    {
                        new PointF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.52f),
                        new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.72f),
                        new PointF(r.X + r.Width * 0.80f, r.Y + r.Height * 0.30f),
                    });
                g.SmoothingMode = old;
            }
        }
    }

    internal enum StatusKind { Waiting, Attached, Warning, Error }

    /// <summary>Connection state (with a pulsing dot while waiting) and the hotkey-scheme picker.</summary>
    internal sealed class StatusCard : PaintedControl
    {
        private readonly Timer pulseTimer = new Timer { Interval = 40 };
        private StatusKind kind = StatusKind.Waiting;
        private string headline = "";
        private string detail = "";
        private float pulse;

        public StatusCard()
        {
            Hotkeys = new Segmented(new[] { "Numpad", "F1 – F10" }) { BackColor = Theme.Surface };
            Controls.Add(Hotkeys);
            pulseTimer.Tick += (s, e) =>
            {
                pulse += 0.09f;
                Invalidate(new Rectangle(0, 0, Ui.Px(40), Height));
            };
        }

        public Segmented Hotkeys { get; }

        public void SetStatus(StatusKind newKind, string newHeadline, string newDetail)
        {
            if (kind == newKind && headline == newHeadline && detail == newDetail)
                return;
            kind = newKind;
            headline = newHeadline;
            detail = newDetail;
            if (kind == StatusKind.Waiting)
                pulseTimer.Start();
            else
                pulseTimer.Stop();
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int w = Ui.Px(184), h = Ui.Px(32);
            Hotkeys.Bounds = new Rectangle(Width - Ui.Px(13) - w, (Height - h) / 2, w, h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.FillRound(g, Theme.Card(Size), Ui.Px(10), Theme.Surface, Theme.Border);

            Color dot;
            switch (kind)
            {
                case StatusKind.Attached: dot = Theme.Success; break;
                case StatusKind.Warning: dot = Theme.Warn; break;
                case StatusKind.Error: dot = Theme.Danger; break;
                default: dot = Theme.Accent; break;
            }

            float cx = Ui.Px(22), cy = Height / 2f, r = Ui.S * 4.5f;
            float t = kind == StatusKind.Waiting ? (float)(0.5 + 0.5 * Math.Sin(pulse)) : 1f;
            float halo = r + Ui.S * (kind == StatusKind.Waiting ? 2f + 4f * t : 4f);
            using (var glow = new SolidBrush(Color.FromArgb((int)(kind == StatusKind.Waiting ? 70 * (1 - t) + 20 : 45), dot)))
                g.FillEllipse(glow, cx - halo, cy - halo, halo * 2, halo * 2);
            using (var core = new SolidBrush(dot))
                g.FillEllipse(core, cx - r, cy - r, r * 2, r * 2);

            int x = Ui.Px(42);
            int labelWidth = Ui.Px(62);
            int right = Hotkeys.Left - labelWidth - Ui.Px(12);
            DrawText(g, headline, Theme.BodyBold, new Rectangle(x, Height / 2 - Ui.Px(19), right - x, Ui.Px(20)), Theme.Fg, Theme.Surface);
            DrawText(g, detail, Theme.Small, new Rectangle(x, Height / 2 + Ui.Px(1), right - x, Ui.Px(17)), Theme.Muted, Theme.Surface);
            DrawText(g, "HOTKEYS", Theme.Caps, new Rectangle(Hotkeys.Left - labelWidth - Ui.Px(8), 0, labelWidth, Height),
                Theme.Faint, Theme.Surface, TextFormatFlags.Right);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                pulseTimer.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class FlatButton : PaintedControl
    {
        private bool pressed;

        public FlatButton(string text)
        {
            Text = text;
            Cursor = Cursors.Hand;
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            pressed = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            pressed = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = !Enabled ? Theme.Bg : pressed ? Theme.Border : Hover ? Theme.SurfaceHover : Theme.Surface;
            Theme.FillRound(g, Theme.Card(Size), Ui.Px(8), fill, Theme.Border);
            DrawText(g, Text, Theme.SmallBold, ClientRectangle, Enabled ? Theme.Fg : Theme.Faint, fill,
                TextFormatFlags.HorizontalCenter);
        }
    }

    /// <summary>Small labelled switch for settings.</summary>
    internal sealed class ChipToggle : PaintedControl
    {
        private bool isChecked;

        public ChipToggle(string text)
        {
            Text = text;
            Cursor = Cursors.Hand;
        }

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get => isChecked;
            set { isChecked = value; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left)
                return;
            Checked = !Checked;
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var track = new RectangleF(Ui.Px(2), (Height - Ui.Px(18)) / 2f, Ui.Px(32), Ui.Px(18));
            DrawSwitch(g, track, isChecked ? 1f : 0f, true);
            int x = Ui.Px(44);
            DrawText(g, Text, Theme.Small, new Rectangle(x, 0, Width - x, Height), Hover ? Theme.Fg : Theme.Muted, BackColor);
        }
    }

    internal sealed class GlyphButton : PaintedControl
    {
        public enum Glyph { Close, Minimize }

        private readonly Glyph glyph;

        public GlyphButton(Glyph glyph)
        {
            this.glyph = glyph;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color back = Hover ? (glyph == Glyph.Close ? Theme.Danger : Theme.SurfaceHover) : BackColor;
            g.Clear(back);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color color = Hover ? (glyph == Glyph.Close ? Color.White : Theme.Fg) : Theme.Muted;
            float cx = Width / 2f, cy = Height / 2f, h = Ui.S * 5f;
            using (var pen = new Pen(color, Math.Max(1f, Ui.S * 1.1f)))
            {
                if (glyph == Glyph.Close)
                {
                    g.DrawLine(pen, cx - h, cy - h, cx + h, cy + h);
                    g.DrawLine(pen, cx - h, cy + h, cx + h, cy - h);
                }
                else
                {
                    g.DrawLine(pen, cx - h, cy, cx + h, cy);
                }
            }
        }
    }
}
