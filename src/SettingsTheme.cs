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

        private SettingsTheme(bool dark, bool highContrast)
        {
            Dark = dark;
            HighContrast = highContrast;
            Canvas = Pick(0xF3F3F3, 0x202020, SystemColors.Control);
            Surface = Pick(0xFCFCFC, 0x2B2B2B, SystemColors.Window);
            Text = Pick(0x1B1B1B, 0xF5F5F5, SystemColors.WindowText);
            Secondary = Pick(0x555555, 0xC8C8C8, SystemColors.WindowText);
            Border = Pick(0xE3E3E3, 0x3A3A3A, SystemColors.WindowFrame);
            StrongBorder = Pick(0x777777, 0x969696, SystemColors.WindowFrame);
            Hover = Pick(0xEEEEEE, 0x3B3B3B, SystemColors.Highlight);
            Accent = Pick(0x005FB8, 0x60CDFF, SystemColors.Highlight);
            OnAccent = Pick(0xFFFFFF, 0x10232E, SystemColors.HighlightText);
            Disabled = Pick(0x717171, 0xA0A0A0, SystemColors.GrayText);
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
        internal SettingsTheme Theme { get; set; }
        internal bool Primary { get; set; }

        protected override void OnPaint(PaintEventArgs args)
        {
            if (Theme == null || (Theme.HighContrast && Image == null))
            {
                base.OnPaint(args);
                return;
            }

            bool hover = Enabled && ClientRectangle.Contains(PointToClient(MousePosition));
            Color fill = Primary ? Theme.Accent : Theme.Surface;
            if (hover)
                fill = Primary ? ControlPaint.Dark(Theme.Accent, 0.1F) : Theme.Hover;
            Color outline = Primary ? Theme.Accent : Enabled ? Theme.StrongBorder : Theme.Border;
            Color text = !Enabled ? Theme.Disabled : Primary ? Theme.OnAccent : Theme.Text;
            args.Graphics.Clear(Theme.Canvas);
            SettingsTheme.PaintRounded(args.Graphics, Rectangle.Inflate(ClientRectangle, -1, -1), LogicalToDeviceUnits(5), fill, outline);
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
        internal SettingsTheme Theme { get; set; }

        internal SettingsCombo()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            DropDownStyle = ComboBoxStyle.DropDownList;
        }

        protected override void OnDrawItem(DrawItemEventArgs args)
        {
            if (args.Index < 0 || Theme == null)
                return;
            bool selected = (args.State & DrawItemState.Selected) != 0;
            Color fill = selected ? Theme.HighContrast ? SystemColors.Highlight : Theme.Hover : Theme.Surface;
            Color text = selected && Theme.HighContrast ? SystemColors.HighlightText : Theme.Text;
            using (var brush = new SolidBrush(fill))
                args.Graphics.FillRectangle(brush, args.Bounds);
            Rectangle bounds = Rectangle.Inflate(args.Bounds, -LogicalToDeviceUnits(10), 0);
            TextRenderer.DrawText(args.Graphics, GetItemText(Items[args.Index]), Font, bounds, text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (selected && Theme.HighContrast)
                args.DrawFocusRectangle();
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            const int Paint = 0x000F;
            if (message.Msg != Paint || Theme == null || Theme.HighContrast)
                return;

            using (Graphics graphics = Graphics.FromHwnd(Handle))
            {
                graphics.Clear(Parent.BackColor);
                SettingsTheme.PaintRounded(graphics, Rectangle.Inflate(ClientRectangle, -1, -1), LogicalToDeviceUnits(5),
                    Theme.Surface, Focused ? Theme.Accent : Theme.StrongBorder);
                Color color = Enabled ? Theme.Text : Theme.Disabled;
                Rectangle text = new Rectangle(LogicalToDeviceUnits(10), 0, Math.Max(0, Width - LogicalToDeviceUnits(34)), Height);
                TextRenderer.DrawText(graphics, Text, Font, text, color,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                int x = Width - LogicalToDeviceUnits(15), y = Height / 2;
                int halfWidth = LogicalToDeviceUnits(4), halfHeight = LogicalToDeviceUnits(2);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(color, LogicalToDeviceUnits(1)))
                    graphics.DrawLines(pen, new[] { new Point(x - halfWidth, y - halfHeight), new Point(x, y + halfHeight), new Point(x + halfWidth, y - halfHeight) });
            }
        }
    }

    internal sealed class LanguageSelector : SettingsCombo
    {
        private bool updating;

        internal LanguageSelector()
        {
            Name = "LanguageSelector";
            ItemHeight = 25;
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
