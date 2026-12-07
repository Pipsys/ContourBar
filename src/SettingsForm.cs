using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ContourBar
{
    internal sealed class SettingsForm : Form
    {
        private const string GitHubUrl = "https://github.com/Pipsys/ContourBar";
        private static readonly KeyValuePair<TaskbarBackdrop, TextId>[] BackdropOptions =
        {
            new KeyValuePair<TaskbarBackdrop, TextId>(TaskbarBackdrop.System, TextId.SystemBackdrop),
            new KeyValuePair<TaskbarBackdrop, TextId>(TaskbarBackdrop.Opaque, TextId.Opaque),
            new KeyValuePair<TaskbarBackdrop, TextId>(TaskbarBackdrop.Clear, TextId.Clear),
            new KeyValuePair<TaskbarBackdrop, TextId>(TaskbarBackdrop.Translucent, TextId.Translucent),
            new KeyValuePair<TaskbarBackdrop, TextId>(TaskbarBackdrop.Blur, TextId.Blur),
            new KeyValuePair<TaskbarBackdrop, TextId>(TaskbarBackdrop.Acrylic, TextId.Acrylic)
        };
        private readonly Font bodyFont;
        private readonly Font headingFont;
        private readonly Font sectionFont;
        private readonly Bitmap logo;
        private readonly Bitmap gitHubMark;
        private readonly ToolTip headerTips = new ToolTip();
        private readonly SettingsSwitch enabledToggle;
        private readonly SettingsSwitch startupToggle;
        private readonly SettingsSwitch standardShapeToggle;
        private readonly SettingsSwitch maximizedToggle;
        private readonly SettingsSlider radiusSlider;
        private readonly Label radiusLabel;
        private readonly Label radiusValue;
        private readonly SettingsSlider heightSlider;
        private readonly Label shapeHeading;
        private readonly Label heightLabel;
        private readonly Label heightValue;
        private readonly Label backdropLabel;
        private readonly SettingsCombo backdropSelector;
        private readonly Label languageLabel;
        private readonly LanguageSelector languageSelector;
        private readonly TableLayoutPanel backdropContent;
        private readonly TableLayoutPanel layout;
        private readonly RowStyle backdropCardRow;
        private readonly List<TableLayoutPanel> surfaces = new List<TableLayoutPanel>();
        private readonly List<Panel> cardFrames = new List<Panel>();
        private readonly RowStyle backdropStatusRow;
        private readonly Label backdropStatus;
        private readonly SettingsButton resetButton;
        private readonly SettingsButton closeButton;
        private readonly SettingsButton gitHubButton;
        private SettingsTheme theme;
        private TextId backdropMessage;
        private bool updating;

        internal SettingsForm(int radius, int height, TaskbarBackdrop backdrop, bool enabled, bool standardShape, bool startWithWindows, bool normalWhenMaximized,
            Action<int> changeRadius, Action<int> changeHeight, Action<TaskbarBackdrop> changeBackdrop,
            Action<bool> changeEnabled, Action<bool> changeStandardShape, Func<bool, bool> changeStartup, Action<bool> changeMaximized)
        {
            SuspendLayout();
            DoubleBuffered = true;

            bodyFont = new Font("Segoe UI", 10F);
            headingFont = new Font(bodyFont.FontFamily, 20F, FontStyle.Bold);
            sectionFont = new Font(bodyFont.FontFamily, 10F, FontStyle.Bold);
            Font = bodyFont;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Icon = Program.AppIcon;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            ClientSize = new Size(590, 598);
            MinimumSize = SizeFromClientSize(ClientSize);

            layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(22, 14, 22, 14),
                ColumnCount = 1,
                RowCount = 7
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 106F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 200F));
            backdropCardRow = new RowStyle(SizeType.Absolute, 58F);
            layout.RowStyles.Add(backdropCardRow);
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            Controls.Add(layout);

            var header = new TableLayoutPanel
            {
                ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 9)
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 57F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 38F));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            using (Stream image = typeof(SettingsForm).Assembly.GetManifestResourceStream("ContourBar.Logo"))
            using (var source = new Bitmap(image))
                logo = new Bitmap(source);
            var logoView = new PictureBox
            {
                Image = logo, Size = new Size(49, 49), SizeMode = PictureBoxSizeMode.Zoom,
                Margin = Padding.Empty, Anchor = AnchorStyles.Left
            };
            header.Controls.Add(logoView, 0, 0);
            header.Controls.Add(new Label { Text = "ContourBar", Font = headingFont, Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 4), TextAlign = ContentAlignment.MiddleLeft }, 1, 0);
            using (Stream image = typeof(SettingsForm).Assembly.GetManifestResourceStream("ContourBar.GitHubMark"))
            using (var source = new Bitmap(image))
                gitHubMark = new Bitmap(source);
            gitHubButton = new SettingsButton
            {
                Name = "GitHubButton", AccessibleName = "GitHub", Image = gitHubMark,
                Size = new Size(34, 34), Anchor = AnchorStyles.Right, Margin = Padding.Empty, FlatStyle = FlatStyle.Flat
            };
            gitHubButton.Click += (sender, args) => OpenGitHub();
            header.Controls.Add(gitHubButton, 2, 0);
            layout.Controls.Add(header, 0, 0);

            TableLayoutPanel general = AddCard(1, 2);
            general.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            general.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            enabledToggle = new SettingsSwitch
            {
                Name = "EnabledToggle",
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                UseVisualStyleBackColor = true,
                TabIndex = 0
            };
            TableLayoutPanel generalRow = CreateSettingRow(SettingGlyph.Taskbar, 0);
            generalRow.Controls.Add(enabledToggle, 1, 0);
            generalRow.SetColumnSpan(enabledToggle, 2);
            general.Controls.Add(generalRow, 0, 0);

            startupToggle = new SettingsSwitch
            {
                Name = "StartWithWindowsToggle",
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                Checked = startWithWindows,
                UseVisualStyleBackColor = true
            };
            TableLayoutPanel startupRow = CreateSettingRow(SettingGlyph.Startup, 1, divider: true);
            startupRow.Controls.Add(startupToggle, 1, 0);
            startupRow.SetColumnSpan(startupToggle, 2);
            general.Controls.Add(startupRow, 0, 1);

            shapeHeading = new Label { Font = sectionFont, Dock = DockStyle.Fill,
                Margin = new Padding(2, 0, 0, 0), TextAlign = ContentAlignment.TopLeft };
            layout.Controls.Add(shapeHeading, 0, 2);
            TableLayoutPanel shape = AddCard(3, 4);
            for (int row = 0; row < shape.RowCount; row++)
                shape.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / shape.RowCount));
            standardShapeToggle = new SettingsSwitch
            {
                Name = "StandardShapeToggle",
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                UseVisualStyleBackColor = true,
                TabIndex = 1
            };
            TableLayoutPanel standardRow = CreateSettingRow(SettingGlyph.Window, 1);
            standardRow.Controls.Add(standardShapeToggle, 1, 0);
            standardRow.SetColumnSpan(standardShapeToggle, 2);
            shape.Controls.Add(standardRow, 0, 0);

            radiusSlider = AddSlider(shape, 1, SettingGlyph.Corner, "Radius", 0, UserSettings.MaxRadius,
                4, 2, out radiusLabel, out radiusValue);
            heightSlider = AddSlider(shape, 2, SettingGlyph.Height, "Height", UserSettings.MinHeight,
                UserSettings.MaxHeight, 4, 3, out heightLabel, out heightValue);

            maximizedToggle = new SettingsSwitch
            {
                Name = "NormalWhenMaximizedToggle", Dock = DockStyle.Fill, Margin = Padding.Empty,
                Checked = normalWhenMaximized, UseVisualStyleBackColor = true
            };
            TableLayoutPanel maximizedRow = CreateSettingRow(SettingGlyph.Window, 4, divider: true);
            maximizedRow.Controls.Add(maximizedToggle, 1, 0);
            maximizedRow.SetColumnSpan(maximizedToggle, 2);
            shape.Controls.Add(maximizedRow, 0, 3);

            backdropContent = AddCard(4, 2);
            backdropContent.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            backdropStatusRow = new RowStyle(SizeType.Absolute, 0F);
            backdropContent.RowStyles.Add(backdropStatusRow);
            TableLayoutPanel backdropRow = CreateSettingRow(SettingGlyph.Backdrop, 4);
            backdropContent.Controls.Add(backdropRow, 0, 0);

            backdropLabel = new Label
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft
            };
            backdropSelector = new SettingsCombo
            {
                Name = "BackdropSelector",
                DropDownStyle = ComboBoxStyle.DropDownList,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = Padding.Empty,
                TabIndex = 0
            };
            backdropRow.Controls.Add(backdropLabel, 1, 0);
            backdropRow.Controls.Add(backdropSelector, 2, 0);

            backdropStatus = new Label
            {
                Name = "BackdropStatus",
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                TextAlign = ContentAlignment.TopLeft,
                UseMnemonic = false,
                Visible = false
            };
            backdropContent.Controls.Add(backdropStatus, 0, 1);
            backdropContent.SizeChanged += (sender, args) => ResizeBackdropStatus();

            TableLayoutPanel languageCard = AddCard(5, 1);
            languageCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            TableLayoutPanel languageRow = CreateSettingRow(SettingGlyph.Language, 5);
            languageLabel = new Label { Dock = DockStyle.Fill,
                Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft };
            languageSelector = new LanguageSelector { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = Padding.Empty };
            languageRow.Controls.Add(languageLabel, 1, 0);
            languageRow.Controls.Add(languageSelector, 2, 0);
            languageCard.Controls.Add(languageRow, 0, 0);

            var actions = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                Padding = new Padding(0, 8, 0, 0),
                TabIndex = 1
            };
            layout.Controls.Add(actions, 0, 6);

            closeButton = new SettingsButton
            {
                Name = "CloseSettings",
                Size = new Size(94, 36),
                Margin = Padding.Empty,
                FlatStyle = FlatStyle.Flat,
                Primary = true,
                TabIndex = 1
            };
            resetButton = new SettingsButton
            {
                Name = "ResetSettings",
                Size = new Size(133, 36),
                Margin = new Padding(0, 0, 8, 0),
                FlatStyle = FlatStyle.Flat,
                TabIndex = 0
            };
            actions.Controls.Add(closeButton);
            actions.Controls.Add(resetButton);
            CancelButton = closeButton;

            closeButton.Click += (sender, args) => Close();
            resetButton.Click += (sender, args) =>
            {
                radiusSlider.Value = UserSettings.DefaultRadius;
                heightSlider.Value = UserSettings.DefaultHeight;
                backdropSelector.SelectedIndex = 0;
                standardShapeToggle.Checked = false;
                maximizedToggle.Checked = false;
            };
            enabledToggle.CheckedChanged += (sender, args) =>
            {
                RefreshControls();
                if (!updating)
                    changeEnabled(enabledToggle.Checked);
            };
            startupToggle.CheckedChanged += (sender, args) =>
            {
                if (updating || changeStartup(startupToggle.Checked))
                    return;
                updating = true;
                try { startupToggle.Checked = !startupToggle.Checked; }
                finally { updating = false; }
                MessageBox.Show(this, UiText.Get(TextId.StartupFailed), "ContourBar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            standardShapeToggle.CheckedChanged += (sender, args) =>
            {
                RefreshControls();
                if (!updating)
                    changeStandardShape(standardShapeToggle.Checked);
            };
            maximizedToggle.CheckedChanged += (sender, args) =>
            {
                RefreshControls();
                if (!updating)
                    changeMaximized(maximizedToggle.Checked);
            };
            radiusSlider.ValueChanged += (sender, args) =>
            {
                RefreshControls();
                if (!updating)
                    changeRadius(radiusSlider.Value);
            };
            heightSlider.ValueChanged += (sender, args) =>
            {
                RefreshControls();
                if (!updating)
                    changeHeight(heightSlider.Value);
            };
            backdropSelector.SelectedIndexChanged += (sender, args) =>
            {
                RefreshControls();
                if (!updating && backdropSelector.SelectedIndex >= 0)
                    changeBackdrop(BackdropOptions[backdropSelector.SelectedIndex].Key);
            };

            ApplyTheme();
            ApplyLanguage();
            UpdateSettings(radius, height, backdrop, enabled, standardShape);
            UiText.LanguageChanged += ApplyLanguage;
            ResumeLayout(true);
        }

        private TableLayoutPanel CreateSettingRow(SettingGlyph glyph, int tabIndex, int rightWidth = 190, bool divider = false)
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty,
                ColumnCount = 3, RowCount = 1, TabIndex = tabIndex };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34F));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, rightWidth));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            row.Controls.Add(new SettingGlyphView(glyph) { Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 0);
            if (divider)
            {
                row.Paint += (sender, args) =>
                {
                    if (theme == null)
                        return;
                    using (var pen = new Pen(theme.Border))
                        args.Graphics.DrawLine(pen, 0, 0, row.ClientSize.Width, 0);
                };
                row.Padding = new Padding(0, 1, 0, 0);
            }
            return row;
        }

        private TableLayoutPanel AddCard(int row, int rows)
        {
            var frame = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(15, 4, 15, 4) };
            var content = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 1, RowCount = rows };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            frame.Paint += (sender, args) =>
            {
                if (theme != null)
                    SettingsTheme.PaintRounded(args.Graphics, Rectangle.Inflate(frame.ClientRectangle, -1, -1),
                        LogicalToDeviceUnits(8), theme.Surface, theme.Border);
            };
            frame.Controls.Add(content);
            layout.Controls.Add(frame, 0, row);
            surfaces.Add(content);
            cardFrames.Add(frame);
            return content;
        }

        private sealed class CardPanel : Panel
        {
            internal CardPanel()
            {
                // Repaint the old rounded edge as well as the area exposed by the new bounds.
                SetStyle(ControlStyles.ResizeRedraw, true);
                DoubleBuffered = true;
            }
        }

        private SettingsSlider AddSlider(TableLayoutPanel content, int row, SettingGlyph glyph, string name,
            int minimum, int maximum, int largeChange, int tabIndex, out Label label, out Label value)
        {
            TableLayoutPanel setting = CreateSettingRow(glyph, tabIndex, 227, true);
            content.Controls.Add(setting, 0, row);
            var controls = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                ColumnCount = 2,
                RowCount = 1
            };
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 51F));
            controls.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            setting.Controls.Add(controls, 2, 0);

            label = new Label
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft
            };
            value = new Label
            {
                Name = name + "Value",
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleRight
            };
            setting.Controls.Add(label, 1, 0);
            controls.Controls.Add(value, 1, 0);

            var slider = new SettingsSlider
            {
                Name = name + "Slider",
                Minimum = minimum,
                Maximum = maximum,
                SmallChange = 1,
                LargeChange = largeChange,
                TickStyle = TickStyle.None,
                AutoSize = false,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Height = 32,
                Margin = Padding.Empty,
                TabIndex = 0
            };
            controls.Controls.Add(slider, 0, 0);
            return slider;
        }

        internal void UpdateSettings(int radius, int height, TaskbarBackdrop backdrop, bool enabled, bool standardShape)
        {
            updating = true;
            try
            {
                enabledToggle.Checked = enabled;
                standardShapeToggle.Checked = standardShape;
                radiusSlider.Value = Math.Max(radiusSlider.Minimum, Math.Min(radius, radiusSlider.Maximum));
                heightSlider.Value = Math.Max(heightSlider.Minimum, Math.Min(height, heightSlider.Maximum));
                backdropSelector.SelectedIndex = Math.Max(0, Array.FindIndex(BackdropOptions, option => option.Key == backdrop));
                RefreshControls();
            }
            finally
            {
                updating = false;
            }
        }

        internal void SetBackdropStatus(TextId message)
        {
            backdropMessage = message;
            string text = UiText.Get(message);
            if (backdropStatus.Text == text)
                return;

            backdropStatus.Text = text;
            backdropStatus.Visible = text.Length != 0;
            ResizeBackdropStatus();
        }

        private void ResizeBackdropStatus()
        {
            int rowHeight = 0;
            if (backdropStatus.Text.Length != 0)
            {
                int width = backdropContent.ClientSize.Width;
                if (width <= 0)
                    return;

                rowHeight = TextRenderer.MeasureText(backdropStatus.Text, backdropStatus.Font,
                    new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 2;
            }

            int change = rowHeight - (int)Math.Round(backdropStatusRow.Height);
            if (change == 0)
                return;

            int height = Height + change;
            backdropStatusRow.Height = rowHeight;
            backdropCardRow.Height += change;
            MinimumSize = new Size(MinimumSize.Width, MinimumSize.Height + change);
            Height = Math.Max(height, MinimumSize.Height);
        }

        private void RefreshControls()
        {
            radiusValue.Text = string.Format(UiText.Get(TextId.Pixels), radiusSlider.Value);
            heightValue.Text = string.Format(UiText.Get(TextId.Pixels), heightSlider.Value);
            standardShapeToggle.Enabled = enabledToggle.Checked;
            maximizedToggle.Enabled = enabledToggle.Checked;
            bool compactControlsEnabled = enabledToggle.Checked && !standardShapeToggle.Checked;
            RefreshGeometryColors(compactControlsEnabled);
            radiusSlider.Enabled = compactControlsEnabled;
            heightSlider.Enabled = compactControlsEnabled;
            backdropLabel.Enabled = enabledToggle.Checked;
            backdropSelector.Enabled = enabledToggle.Checked;
            resetButton.Enabled = enabledToggle.Checked &&
                (radiusSlider.Value != UserSettings.DefaultRadius || heightSlider.Value != UserSettings.DefaultHeight ||
                 backdropSelector.SelectedIndex > 0 || standardShapeToggle.Checked || maximizedToggle.Checked);
        }

        private void RefreshGeometryColors(bool enabled)
        {
            if (theme == null)
                return;
            radiusLabel.ForeColor = heightLabel.ForeColor = enabled ? theme.Text : theme.Disabled;
            radiusValue.ForeColor = heightValue.ForeColor = enabled ? theme.Secondary : theme.Disabled;
        }

        private void ApplyTheme()
        {
            theme = SettingsTheme.Read();
            BackColor = theme.Canvas;
            ForeColor = theme.Text;
            backdropStatus.ForeColor = theme.Secondary;
            RefreshGeometryColors(enabledToggle.Checked && !standardShapeToggle.Checked);
            foreach (Panel frame in cardFrames)
                frame.BackColor = theme.Canvas;
            foreach (TableLayoutPanel surface in surfaces)
                surface.BackColor = theme.Surface;
            enabledToggle.Theme = startupToggle.Theme = standardShapeToggle.Theme = maximizedToggle.Theme = theme;
            radiusSlider.Theme = heightSlider.Theme = theme;
            backdropSelector.Theme = languageSelector.Theme = theme;
            backdropSelector.BackColor = languageSelector.BackColor = theme.Popup;
            backdropSelector.ForeColor = languageSelector.ForeColor = theme.Text;
            StyleButton(resetButton);
            StyleButton(closeButton);
            StyleButton(gitHubButton);
            if (IsHandleCreated)
                theme.ApplyWindowFrame(Handle);
            Invalidate(true);
        }

        private void ApplyLanguage()
        {
            updating = true;
            SuspendLayout();
            backdropSelector.BeginUpdate();
            try
            {
                Text = UiText.Get(TextId.SettingsTitle);
                headerTips.SetToolTip(gitHubButton, UiText.Get(TextId.GitHubTip));
                enabledToggle.Text = UiText.Get(TextId.EnableAppearance);
                enabledToggle.AccessibleName = UiText.Get(TextId.Appearance);
                startupToggle.AccessibleName = startupToggle.Text = UiText.Get(TextId.StartWithWindows);
                shapeHeading.Text = UiText.Get(TextId.Shape);
                standardShapeToggle.Text = UiText.Get(TextId.StandardShape);
                maximizedToggle.AccessibleName = maximizedToggle.Text = UiText.Get(TextId.NormalWhenMaximized);
                radiusSlider.AccessibleName = radiusLabel.Text = UiText.Get(TextId.Radius);
                heightSlider.AccessibleName = heightLabel.Text = UiText.Get(TextId.Height);
                backdropSelector.AccessibleName = backdropLabel.Text = UiText.Get(TextId.Backdrop);
                languageLabel.Text = UiText.Get(TextId.Language);
                languageSelector.ApplyLanguage();
                closeButton.Text = UiText.Get(TextId.Close);
                resetButton.Text = UiText.Get(TextId.Reset);
                int index = Math.Max(0, backdropSelector.SelectedIndex);
                backdropSelector.Items.Clear();
                foreach (var option in BackdropOptions)
                    backdropSelector.Items.Add(UiText.Get(option.Value));
                backdropSelector.SelectedIndex = index;
                SetBackdropStatus(backdropMessage);
                RefreshControls();
            }
            finally
            {
                backdropSelector.EndUpdate();
                updating = false;
                ResumeLayout(true);
            }
            Invalidate(true);
        }

        private void OpenGitHub()
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(GitHubUrl) { UseShellExecute = true })) { }
            }
            catch (Win32Exception)
            {
                MessageBox.Show(this, UiText.Get(TextId.GitHubUnavailable), "ContourBar", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void StyleButton(SettingsButton button)
        {
            button.Theme = theme;
            button.BackColor = button.Primary ? theme.Accent : theme.Surface;
            button.ForeColor = button.Primary ? theme.OnAccent : theme.Text;
            button.FlatAppearance.BorderColor = button.Primary ? theme.Accent : theme.StrongBorder;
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
            const int SystemColorChange = 0x0015, SettingChange = 0x001A, ThemeChanged = 0x031A;
            if (theme != null && !IsDisposed && (message.Msg == SystemColorChange || message.Msg == SettingChange || message.Msg == ThemeChanged))
                BeginInvoke((MethodInvoker)(() => { if (!IsDisposed) ApplyTheme(); }));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                UiText.LanguageChanged -= ApplyLanguage;
            base.Dispose(disposing);
            if (disposing)
            {
                headerTips.Dispose();
                gitHubMark.Dispose();
                logo.Dispose();
                sectionFont.Dispose();
                headingFont.Dispose();
                bodyFont.Dispose();
            }
        }
    }
}
