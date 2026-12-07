using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace ContourBar
{
    internal sealed class WelcomeForm : Form
    {
        private readonly Font bodyFont = new Font("Segoe UI", 10F);
        private readonly Font headingFont = new Font("Segoe UI", 21F, FontStyle.Bold);
        private readonly Font featureFont = new Font("Segoe UI", 11F, FontStyle.Bold);
        private readonly Bitmap art;
        private readonly Label introHeading, description, languageLabel;
        private readonly WelcomeFeature shape, backdrop;
        private readonly SettingsButton continueButton, exitButton;
        private readonly LanguageSelector languageSelector;
        private SettingsTheme theme;

        internal WelcomeForm()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            Text = "ContourBar";
            Icon = Program.AppIcon;
            MaximizeBox = MinimizeBox = false;
            Font = bodyFont;
            ClientSize = new Size(600, 448);

            using (Stream resource = typeof(WelcomeForm).Assembly.GetManifestResourceStream("ContourBar.WelcomeArt"))
            using (var image = new Bitmap(resource))
                art = new Bitmap(image);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(24, 20, 24, 14), ColumnCount = 1, RowCount = 4
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 167));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 83));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 103));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(layout);

            var hero = new Panel
            {
                Name = "WelcomeIllustration", Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 14)
            };
            hero.Paint += (sender, args) => PaintHero(args.Graphics, hero.ClientRectangle);
            layout.Controls.Add(hero, 0, 0);

            var introduction = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
            introduction.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            introduction.RowStyles.Add(new RowStyle(SizeType.Absolute, 47));
            introduction.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            introHeading = new Label
            {
                Name = "WelcomeTitle", Font = headingFont,
                Dock = DockStyle.Fill, Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft
            };
            introduction.Controls.Add(introHeading, 0, 0);
            description = new Label
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty, TextAlign = ContentAlignment.TopLeft
            };
            introduction.Controls.Add(description, 0, 1);
            layout.Controls.Add(introduction, 0, 1);

            var features = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty };
            features.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            features.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            features.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shape = new WelcomeFeature(featureFont)
            {
                Margin = new Padding(0, 0, 6, 8)
            };
            backdrop = new WelcomeFeature(featureFont)
            {
                Margin = new Padding(6, 0, 0, 8)
            };
            features.Controls.Add(shape, 0, 0);
            features.Controls.Add(backdrop, 1, 0);
            layout.Controls.Add(features, 0, 2);

            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1 };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            var languageRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 8, 0, 8), ColumnCount = 2, RowCount = 1, TabIndex = 1
            };
            languageRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            languageRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150F));
            languageRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            languageLabel = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 12, 0) };
            languageSelector = new LanguageSelector { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = Padding.Empty };
            languageRow.Controls.Add(languageLabel, 0, 0);
            languageRow.Controls.Add(languageSelector, 1, 0);
            footer.Controls.Add(languageRow, 0, 0);

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 8, 0, 0),
                FlowDirection = FlowDirection.RightToLeft, WrapContents = false
            };
            continueButton = new SettingsButton
            {
                Name = "ContinueWelcome", Primary = true, Size = new Size(132, 38),
                DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, Margin = Padding.Empty, TabIndex = 0
            };
            exitButton = new SettingsButton
            {
                Name = "ExitWelcome", Size = new Size(92, 38), DialogResult = DialogResult.Cancel,
                FlatStyle = FlatStyle.Flat, Margin = new Padding(0, 0, 9, 0), TabIndex = 1
            };
            actions.Controls.Add(continueButton);
            actions.Controls.Add(exitButton);
            footer.Controls.Add(actions, 1, 0);
            layout.Controls.Add(footer, 0, 3);
            AcceptButton = continueButton;
            CancelButton = exitButton;
            ActiveControl = continueButton;

            ApplyTheme();
            ApplyLanguage();
            UiText.LanguageChanged += ApplyLanguage;
            ResumeLayout(true);
        }

        private void ApplyLanguage()
        {
            introHeading.Text = UiText.Get(TextId.Welcome);
            description.Text = UiText.Get(TextId.WelcomeDescription);
            shape.SetText(UiText.Get(TextId.Shape), UiText.Get(TextId.ShapeDescription));
            backdrop.SetText(UiText.Get(TextId.Backdrop), UiText.Get(TextId.BackdropDescription));
            languageLabel.Text = UiText.Get(TextId.Language);
            languageSelector.ApplyLanguage();
            continueButton.Text = UiText.Get(TextId.Continue);
            exitButton.Text = UiText.Get(TextId.Exit);
            Invalidate(true);
        }

        private void PaintHero(Graphics graphics, Rectangle bounds)
        {
            if (bounds.Width < 2 || bounds.Height < 2)
                return;
            float scale = Math.Max((float)bounds.Width / art.Width, (float)bounds.Height / art.Height);
            var imageBounds = new RectangleF((bounds.Width - art.Width * scale) / 2, (bounds.Height - art.Height * scale) / 2,
                art.Width * scale, art.Height * scale);
            GraphicsState state = graphics.Save();
            using (GraphicsPath mask = SettingsTheme.RoundedPath(bounds, LogicalToDeviceUnits(12)))
            {
                graphics.SetClip(mask);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(art, imageBounds);
            }
            graphics.Restore(state);
        }

        private void ApplyTheme()
        {
            theme = SettingsTheme.Read();
            BackColor = theme.Canvas;
            ForeColor = theme.Text;
            description.ForeColor = theme.Secondary;
            shape.ApplyTheme(theme);
            backdrop.ApplyTheme(theme);
            languageSelector.Theme = theme;
            languageSelector.BackColor = theme.Surface;
            languageSelector.ForeColor = theme.Text;
            continueButton.Theme = exitButton.Theme = theme;
            continueButton.BackColor = theme.Accent;
            continueButton.ForeColor = theme.OnAccent;
            exitButton.BackColor = theme.Surface;
            exitButton.ForeColor = theme.Text;
            if (IsHandleCreated)
                theme.ApplyWindowFrame(Handle);
            Invalidate(true);
        }

        protected override void OnHandleCreated(EventArgs args)
        {
            base.OnHandleCreated(args);
            if (theme != null)
                theme.ApplyWindowFrame(Handle);
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            const int SettingChange = 0x001A, SystemColorChange = 0x0015, ThemeChanged = 0x031A;
            if (theme != null && !IsDisposed && (message.Msg == SettingChange || message.Msg == SystemColorChange || message.Msg == ThemeChanged))
                BeginInvoke((MethodInvoker)(() => { if (!IsDisposed) ApplyTheme(); }));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                UiText.LanguageChanged -= ApplyLanguage;
            base.Dispose(disposing);
            if (disposing)
            {
                art.Dispose();
                featureFont.Dispose();
                headingFont.Dispose();
                bodyFont.Dispose();
            }
        }

        private sealed class WelcomeFeature : Panel
        {
            private readonly Label heading, text;
            private SettingsTheme theme;

            internal WelcomeFeature(Font headingFont)
            {
                Dock = DockStyle.Fill;
                Padding = new Padding(14, 11, 14, 9);
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                heading = new Label { Font = headingFont, Dock = DockStyle.Fill, Margin = Padding.Empty };
                text = new Label { Dock = DockStyle.Fill, Margin = Padding.Empty };
                layout.Controls.Add(heading, 0, 0);
                layout.Controls.Add(text, 0, 1);
                Controls.Add(layout);
            }

            internal void SetText(string title, string description)
            {
                heading.Text = title;
                text.Text = description;
            }

            internal void ApplyTheme(SettingsTheme value)
            {
                theme = value;
                BackColor = theme.Canvas;
                heading.ForeColor = theme.Text;
                text.ForeColor = theme.Secondary;
                Controls[0].BackColor = theme.Surface;
            }

            protected override void OnPaint(PaintEventArgs args)
            {
                base.OnPaint(args);
                if (theme != null)
                    SettingsTheme.PaintRounded(args.Graphics, Rectangle.Inflate(ClientRectangle, -1, -1), LogicalToDeviceUnits(10), theme.Surface, theme.Border);
            }
        }
    }
}
