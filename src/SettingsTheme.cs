using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ContourBar
{
    internal sealed class SettingsTheme
    {
        internal readonly bool Dark, HighContrast;
        internal readonly Color Canvas, Surface, Text, Secondary, Border, StrongBorder, Hover, Accent, OnAccent, Disabled;
        internal readonly Color ControlFill, Popup, Selection;

        private SettingsTheme(bool dark, bool highContrast)
        {
            Dark = dark;
            HighContrast = highContrast;
            Canvas = Pick(0xF2F4F9, 0x1F2229, SystemColors.Control);
            Surface = Pick(0xFCFDFF, 0x292E37, SystemColors.Window);
            Text = Pick(0x1E2430, 0xF1F4FA, SystemColors.WindowText);
            Secondary = Pick(0x525C6C, 0xBCC6D6, SystemColors.WindowText);
            Border = Pick(0xDFE4ED, 0x3A424F, SystemColors.WindowFrame);
            StrongBorder = Pick(0x767F8E, 0x8693A7, SystemColors.WindowFrame);
            Hover = Pick(0xE8EEFA, 0x394351, SystemColors.Highlight);
            Accent = Pick(0x1B5CBD, 0x95C9FF, SystemColors.Highlight);
            OnAccent = Pick(0xFFFFFF, 0x14263B, SystemColors.HighlightText);
            Disabled = Pick(0x697183, 0x9DA6B7, SystemColors.GrayText);
            ControlFill = Pick(0xF6F8FD, 0x323A46, SystemColors.Window);
            Popup = Pick(0xFFFFFF, 0x262B34, SystemColors.Window);
            Selection = Pick(0xEEF2F8, 0x313945, SystemColors.Highlight);
        }

        internal static SettingsTheme Read()
        {
            bool highContrast = SystemInformation.HighContrast;
            object preference = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1);
            return new SettingsTheme(!highContrast && preference is int && (int)preference == 0, highContrast);
        }

        private Color Pick(int light, int dark, Color contrast)
        {
            return HighContrast ? contrast : Color.FromArgb(unchecked((int)0xFF000000) | (Dark ? dark : light));
        }

        internal void ApplyWindowFrame(IntPtr window)
        {
            const int ImmersiveDarkMode = 20;
            int enabled = Dark ? 1 : 0;
            DwmSetWindowAttribute(window, ImmersiveDarkMode, ref enabled, sizeof(int));
        }

        internal static Color Blend(Color fill, Color tint, float amount)
        {
            return Color.FromArgb(
                fill.R + (int)Math.Round((tint.R - fill.R) * amount),
                fill.G + (int)Math.Round((tint.G - fill.G) * amount),
                fill.B + (int)Math.Round((tint.B - fill.B) * amount));
        }

        internal static void PaintRounded(Graphics graphics, Rectangle bounds, int radius, Color fill, Color border)
        {
            if (bounds.Width < 2 || bounds.Height < 2)
                return;
            using (var path = RoundedPath(bounds, radius))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(border))
            {
                SmoothingMode old = graphics.SmoothingMode;
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.FillPath(brush, path);
                if (border.A != 0)
                    graphics.DrawPath(pen, path);
                graphics.SmoothingMode = old;
            }
        }

        internal static GraphicsPath RoundedPath(Rectangle bounds, int radius)
        {
            int diameter = Math.Min(2 * radius, Math.Min(bounds.Width, bounds.Height));
            var path = new GraphicsPath();
            if (diameter < 2)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }

    internal enum SettingGlyph { Taskbar, Window, Corner, Height, Backdrop, Language, Startup }

    internal sealed class SettingGlyphView : Control
    {
        private readonly SettingGlyph glyph;

        internal SettingGlyphView(SettingGlyph glyph)
        {
            this.glyph = glyph;
            TabStop = false;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            base.OnPaint(args);
            float scale = LogicalToDeviceUnits(18) / 18F;
            Graphics graphics = args.Graphics;
            GraphicsState state = graphics.Save();
            graphics.TranslateTransform(0, (Height - 18 * scale) / 2F);
            graphics.ScaleTransform(scale, scale);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(ForeColor, 1.25F))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (glyph)
                {
                    case SettingGlyph.Taskbar:
                        using (GraphicsPath outline = SettingsTheme.RoundedPath(new Rectangle(1, 3, 16, 12), 3))
                            graphics.DrawPath(pen, outline);
                        graphics.DrawLine(pen, 1, 11, 17, 11);
                        break;
                    case SettingGlyph.Window:
                        graphics.DrawRectangle(pen, 2F, 3F, 14F, 12F);
                        graphics.DrawLine(pen, 2, 6, 16, 6);
                        break;
                    case SettingGlyph.Corner:
                        graphics.DrawLine(pen, 3, 13, 3, 8);
                        graphics.DrawArc(pen, 3, 3, 10, 10, 180, 90);
                        graphics.DrawLine(pen, 8, 3, 15, 3);
                        break;
                    case SettingGlyph.Height:
                        graphics.DrawLine(pen, 9, 2, 9, 16);
                        graphics.DrawLines(pen, new[] { new Point(6, 5), new Point(9, 2), new Point(12, 5) });
                        graphics.DrawLines(pen, new[] { new Point(6, 13), new Point(9, 16), new Point(12, 13) });
                        break;
                    case SettingGlyph.Backdrop:
                        using (GraphicsPath outline = SettingsTheme.RoundedPath(new Rectangle(2, 3, 14, 12), 3))
                            graphics.DrawPath(pen, outline);
                        graphics.DrawLine(pen, 5, 12, 12, 5);
                        graphics.DrawLine(pen, 9, 13, 14, 8);
                        break;
                    case SettingGlyph.Language:
                        graphics.DrawEllipse(pen, 2, 2, 14, 14);
                        graphics.DrawEllipse(pen, 6, 2, 6, 14);
                        graphics.DrawLine(pen, 2, 9, 16, 9);
                        break;
                    case SettingGlyph.Startup:
                        graphics.DrawArc(pen, 3, 3, 12, 12, -50, 280);
                        graphics.DrawLine(pen, 9, 2, 9, 8);
                        break;
                }
            }
            graphics.Restore(state);
        }
    }

    internal sealed class SettingsSwitch : CheckBox
    {
        internal SettingsTheme Theme { get; set; }

        internal SettingsSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            if (Theme == null || Theme.HighContrast)
            {
                base.OnPaint(args);
                return;
            }

            args.Graphics.Clear(Theme.Surface);
            int width = LogicalToDeviceUnits(40), height = LogicalToDeviceUnits(20);
            Rectangle track = new Rectangle(Width - width - 1, (Height - height) / 2, width, height);
            Color trackColor = Checked && Enabled ? Theme.Accent : Theme.Surface;
            Color outline = Checked && Enabled ? Theme.Accent : Enabled ? Theme.StrongBorder : Theme.Border;
            SettingsTheme.PaintRounded(args.Graphics, track, height / 2, trackColor, outline);
            int thumb = LogicalToDeviceUnits(12), inset = (height - thumb) / 2;
            Rectangle bounds = new Rectangle(Checked ? track.Right - inset - thumb : track.Left + inset,
                track.Top + inset, thumb, thumb);
            SettingsTheme.PaintRounded(args.Graphics, bounds, thumb / 2,
                Enabled ? Checked ? Theme.OnAccent : Theme.Secondary : Theme.Disabled, Color.Transparent);
            Rectangle label = new Rectangle(0, 0, Math.Max(0, track.Left - LogicalToDeviceUnits(12)), Height);
            TextRenderer.DrawText(args.Graphics, Text, Font, label, Enabled ? Theme.Text : Theme.Disabled,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(args.Graphics, Rectangle.Inflate(ClientRectangle, -1, -1), Theme.Text, Theme.Surface);
        }
    }

    internal sealed class SettingsSlider : TrackBar
    {
        private SettingsTheme theme;

        internal SettingsTheme Theme
        {
            get { return theme; }
            set
            {
                theme = value;
                SetStyle(ControlStyles.UserPaint, value != null && !value.HighContrast);
                Invalidate();
            }
        }

        internal SettingsSlider()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            if (Theme == null || Theme.HighContrast)
            {
                base.OnPaint(args);
                return;
            }

            args.Graphics.Clear(Theme.Surface);
            const int GetThumbRectangle = 0x419;
            ThumbRectangle native = new ThumbRectangle();
            SendMessage(Handle, GetThumbRectangle, IntPtr.Zero, ref native);
            int thumbSize = LogicalToDeviceUnits(18);
            int center = native.Right > native.Left ? (native.Left + native.Right) / 2 : thumbSize / 2;
            int left = thumbSize / 2, right = Width - left, y = Height / 2;
            center = Math.Max(left, Math.Min(center, right));
            int trackHeight = LogicalToDeviceUnits(4);
            var track = new Rectangle(left, y - trackHeight / 2, Math.Max(1, right - left), trackHeight);
            SettingsTheme.PaintRounded(args.Graphics, track, trackHeight / 2, Theme.StrongBorder, Color.Transparent);
            track.Width = center - track.Left;
            SettingsTheme.PaintRounded(args.Graphics, track, trackHeight / 2,
                Enabled ? Theme.Accent : Theme.Border, Color.Transparent);
            var thumb = new Rectangle(center - thumbSize / 2, y - thumbSize / 2, thumbSize, thumbSize);
            SettingsTheme.PaintRounded(args.Graphics, thumb, thumbSize / 2, Theme.Surface, Theme.StrongBorder);
            Rectangle inner = Rectangle.Inflate(thumb, -LogicalToDeviceUnits(4), -LogicalToDeviceUnits(4));
            SettingsTheme.PaintRounded(args.Graphics, inner, inner.Height / 2,
                Enabled ? Theme.Accent : Theme.Disabled, Color.Transparent);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(args.Graphics, Rectangle.Inflate(ClientRectangle, -1, -1), Theme.Text, Theme.Surface);
        }

        protected override void OnValueChanged(EventArgs args)
        {
            base.OnValueChanged(args);
            Invalidate();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ThumbRectangle { internal int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr parameter, ref ThumbRectangle rect);
    }

    internal sealed class SettingsButton : Button
    {
        private bool hovered;

        internal SettingsTheme Theme { get; set; }
        internal bool Primary { get; set; }

        internal SettingsButton()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        protected override void OnMouseEnter(EventArgs args)
        {
            base.OnMouseEnter(args);
            SetHovered(true);
        }

        protected override void OnMouseLeave(EventArgs args)
        {
            base.OnMouseLeave(args);
            SetHovered(false);
        }

        protected override void OnMouseMove(MouseEventArgs args)
        {
            base.OnMouseMove(args);
            SetHovered(ClientRectangle.Contains(args.Location));
        }

        private void SetHovered(bool value)
        {
            if (hovered == value)
                return;
            hovered = value;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            if (Theme == null || (Theme.HighContrast && Image == null))
            {
                base.OnPaint(args);
                return;
            }

            bool accented = Primary && Enabled;
            Color fill = accented ? Theme.Accent : Theme.ControlFill;
            Color text = !Enabled ? Theme.Disabled : accented ? Theme.OnAccent : Theme.Text;
            if (hovered && Enabled && !Theme.HighContrast)
                fill = SettingsTheme.Blend(fill, text, 0.065F);
            args.Graphics.Clear(Parent == null ? Theme.Canvas : Parent.BackColor);
            SettingsTheme.PaintRounded(args.Graphics, Rectangle.Inflate(ClientRectangle, -1, -1), LogicalToDeviceUnits(5), fill,
                Theme.HighContrast ? Theme.StrongBorder : Color.Transparent);
            if (Image == null)
                TextRenderer.DrawText(args.Graphics, Text, Font, ClientRectangle, text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
            else
                PaintImage(args.Graphics, text);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(args.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4), text, fill);
        }

        private void PaintImage(Graphics graphics, Color color)
        {
            int size = LogicalToDeviceUnits(17);
            Rectangle bounds = new Rectangle((Width - size) / 2, (Height - size) / 2, size, size);
            // The embedded mark is black with an alpha channel. Keep its shape and tint it to match the theme.
            var tint = new ColorMatrix { Matrix40 = color.R / 255F, Matrix41 = color.G / 255F, Matrix42 = color.B / 255F };
            using (var attributes = new ImageAttributes())
            {
                attributes.SetColorMatrix(tint);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(Image, bounds, 0, 0, Image.Width, Image.Height, GraphicsUnit.Pixel, attributes);
            }
        }
    }

    internal class SettingsCombo : ComboBox
    {
        private SettingsTheme theme;
        private bool hovered;
        private int selectedOnOpen = -1;

        internal SettingsTheme Theme
        {
            get { return theme; }
            set
            {
                theme = value;
                SetStyle(ControlStyles.UserPaint, theme != null && !theme.HighContrast);
                Invalidate();
            }
        }

        internal SettingsCombo()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            DropDownStyle = ComboBoxStyle.DropDownList;
            ItemHeight = 28;
        }

        protected override void OnDrawItem(DrawItemEventArgs args)
        {
            if (args.Index < 0 || Theme == null)
                return;
            bool editing = (args.State & DrawItemState.ComboBoxEdit) != 0;
            if (editing && !Theme.HighContrast)
                return;
            bool highlighted = (args.State & DrawItemState.Selected) != 0;
            bool chosen = !editing && args.Index == selectedOnOpen;
            Color fill = Theme.HighContrast && highlighted ? SystemColors.Highlight : editing ? Theme.ControlFill : Theme.Popup;
            Color text = highlighted && Theme.HighContrast ? SystemColors.HighlightText : Theme.Text;
            using (var brush = new SolidBrush(fill))
                args.Graphics.FillRectangle(brush, args.Bounds);
            int inset = LogicalToDeviceUnits(4);
            if (!editing && !Theme.HighContrast && (highlighted || chosen))
            {
                Rectangle highlight = Rectangle.Inflate(args.Bounds, -inset, -LogicalToDeviceUnits(2));
                Color rowFill = chosen ? Theme.Selection : SettingsTheme.Blend(Theme.Popup, Theme.Text, 0.055F);
                SettingsTheme.PaintRounded(args.Graphics, highlight, LogicalToDeviceUnits(5), rowFill, Color.Transparent);
                if (chosen)
                {
                    int marker = LogicalToDeviceUnits(2), height = LogicalToDeviceUnits(12);
                    var indicator = new Rectangle(highlight.Left + LogicalToDeviceUnits(2), args.Bounds.Top + (args.Bounds.Height - height) / 2, marker, height);
                    Color ink = SettingsTheme.Blend(rowFill, Theme.Accent, 0.7F);
                    SettingsTheme.PaintRounded(args.Graphics, indicator, marker / 2, ink, Color.Transparent);
                }
            }
            Rectangle bounds = Rectangle.Inflate(args.Bounds, -LogicalToDeviceUnits(editing ? 10 : 15), 0);
            TextRenderer.DrawText(args.Graphics, GetItemText(Items[args.Index]), Font, bounds, text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (highlighted && Theme.HighContrast)
                args.DrawFocusRectangle();
        }

        protected override void OnDropDown(EventArgs args)
        {
            // The native list moves its tentative selection while the pointer crosses items.
            selectedOnOpen = SelectedIndex;
            hovered = false;
            RoundDropDown();
            base.OnDropDown(args);
            Invalidate();
        }

        protected override void OnDropDownClosed(EventArgs args)
        {
            base.OnDropDownClosed(args);
            // The list can take mouse capture without sending a leave event to the field.
            hovered = ClientRectangle.Contains(PointToClient(MousePosition));
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs args)
        {
            base.OnMouseEnter(args);
            SetHovered(true);
        }

        protected override void OnMouseLeave(EventArgs args)
        {
            base.OnMouseLeave(args);
            SetHovered(false);
        }

        protected override void OnMouseMove(MouseEventArgs args)
        {
            base.OnMouseMove(args);
            SetHovered(ClientRectangle.Contains(args.Location));
        }

        private void SetHovered(bool value)
        {
            if (hovered == value)
                return;
            hovered = value;
            Invalidate();
        }

        protected override void OnSelectedIndexChanged(EventArgs args)
        {
            base.OnSelectedIndexChanged(args);
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs args)
        {
            base.OnGotFocus(args);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs args)
        {
            base.OnLostFocus(args);
            Invalidate();
        }

        private void RoundDropDown()
        {
            if (Theme == null)
                return;

            var info = new ComboBoxInfo { Size = Marshal.SizeOf(typeof(ComboBoxInfo)) };
            Native.Rect bounds;
            if (!GetComboBoxInfo(Handle, ref info) || !Native.GetWindowRect(info.List, out bounds))
                return;
            if (Theme.HighContrast)
            {
                Native.SetWindowRgn(info.List, IntPtr.Zero, false);
                return;
            }

            // Prepare the hidden list before Windows takes its slide-open snapshot.
            var origin = Point.Empty;
            if (!ClientToScreen(info.List, ref origin))
                return;
            int leftInset = origin.X - bounds.Left, topInset = origin.Y - bounds.Top;
            int diameter = LogicalToDeviceUnits(12);
            IntPtr region = Native.CreateRoundRectRgn(leftInset, topInset, bounds.Right - bounds.Left - leftInset,
                bounds.Bottom - bounds.Top - topInset, diameter, diameter);
            if (region != IntPtr.Zero && Native.SetWindowRgn(info.List, region, false) == 0)
                Native.DeleteObject(region);
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            if (Theme == null || Theme.HighContrast)
            {
                base.OnPaint(args);
                return;
            }

            Graphics graphics = args.Graphics;
            graphics.Clear(Parent == null ? Theme.Canvas : Parent.BackColor);
            bool open = DroppedDown;
            Color fill = Enabled && (hovered || open) ? SettingsTheme.Blend(Theme.ControlFill, Theme.Text, 0.055F) : Theme.ControlFill;
            SettingsTheme.PaintRounded(graphics, Rectangle.Inflate(ClientRectangle, -1, -1), LogicalToDeviceUnits(5), fill, Color.Transparent);
            Color color = Enabled ? Theme.Text : Theme.Disabled;
            Rectangle text = new Rectangle(LogicalToDeviceUnits(10), 0, Math.Max(0, Width - LogicalToDeviceUnits(34)), Height);
            TextRenderer.DrawText(graphics, Text, Font, text, color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            int x = Width - LogicalToDeviceUnits(15), y = Height / 2;
            int halfWidth = LogicalToDeviceUnits(4), halfHeight = LogicalToDeviceUnits(2);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(color, LogicalToDeviceUnits(1)))
                graphics.DrawLines(pen, new[] { new Point(x - halfWidth, y - halfHeight), new Point(x, y + halfHeight), new Point(x + halfWidth, y - halfHeight) });
            if (Focused && ShowFocusCues && !open)
                ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(ClientRectangle, -4, -4), color, fill);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ComboBoxInfo
        {
            internal int Size;
            internal Native.Rect Item, Button;
            internal uint ButtonState;
            internal IntPtr Combo, Edit, List;
        }

        [DllImport("user32.dll")]
        private static extern bool GetComboBoxInfo(IntPtr window, ref ComboBoxInfo info);

        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr window, ref Point point);
    }

    internal sealed class LanguageSelector : SettingsCombo
    {
        private bool updating;

        internal LanguageSelector()
        {
            Name = "LanguageSelector";
            ApplyLanguage();
        }

        internal void ApplyLanguage()
        {
            updating = true;
            BeginUpdate();
            try
            {
                AccessibleName = UiText.Get(TextId.Language);
                Items.Clear();
                Items.AddRange(new object[] { UiText.Get(TextId.WindowsDefault), "Русский", "English" });
                SelectedIndex = (int)UiText.Preference;
            }
            finally
            {
                EndUpdate();
                updating = false;
            }
        }

        protected override void OnSelectedIndexChanged(EventArgs args)
        {
            base.OnSelectedIndexChanged(args);
            if (!updating && SelectedIndex >= 0)
                UiText.SetLanguage((UiLanguage)SelectedIndex);
        }
    }
}
