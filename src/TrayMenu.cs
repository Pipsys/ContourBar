using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ContourBar
{
    internal sealed class TrayMenu : ContextMenuStrip
    {
        private readonly Action openSettings, exit;
        private readonly Action<bool> setAppearance;
        private Font menuFont;
        private ToolStripMenuItem appearance;
        private bool appearanceEnabled = true;

        internal TrayMenu(Action openSettings, Action exit, Action<bool> setAppearance)
        {
            this.openSettings = openSettings;
            this.exit = exit;
            this.setAppearance = setAppearance;
        }

        internal void SetAppearance(bool enabled)
        {
            appearanceEnabled = enabled;
            if (appearance != null)
                appearance.Checked = enabled;
        }

        private void CreateItems()
        {
            menuFont = new Font("Segoe UI", 10F);
            Font = menuFont;
            AutoSize = false;
            ShowCheckMargin = false;
            ShowImageMargin = false;
            Items.Add(new MenuAction(TextId.SettingsMenu, Glyph.Settings, openSettings));
            appearance = new MenuAction(TextId.Appearance, Glyph.Appearance, null)
            {
                CheckOnClick = true,
                Checked = appearanceEnabled
            };
            appearance.Click += (sender, args) => setAppearance(appearance.Checked);
            Items.Add(appearance);
            Items.Add(new ToolStripSeparator());
            Items.Add(new MenuAction(TextId.Exit, Glyph.Exit, exit));
        }

        protected override void OnOpening(CancelEventArgs args)
        {
            if (appearance == null)
            {
                CreateItems();
                args.Cancel = false;
            }
            SettingsTheme theme = SettingsTheme.Read();
            BackColor = theme.Canvas;
            ForeColor = theme.Text;
            Renderer = new MenuRenderer(theme);
            int inset = LogicalToDeviceUnits(5);
            int width = LogicalToDeviceUnits(262), rowHeight = LogicalToDeviceUnits(37);
            Padding = new Padding(inset);
            int height = Padding.Vertical;
            foreach (ToolStripItem item in Items)
            {
                item.Margin = Padding.Empty;
                item.ForeColor = theme.Text;
                var action = item as MenuAction;
                if (action != null)
                    action.Text = UiText.Get(action.Caption);
                if (!(item is ToolStripSeparator))
                {
                    item.AutoSize = false;
                    item.Size = new Size(width, rowHeight);
                }
                height += item.Height;
            }
            Size = new Size(width + Padding.Horizontal, height);
            base.OnOpening(args);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && menuFont != null)
                menuFont.Dispose();
        }

        private enum Glyph { Settings, Appearance, Exit }

        private sealed class MenuAction : ToolStripMenuItem
        {
            internal readonly TextId Caption;
            internal readonly Glyph Icon;

            internal MenuAction(TextId caption, Glyph icon, Action run) : base(UiText.Get(caption))
            {
                Caption = caption;
                Icon = icon;
                if (run != null)
                    Click += (sender, args) => run();
            }
        }

        private sealed class MenuRenderer : ToolStripRenderer
        {
            private readonly SettingsTheme theme;

            internal MenuRenderer(SettingsTheme theme)
            {
                this.theme = theme;
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs args)
            {
                using (var brush = new SolidBrush(theme.Canvas))
                    args.Graphics.FillRectangle(brush, args.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs args)
            {
                ControlPaint.DrawBorder(args.Graphics, args.ToolStrip.ClientRectangle,
                    theme.HighContrast ? theme.StrongBorder : theme.Border, ButtonBorderStyle.Solid);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs args)
            {
                if (!args.Item.Selected && !args.Item.Pressed)
                    return;

                var bounds = new Rectangle(Point.Empty, args.Item.Size);
                SettingsTheme.PaintRounded(args.Graphics, Rectangle.Inflate(bounds, -1, -1),
                    args.ToolStrip.LogicalToDeviceUnits(5), theme.Hover, Color.Transparent);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs args)
            {
                int inset = args.ToolStrip.LogicalToDeviceUnits(9);
                int y = args.Item.Height / 2;
                using (var pen = new Pen(theme.Border))
                    args.Graphics.DrawLine(pen, inset, y, args.Item.Width - inset, y);
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs args)
            {
                var action = (MenuAction)args.Item;
                Control menu = action.Owner;
                Color color = !action.Enabled ? theme.Disabled : action.Selected && theme.HighContrast
                    ? SystemColors.HighlightText : theme.Text;
                int left = menu.LogicalToDeviceUnits(37);
                int right = menu.LogicalToDeviceUnits(action.Icon == Glyph.Appearance ? 51 : 11);
                var text = new Rectangle(left, 0, action.Width - left - right, action.Height);
                TextRenderer.DrawText(args.Graphics, args.Text, args.TextFont, text, color,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                PaintGlyph(args.Graphics, action, color);
                if (action.Icon == Glyph.Appearance)
                    PaintSwitch(args.Graphics, action, menu);
            }

            private static void PaintGlyph(Graphics graphics, MenuAction action, Color color)
            {
                Control menu = action.Owner;
                float scale = menu.LogicalToDeviceUnits(16) / 16F;
                GraphicsState state = graphics.Save();
                graphics.TranslateTransform(menu.LogicalToDeviceUnits(11), (action.Height - 16 * scale) / 2F);
                graphics.ScaleTransform(scale, scale);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(color, 1.25F))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    switch (action.Icon)
                    {
                        case Glyph.Settings:
                            graphics.DrawLine(pen, 2, 4, 14, 4);
                            graphics.DrawLine(pen, 2, 8, 14, 8);
                            graphics.DrawLine(pen, 2, 12, 14, 12);
                            graphics.DrawLine(pen, 5, 2.5F, 5, 5.5F);
                            graphics.DrawLine(pen, 10.5F, 6.5F, 10.5F, 9.5F);
                            graphics.DrawLine(pen, 7, 10.5F, 7, 13.5F);
                            break;
                        case Glyph.Appearance:
                            graphics.DrawRectangle(pen, 1.5F, 3, 13, 10);
                            graphics.DrawLine(pen, 1.5F, 10, 14.5F, 10);
                            break;
                        case Glyph.Exit:
                            graphics.DrawLines(pen, new[] { new Point(8, 2), new Point(3, 2), new Point(3, 14), new Point(8, 14) });
                            graphics.DrawLine(pen, 7, 8, 14, 8);
                            graphics.DrawLines(pen, new[] { new Point(11, 5), new Point(14, 8), new Point(11, 11) });
                            break;
                    }
                }
                graphics.Restore(state);
            }

            private void PaintSwitch(Graphics graphics, MenuAction action, Control menu)
            {
                int height = menu.LogicalToDeviceUnits(16), width = menu.LogicalToDeviceUnits(32);
                int thumb = menu.LogicalToDeviceUnits(10), inset = (height - thumb) / 2;
                var track = new Rectangle(action.Width - width - menu.LogicalToDeviceUnits(11), (action.Height - height) / 2, width, height);
                Color fill = action.Checked ? theme.Accent : theme.Surface;
                SettingsTheme.PaintRounded(graphics, track, height / 2, fill,
                    action.Checked ? theme.Accent : theme.StrongBorder);
                var dot = new Rectangle(action.Checked ? track.Right - inset - thumb : track.Left + inset,
                    track.Top + inset, thumb, thumb);
                SettingsTheme.PaintRounded(graphics, dot, thumb / 2,
                    action.Checked ? theme.OnAccent : theme.Secondary, Color.Transparent);
            }
        }
    }
}
