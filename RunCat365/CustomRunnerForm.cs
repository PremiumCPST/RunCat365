// Copyright 2025 Takuto Nakamura
//
//    Licensed under the Apache License, Version 2.0 (the "License");
//    you may not use this file except in compliance with the License.
//    You may obtain a copy of the License at
//
//        http://www.apache.org/licenses/LICENSE-2.0
//
//    Unless required by applicable law or agreed to in writing, software
//    distributed under the License is distributed on an "AS IS" BASIS,
//    WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
//    See the License for the specific language governing permissions and
//    limitations under the License.

using RunCat365.Properties;
using System.Diagnostics;

namespace RunCat365
{
    internal class CustomRunnerForm : Form
    {
        private const int PREVIEW_INITIAL_INTERVAL_MS = 100;
        private const int PREVIEW_MIN_INTERVAL_MS = 20;
        private const int PREVIEW_BASE_RATE = 500;
        private const int RUNNER_NAME_MAX_LENGTH = 30;

        private readonly CustomRunnerRepository repository;
        private readonly Action<string> onCustomRunnerDeleted;
        private readonly Font bodyFont;
        private readonly Font headingFont;
        private readonly ContextMenuStrip frameMenu = new();
        private readonly ContextMenuRenderer frameMenuRenderer = new(Theme.Light);
        private readonly List<Label> secondaryLabels = [];
        private Palette palette = null!;
        private Panel separator = null!;
        private ListBox runnerListBox = null!;
        private TextBox nameTextBox = null!;
        private Label framesCaption = null!;
        private FlowLayoutPanel framePanel = null!;
        private Button addFramesButton = null!;
        private Button removeFrameButton = null!;
        private Button saveButton = null!;
        private Button deleteButton = null!;
        private FrameAnimationView previewView = null!;
        private TrackBar speedSlider = null!;

        private readonly List<Bitmap> pendingFrames = [];
        private readonly List<Bitmap> recoloredFrames = [];
        private int selectedFrameIndex = -1;
        private Point? dragOriginPoint;
        private int dragSourceIndex = -1;

        internal CustomRunnerForm(
            CustomRunnerRepository repository,
            Action<string> onCustomRunnerDeleted,
            Theme theme
        )
        {
            this.repository = repository;
            this.onCustomRunnerDeleted = onCustomRunnerDeleted;
            var language = SupportedLanguageExtension.GetCurrentLanguage();
            bodyFont = new Font(language.IsFullWidth() ? language.GetFontName() : "Segoe UI", 10F);
            headingFont = new Font(bodyFont, FontStyle.Bold);

            InitializeFormProperties();
            InitializeControls();
            InitializeEventHandlers();

            FitWindowToContent();

            RefreshRunnerList();
            ApplyTheme(theme);
        }

        internal void RefreshMotionPreference()
        {
            previewView.RefreshMotionPreference();
            ValidateFormState();
        }

        internal void ApplyTheme(Theme theme)
        {
            var previousSpriteColor = palette?.SpriteColor;
            palette = new Palette(theme, SystemInformation.HighContrast);
            BackColor = palette.FormBackground;
            ForeColor = palette.TextPrimary;
            separator.BackColor = palette.BorderAccent;
            runnerListBox.BackColor = palette.ControlBackground;
            runnerListBox.ForeColor = palette.TextPrimary;
            nameTextBox.BackColor = palette.ControlBackground;
            nameTextBox.ForeColor = palette.TextPrimary;
            framePanel.BackColor = palette.FramePanelBackground;
            previewView.BackColor = palette.ControlBackground;
            speedSlider.BackColor = palette.FormBackground;
            foreach (var label in secondaryLabels) label.ForeColor = palette.TextSecondary;
            StyleActionButton(deleteButton, primary: false);
            StyleActionButton(addFramesButton, primary: false);
            StyleActionButton(removeFrameButton, primary: false);
            StyleActionButton(saveButton, primary: true);

            frameMenuRenderer.SystemAppTheme = theme;
            frameMenu.Invalidate();
            for (var index = 0; index < recoloredFrames.Count; index++)
            {
                var previous = recoloredFrames[index];
                var current = previousSpriteColor == palette.SpriteColor ? previous : RenderFrame(pendingFrames[index]);
                recoloredFrames[index] = current;
                ((FrameTile)framePanel.Controls[index]).StyleFrame(current, palette);
                if (previous != current) previous.Dispose();
            }
            RefreshMotionPreference();
            previewView.Invalidate();
        }

        private void FitWindowToContent()
        {
            if (Controls.Count == 0) return;
            var root = Controls[0];
            root.PerformLayout();
            var preferred = root.PreferredSize;
            ClientSize = new Size(
                preferred.Width + Padding.Horizontal,
                preferred.Height + Padding.Vertical
            );
        }

        protected override void OnShown(EventArgs e)
        {
            var workArea = Screen.FromControl(this).WorkingArea;
            var width = Math.Min(Width, workArea.Width);
            var height = Math.Min(Height, workArea.Height);
            Bounds = new Rectangle(workArea.X + (workArea.Width - width) / 2,
                workArea.Y + (workArea.Height - height) / 2, width, height);
            if (runnerListBox.Items.Count == 0) nameTextBox.Focus();
            base.OnShown(e);
        }

        private void InitializeFormProperties()
        {
            Text = Strings.Window_CustomRunners;
            Icon = Resources.AppIcon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScroll = true;
            Font = bodyFont;
            Padding = new Padding(20);
        }

        private void InitializeControls()
        {
            var listColumn = BuildListColumn();
            separator = BuildVerticalSeparator();
            var editorColumn = BuildEditorColumn();

            var root = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Color.Transparent
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Controls.Add(listColumn, 0, 0);
            root.Controls.Add(separator, 1, 0);
            root.Controls.Add(editorColumn, 2, 0);

            Controls.Add(root);
            root.Location = new Point(Padding.Left, Padding.Top);
        }

        private TableLayoutPanel BuildListColumn()
        {
            var listLabel = CreateLabel(Strings.CustomRunner_AddedRunners, heading: true);
            listLabel.Margin = new Padding(0, 0, 0, 4);

            runnerListBox = new ListBox
            {
                AccessibleName = listLabel.Text,
                MinimumSize = new Size(184, 160),
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8)
            };

            deleteButton = CreateActionButton(Strings.CustomRunner_Delete, initiallyEnabled: false);
            deleteButton.Anchor = AnchorStyles.Left;
            deleteButton.Margin = new Padding(0);

            var column = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Color.Transparent
            };
            column.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            column.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            column.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            column.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            column.Controls.Add(listLabel, 0, 0);
            column.Controls.Add(runnerListBox, 0, 1);
            column.Controls.Add(deleteButton, 0, 2);
            return column;
        }

        private static Panel BuildVerticalSeparator()
        {
            return new Panel
            {
                Width = 1,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom,
                Margin = new Padding(12, 0, 12, 0)
            };
        }

        private Label CreateLabel(string text, bool heading = false, bool secondary = false)
        {
            var label = new Label
            {
                Text = text,
                AutoSize = true,
                Font = heading ? headingFont : bodyFont
            };
            if (secondary) secondaryLabels.Add(label);
            return label;
        }

        private TableLayoutPanel BuildEditorColumn()
        {
            var nameLabel = CreateLabel(Strings.CustomRunner_Name);
            nameLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            nameLabel.TextAlign = ContentAlignment.MiddleRight;
            nameLabel.Margin = new Padding(0, 6, 12, 8);

            nameTextBox = new TextBox
            {
                AccessibleName = nameLabel.Text,
                MinimumSize = new Size(280, 24),
                BorderStyle = BorderStyle.FixedSingle,
                MaxLength = RUNNER_NAME_MAX_LENGTH,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(0, 0, 0, 8)
            };

            var requirementsCaption = CreateLabel(Strings.CustomRunner_RequirementsLabel, secondary: true);
            requirementsCaption.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            requirementsCaption.TextAlign = ContentAlignment.MiddleRight;
            requirementsCaption.Margin = new Padding(0, 0, 12, 8);

            var requirementsContent = CreateLabel(Strings.CustomRunner_Requirements, secondary: true);
            requirementsContent.Margin = new Padding(0, 0, 0, 8);

            framesCaption = CreateLabel(Strings.CustomRunner_FramesLabel, heading: true);
            framesCaption.Text = $"{Strings.CustomRunner_FramesLabel} {CustomRunnerRepository.MAX_FRAME_COUNT}";
            framesCaption.MinimumSize = framesCaption.PreferredSize;
            framesCaption.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            framesCaption.TextAlign = ContentAlignment.MiddleRight;
            framesCaption.Margin = new Padding(0, 0, 12, 8);

            var framesArea = BuildFramesArea();
            framesArea.Margin = new Padding(0, 0, 0, 8);
            framesArea.Anchor = AnchorStyles.Left | AnchorStyles.Right;

            var previewCaption = CreateLabel(Strings.CustomRunner_Preview, heading: true);
            previewCaption.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            previewCaption.TextAlign = ContentAlignment.MiddleRight;
            previewCaption.Margin = new Padding(0, 0, 12, 8);

            var previewArea = BuildPreviewArea();
            previewArea.Margin = new Padding(0, 0, 0, 8);
            previewArea.Anchor = AnchorStyles.Left | AnchorStyles.Right;

            saveButton = CreateActionButton(Strings.CustomRunner_Save, primary: true, initiallyEnabled: false);
            saveButton.Anchor = AnchorStyles.Right;
            saveButton.Margin = new Padding(0);

            var column = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 5,
                BackColor = Color.Transparent
            };
            column.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 5; i++)
            {
                column.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }

            column.Controls.Add(nameLabel, 0, 0);
            column.Controls.Add(nameTextBox, 1, 0);
            column.Controls.Add(requirementsCaption, 0, 1);
            column.Controls.Add(requirementsContent, 1, 1);
            column.Controls.Add(framesCaption, 0, 2);
            column.Controls.Add(framesArea, 1, 2);
            column.Controls.Add(previewCaption, 0, 3);
            column.Controls.Add(previewArea, 1, 3);
            column.Controls.Add(saveButton, 1, 4);
            return column;
        }

        private TableLayoutPanel BuildFramesArea()
        {
            framePanel = new FlowLayoutPanel
            {
                Size = new Size(350, 232),
                MinimumSize = new Size(350, 232),
                AutoScroll = true,
                BorderStyle = BorderStyle.FixedSingle,
                WrapContents = true,
                AllowDrop = true,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                AccessibleName = Strings.CustomRunner_FramesLabel,
                AccessibleRole = AccessibleRole.Grouping,
                Margin = new Padding(0, 8, 0, 0),
                Padding = new Padding(4)
            };
            framePanel.DragEnter += FrameDragOver;
            framePanel.DragOver += FrameDragOver;
            framePanel.DragDrop += FramePanelDragDrop;

            addFramesButton = CreateActionButton(Strings.CustomRunner_AddFrames);
            addFramesButton.Margin = new Padding(0, 0, 8, 0);

            removeFrameButton = CreateActionButton(Strings.CustomRunner_RemoveFrame, initiallyEnabled: false);
            removeFrameButton.Margin = new Padding(0);

            var buttonRow = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.Transparent,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0)
            };
            buttonRow.Controls.Add(addFramesButton);
            buttonRow.Controls.Add(removeFrameButton);

            var area = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Color.Transparent
            };
            area.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            area.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            area.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            area.Controls.Add(buttonRow, 0, 0);
            area.Controls.Add(framePanel, 0, 1);
            return area;
        }

        private TableLayoutPanel BuildPreviewArea()
        {
            previewView = new FrameAnimationView
            {
                AccessibleName = Strings.CustomRunner_Preview,
                AccessibleRole = AccessibleRole.Graphic,
                Size = new Size(64, 64),
                FrameIntervalMs = PREVIEW_INITIAL_INTERVAL_MS,
                Anchor = AnchorStyles.None,
                Margin = new Padding(0, 0, 12, 0)
            };

            var speedLabel = CreateLabel(Strings.CustomRunner_PreviewSpeed, secondary: true);
            speedLabel.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            speedLabel.Margin = new Padding(0);
            speedSlider = new TrackBar
            {
                AccessibleName = speedLabel.Text,
                AutoSize = false,
                Height = 32,
                Minimum = 1,
                Maximum = 10,
                Value = 5,
                TickStyle = TickStyle.None,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(0)
            };

            var area = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 2,
                BackColor = Color.Transparent
            };
            area.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            area.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            area.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            area.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            area.Controls.Add(previewView, 0, 0);
            area.SetRowSpan(previewView, 2);
            area.Controls.Add(speedLabel, 1, 0);
            area.Controls.Add(speedSlider, 1, 1);
            return area;
        }

        private void InitializeEventHandlers()
        {
            runnerListBox.SelectedIndexChanged += RunnerListBoxSelectedIndexChanged;
            nameTextBox.TextChanged += (sender, e) => ValidateFormState();

            addFramesButton.Click += AddFramesButtonClick;
            removeFrameButton.Click += RemoveFrameButtonClick;

            speedSlider.ValueChanged += (sender, e) =>
            {
                if (speedSlider.Value > 0)
                {
                    previewView.FrameIntervalMs = Math.Max(PREVIEW_MIN_INTERVAL_MS, PREVIEW_BASE_RATE / speedSlider.Value);
                }
            };

            deleteButton.Click += DeleteButtonClick;
            saveButton.Click += SaveButtonClick;
            var moveEarlier = new ToolStripMenuItem(Strings.CustomRunner_MoveFrameEarlier, null, (_, _) => MoveSelectedFrame(-1));
            var moveLater = new ToolStripMenuItem(Strings.CustomRunner_MoveFrameLater, null, (_, _) => MoveSelectedFrame(1));
            var keyNames = new KeysConverter();
            moveEarlier.ShortcutKeyDisplayString = keyNames.ConvertToString(Keys.Control | Keys.Left)!;
            moveLater.ShortcutKeyDisplayString = keyNames.ConvertToString(Keys.Control | Keys.Right)!;
            frameMenu.Renderer = frameMenuRenderer;
            frameMenu.HandleCreated += (_, _) => NativeMenuWindowStyler.ApplyRoundedMenuCorners(frameMenu.Handle);
            frameMenu.Items.AddRange([moveEarlier, moveLater]);
            frameMenu.Opening += (_, _) =>
            {
                moveEarlier.Enabled = selectedFrameIndex > 0;
                moveLater.Enabled = selectedFrameIndex >= 0 && selectedFrameIndex < pendingFrames.Count - 1;
            };
        }

        private Button CreateActionButton(string text, bool primary = false, bool initiallyEnabled = true)
        {
            return new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(80, 32),
                Padding = new Padding(12, 3, 12, 3),
                FlatStyle = FlatStyle.Flat,
                Font = primary ? headingFont : bodyFont,
                Enabled = initiallyEnabled
            };
        }

        private void StyleActionButton(Button button, bool primary)
        {
            button.BackColor = primary ? palette.AccentBlue : palette.ButtonBackground;
            button.ForeColor = primary ? palette.AccentText : palette.TextPrimary;
            button.FlatAppearance.BorderColor = primary ? palette.AccentBlue : palette.BorderAccent;
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            RefreshMotionPreference();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                foreach (var frame in pendingFrames) frame.Dispose();
                pendingFrames.Clear();
                foreach (var frame in recoloredFrames) frame.Dispose();
                recoloredFrames.Clear();
                frameMenu.Dispose();
                headingFont.Dispose();
                bodyFont.Dispose();
            }
        }

        private void RefreshRunnerList()
        {
            runnerListBox.Items.Clear();
            foreach (var profile in repository.GetAll())
            {
                runnerListBox.Items.Add(profile.Name);
            }
            UpdateRunnerActionButtons();
        }

        private void RunnerListBoxSelectedIndexChanged(object? sender, EventArgs e)
        {
            var hasSelection = runnerListBox.SelectedIndex >= 0;
            UpdateRunnerActionButtons();

            if (hasSelection && runnerListBox.SelectedItem is string selectedName)
            {
                nameTextBox.Text = selectedName;
                ClearPendingFrames();
                var frames = repository.LoadFrames(selectedName);
                pendingFrames.AddRange(frames);
                selectedFrameIndex = pendingFrames.Count > 0 ? 0 : -1;
                OnFramesChanged();
            }
        }

        private void AddFramesButtonClick(object? sender, EventArgs e)
        {
            using var dialog = new OpenFileDialog
            {
                Filter = "PNG (*.png)|*.png",
                Multiselect = true,
                Title = Strings.CustomRunner_AddFrames
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            var sortedFiles = dialog.FileNames.OrderBy(f => f).ToArray();
            foreach (var file in sortedFiles)
            {
                if (pendingFrames.Count >= CustomRunnerRepository.MAX_FRAME_COUNT) break;
                try
                {
                    pendingFrames.Add(new Bitmap(file));
                }
                catch (Exception ex) when (ex is OutOfMemoryException or ArgumentException or FileNotFoundException)
                {
                    Debug.WriteLine($"Failed to load frame '{file}': {ex.Message}");
                }
            }
            if (selectedFrameIndex == -1 && pendingFrames.Count != 0) selectedFrameIndex = 0;
            OnFramesChanged();
        }

        private void RemoveFrameButtonClick(object? sender, EventArgs e)
        {
            if (selectedFrameIndex < 0 || pendingFrames.Count <= selectedFrameIndex) return;

            pendingFrames[selectedFrameIndex].Dispose();
            pendingFrames.RemoveAt(selectedFrameIndex);
            selectedFrameIndex = pendingFrames.Count == 0
                ? -1
                : Math.Min(selectedFrameIndex, pendingFrames.Count - 1);
            OnFramesChanged();
        }

        private void OnFramesChanged()
        {
            RebuildRecoloredFrames();
            RebuildFrameGrid();
            RestartPreview();
            ValidateFormState();
        }

        private void RebuildRecoloredFrames()
        {
            foreach (var frame in recoloredFrames) frame.Dispose();
            recoloredFrames.Clear();
            foreach (var frame in pendingFrames)
            {
                recoloredFrames.Add(RenderFrame(frame));
            }
            if (pendingFrames.Count <= selectedFrameIndex)
            {
                selectedFrameIndex = pendingFrames.Count - 1;
            }
        }

        private Bitmap RenderFrame(Bitmap frame) =>
            palette.SpriteColor is Color color ? frame.Recolor(color) : new Bitmap(frame);

        private void RebuildFrameGrid()
        {
            var restoreFocus = framePanel.ContainsFocus;
            framePanel.SuspendLayout();
            while (framePanel.Controls.Count != 0)
            {
                framePanel.Controls[0].Dispose();
            }

            for (int i = 0; i < recoloredFrames.Count; i++)
            {
                framePanel.Controls.Add(CreateFrameTile(i));
            }

            framePanel.ResumeLayout();
            if (restoreFocus)
            {
                if (selectedFrameIndex >= 0) framePanel.Controls[selectedFrameIndex].Focus();
                else addFramesButton.Focus();
            }
        }

        private FrameTile CreateFrameTile(int frameIndex)
        {
            var number = (frameIndex + 1).ToString();
            var tile = new FrameTile
            {
                Appearance = Appearance.Button,
                AccessibleName = $"{Strings.CustomRunner_FramesLabel} {number}",
                Text = number,
                TextAlign = ContentAlignment.BottomCenter,
                Size = LogicalToDeviceUnits(new Size(68, 68)),
                Margin = new Padding(LogicalToDeviceUnits(4)),
                FlatStyle = FlatStyle.Flat,
                Checked = frameIndex == selectedFrameIndex,
                Cursor = Cursors.SizeAll,
                ContextMenuStrip = frameMenu
            };
            tile.StyleFrame(recoloredFrames[frameIndex], palette);
            tile.CheckedChanged += (_, _) =>
            {
                tile.ForeColor = tile.Checked ? palette.SelectionText : palette.TextPrimary;
                if (tile.Checked) SelectFrame(frameIndex);
            };
            tile.MouseDown += (_, e) =>
            {
                if (e.Button == MouseButtons.Right)
                {
                    tile.Checked = true;
                    tile.Focus();
                }
            };
            WireFrameDragSource(tile, frameIndex);
            WireFrameDragReceiver(tile, frameIndex);
            return tile;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (framePanel.ContainsFocus && (keyData == (Keys.Control | Keys.Left) || keyData == (Keys.Control | Keys.Right)))
            {
                MoveSelectedFrame(keyData == (Keys.Control | Keys.Left) ? -1 : 1);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void MoveSelectedFrame(int offset)
        {
            var targetIndex = selectedFrameIndex + offset;
            if (targetIndex < 0 || targetIndex >= pendingFrames.Count) return;
            ReorderFrame(selectedFrameIndex, targetIndex);
        }

        private void WireFrameDragSource(Control control, int frameIndex)
        {
            control.MouseDown += (sender, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                dragOriginPoint = e.Location;
                dragSourceIndex = frameIndex;
            };
            control.MouseMove += (sender, e) =>
            {
                if (dragOriginPoint is null || dragSourceIndex < 0) return;
                if (e.Button != MouseButtons.Left) return;
                var dx = Math.Abs(e.X - dragOriginPoint.Value.X);
                var dy = Math.Abs(e.Y - dragOriginPoint.Value.Y);
                if (dx < SystemInformation.DragSize.Width && dy < SystemInformation.DragSize.Height) return;
                var startedIndex = dragSourceIndex;
                dragOriginPoint = null;
                dragSourceIndex = -1;
                control.DoDragDrop(startedIndex, DragDropEffects.Move);
            };
            control.MouseUp += (sender, e) =>
            {
                dragOriginPoint = null;
                dragSourceIndex = -1;
            };
        }

        private void WireFrameDragReceiver(Control control, int frameIndex)
        {
            control.AllowDrop = true;
            control.DragEnter += FrameDragOver;
            control.DragOver += FrameDragOver;
            control.DragDrop += (sender, e) => HandleFrameDrop(e, frameIndex);
        }

        private static void FrameDragOver(object? sender, DragEventArgs e)
        {
            e.Effect = e.Data?.GetDataPresent(typeof(int)) == true
                ? DragDropEffects.Move
                : DragDropEffects.None;
        }

        private void HandleFrameDrop(DragEventArgs e, int targetIndex)
        {
            if (e.Data?.GetData(typeof(int)) is not int sourceIndex) return;
            ReorderFrame(sourceIndex, targetIndex);
        }

        private void FramePanelDragDrop(object? sender, DragEventArgs e)
        {
            if (e.Data?.GetData(typeof(int)) is not int sourceIndex) return;
            ReorderFrame(sourceIndex, pendingFrames.Count);
        }

        private void ReorderFrame(int sourceIndex, int targetIndex)
        {
            if (sourceIndex < 0 || sourceIndex >= pendingFrames.Count) return;
            targetIndex = Math.Clamp(targetIndex, 0, pendingFrames.Count - 1);
            if (sourceIndex == targetIndex) return;

            var item = pendingFrames[sourceIndex];
            pendingFrames.RemoveAt(sourceIndex);

            pendingFrames.Insert(targetIndex, item);

            selectedFrameIndex = targetIndex;
            OnFramesChanged();
        }

        private void RestartPreview()
        {
            previewView.FrameIntervalMs = Math.Max(PREVIEW_MIN_INTERVAL_MS, PREVIEW_BASE_RATE / speedSlider.Value);
            previewView.SetFrames(recoloredFrames, selectedFrameIndex);
        }

        private void SelectFrame(int frameIndex)
        {
            if (frameIndex < 0 || pendingFrames.Count <= frameIndex) return;
            selectedFrameIndex = frameIndex;
            RestartPreview();
            UpdateFrameActionButtons();
        }

        private void ValidateFormState()
        {
            var name = nameTextBox.Text.Trim();
            bool hasValidName = !string.IsNullOrWhiteSpace(name);
            bool hasValidFrames = pendingFrames.Count >= CustomRunnerRepository.MIN_FRAME_COUNT;

            saveButton.Enabled = hasValidName && hasValidFrames;
            framesCaption.Text = $"{Strings.CustomRunner_FramesLabel} {pendingFrames.Count}";
            addFramesButton.Enabled = pendingFrames.Count < CustomRunnerRepository.MAX_FRAME_COUNT;
            speedSlider.Enabled = pendingFrames.Count > 1 && WindowsMotion.AnimationsEnabled;

            UpdateFrameActionButtons();
        }

        private void UpdateFrameActionButtons()
        {
            var hasSelectedFrame = 0 <= selectedFrameIndex && selectedFrameIndex < pendingFrames.Count;
            removeFrameButton.Enabled = hasSelectedFrame;
        }

        private void UpdateRunnerActionButtons()
        {
            deleteButton.Enabled = runnerListBox.SelectedIndex >= 0;
        }

        private void SaveButtonClick(object? sender, EventArgs e)
        {
            var name = nameTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(name)) return;
            if (pendingFrames.Count < CustomRunnerRepository.MIN_FRAME_COUNT) return;

            if (repository.Exists(name))
            {
                var result = MessageBox.Show(
                    this,
                    Strings.CustomRunner_ConfirmOverwrite,
                    Strings.Message_Warning,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2
                );
                if (result != DialogResult.Yes) return;
            }

            if (repository.Save(name, pendingFrames))
            {
                RefreshRunnerList();
                for (int i = 0; i < runnerListBox.Items.Count; i++)
                {
                    if (runnerListBox.Items[i] is string itemName &&
                        itemName.Equals(name, StringComparison.OrdinalIgnoreCase))
                    {
                        runnerListBox.SelectedIndex = i;
                        break;
                    }
                }
                ValidateFormState();
            }
        }

        private void DeleteButtonClick(object? sender, EventArgs e)
        {
            if (runnerListBox.SelectedItem is not string selectedName) return;

            var result = MessageBox.Show(
                this,
                string.Format(Strings.CustomRunner_ConfirmDelete, selectedName),
                Strings.Message_Warning,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2
            );
            if (result != DialogResult.Yes) return;

            repository.Delete(selectedName);
            onCustomRunnerDeleted(selectedName);
            ClearPendingFrames();
            OnFramesChanged();
            nameTextBox.Clear();
            RefreshRunnerList();
            UpdateRunnerActionButtons();
        }

        private void ClearPendingFrames()
        {
            previewView.Clear();
            foreach (var frame in pendingFrames) frame.Dispose();
            pendingFrames.Clear();
            foreach (var frame in recoloredFrames) frame.Dispose();
            recoloredFrames.Clear();
            selectedFrameIndex = -1;
            UpdateFrameActionButtons();
        }

        private sealed class Palette
        {
            internal Palette(Theme theme, bool highContrast)
            {
                var dark = theme == Theme.Dark;
                FormBackground = highContrast ? SystemColors.Window : dark
                    ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243);
                ControlBackground = highContrast ? SystemColors.Window : dark
                    ? Color.FromArgb(43, 43, 43) : Color.White;
                ButtonBackground = highContrast ? SystemColors.Control : dark
                    ? Color.FromArgb(52, 52, 52) : Color.White;
                BorderAccent = highContrast ? SystemColors.WindowText : dark
                    ? Color.FromArgb(94, 94, 94) : Color.FromArgb(182, 182, 182);
                FramePanelBackground = highContrast ? SystemColors.Window : dark
                    ? Color.FromArgb(28, 28, 28) : Color.FromArgb(237, 237, 237);
                TextPrimary = highContrast ? SystemColors.WindowText : dark ? Color.White : Color.FromArgb(27, 27, 27);
                TextSecondary = highContrast ? SystemColors.WindowText : dark
                    ? Color.FromArgb(205, 205, 205) : Color.FromArgb(74, 74, 74);
                SelectionHighlight = highContrast ? SystemColors.Highlight : dark
                    ? Color.FromArgb(58, 76, 98) : Color.FromArgb(214, 232, 250);
                SelectionText = highContrast ? SystemColors.HighlightText : TextPrimary;
                SpriteColor = highContrast ? Color.FromArgb(SystemColors.WindowText.ToArgb()) : dark ? Color.White : null;
                AccentBlue = highContrast ? SystemColors.Highlight : dark
                    ? Color.FromArgb(120, 188, 242) : Color.FromArgb(0, 95, 184);
                AccentText = highContrast ? SystemColors.HighlightText : dark ? Color.Black : Color.White;
            }

            internal Color FormBackground { get; }
            internal Color ControlBackground { get; }
            internal Color ButtonBackground { get; }
            internal Color BorderAccent { get; }
            internal Color FramePanelBackground { get; }
            internal Color TextPrimary { get; }
            internal Color TextSecondary { get; }
            internal Color SelectionHighlight { get; }
            internal Color SelectionText { get; }
            internal Color? SpriteColor { get; }
            internal Color AccentBlue { get; }
            internal Color AccentText { get; }
        }

        private sealed class FrameTile : RadioButton
        {
            private Bitmap frame = null!;

            internal void StyleFrame(Bitmap image, Palette palette)
            {
                frame = image;
                BackColor = palette.ControlBackground;
                ForeColor = Checked ? palette.SelectionText : palette.TextPrimary;
                FlatAppearance.BorderColor = palette.BorderAccent;
                FlatAppearance.CheckedBackColor = palette.SelectionHighlight;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var inset = LogicalToDeviceUnits(8);
                var bounds = Rectangle.Inflate(ClientRectangle, -inset, -inset);
                bounds.Height -= Font.Height;
                using var brush = new SolidBrush(BackColor);
                e.Graphics.FillRectangle(brush, bounds);
                FrameAnimationView.DrawFrame(e.Graphics, frame, bounds);
            }
        }
    }
}
