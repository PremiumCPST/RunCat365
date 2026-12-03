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
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace RunCat365
{
    internal class ContextMenuManager : IDisposable
    {
        private const int NotifyIconTextLimit = 127;
        private string? systemInfoText;
        private readonly NotifyIcon notifyIcon = new();
        private readonly CustomToolStripMenuItem runnersMenu = new(Strings.Menu_Runner);
        private readonly Func<Theme> getSystemAppTheme;
        private readonly ContextMenuRenderer renderer;
        private readonly Action openInformationWindow;
        private readonly List<Icon> icons = [];
        private readonly Lock iconLock = new();
        private Color runnerThumbnailColor;
        private int current = 0;
        private bool disposed;
        private EndlessGameForm? endlessGameForm;
        private CustomRunnerForm? customRunnerForm;
#if WINUI_TRAY_PROTOTYPE
        private TrayInformationWindow? informationWindow;
#else
        private Form? informationWindow;
        private TextBox? informationText;
#endif
        private List<Bitmap>? customRunnerSourceFrames;

        internal ContextMenuManager(
            Func<Runner> getRunner,
            Action<Runner> setRunner,
            CustomRunnerRepository customRunnerRepository,
            Func<string?> getCustomRunnerName,
            Func<string, bool> applyCustomRunner,
            Action<string> onCustomRunnerDeleted,
            Func<bool> getAnimationPaused,
            Action<bool> setAnimationPaused,
            Func<Theme> getSystemTheme,
            Func<Theme> getSystemAppTheme,
            Func<Theme> getManualTheme,
            Action<Theme> setManualTheme,
            Func<SpeedSource> getSpeedSource,
            Action<SpeedSource> setSpeedSource,
            Func<SpeedSource, bool> isSpeedSourceAvailable,
            Func<FPSMaxLimit> getFPSMaxLimit,
            Action<FPSMaxLimit> setFPSMaxLimit,
            Func<TemperatureUnit> getTemperatureUnit,
            Action<TemperatureUnit> setTemperatureUnit,
            Func<bool> getLaunchAtStartup,
            Func<bool, bool> toggleLaunchAtStartup,
            Action openProjectPage,
            Action onExit
        )
        {
            this.getSystemAppTheme = getSystemAppTheme;
            renderer = new ContextMenuRenderer(getSystemAppTheme());

            bool ActivateRunner(Runner? selectedRunner, string? customName)
            {
                if (selectedRunner is Runner builtIn && customName is null && Enum.IsDefined(builtIn))
                {
                    setRunner(builtIn);
                }
                else if (selectedRunner is not null || customName is null || !applyCustomRunner(customName))
                {
                    return false;
                }

                var selected = getCustomRunnerName();
                var selectionMatches = selectedRunner is Runner runner
                    ? selected is null && getRunner() == runner
                    : string.Equals(selected, customName, StringComparison.OrdinalIgnoreCase);
                if (selectionMatches) RefreshRunnerSettings();
                return selectionMatches;
            }

            runnersMenu.SetupSubMenusFromEnum<Runner>(
                r => r.GetLocalizedString(),
                (parent, sender, e) =>
                {
                    HandleMenuItemSelection<Runner>(
                        parent,
                        sender,
                        (string? s, out Runner r) => Enum.TryParse(s, out r),
                        r => ActivateRunner(r, null)
                    );
                },
                r => getCustomRunnerName() is null && getRunner() == r
            );
            runnersMenu.DropDownOpening += (sender, e) => RefreshCustomRunnerMenu(
                customRunnerRepository,
                renderer.MenuText,
                getRunner,
                getCustomRunnerName,
                name => ActivateRunner(null, name)
            );

            var themeMenu = new CustomToolStripMenuItem(Strings.Menu_Theme);
            themeMenu.SetupSubMenusFromEnum<Theme>(
                t => t.GetLocalizedString(),
                (parent, sender, e) =>
                {
                    HandleMenuItemSelection<Theme>(
                        parent,
                        sender,
                        (string? s, out Theme t) => Enum.TryParse(s, out t),
                        t => setManualTheme(t)
                    );
                    if (HasActiveCustomIcons)
                        RecolorActiveCustomIcons(getSystemTheme(), getManualTheme());
                    else
                        SetIcons(getSystemTheme(), getManualTheme(), getRunner(), preserveFrame: true);
                },
                t => getManualTheme() == t
            );

            var speedSourceMenu = new CustomToolStripMenuItem(Strings.Menu_SpeedSource);
            speedSourceMenu.SetupSubMenusFromEnum<SpeedSource>(
                s => s.GetLocalizedString(),
                (parent, sender, e) =>
                {
                    HandleMenuItemSelection<SpeedSource>(
                        parent,
                        sender,
                        (string? s, out SpeedSource ss) => Enum.TryParse(s, out ss),
                        s => setSpeedSource(s)
                    );
                },
                s => getSpeedSource() == s,
                isSpeedSourceAvailable
            );

            var fpsMaxLimitMenu = new CustomToolStripMenuItem(Strings.Menu_FPSMaxLimit);
            fpsMaxLimitMenu.SetupSubMenusFromEnum<FPSMaxLimit>(
                f => f.GetString(),
                (parent, sender, e) =>
                {
                    HandleMenuItemSelection<FPSMaxLimit>(
                        parent,
                        sender,
                        (string? s, out FPSMaxLimit f) => FPSMaxLimitExtension.TryParse(s, out f),
                        f => setFPSMaxLimit(f)
                    );
                },
                f => getFPSMaxLimit() == f
            );

            var temperatureUnitMenu = new CustomToolStripMenuItem(Strings.Menu_TemperatureUnit);
            temperatureUnitMenu.SetupSubMenusFromEnum<TemperatureUnit>(
                u => u.GetLocalizedString(),
                (parent, sender, e) =>
                {
                    HandleMenuItemSelection<TemperatureUnit>(
                        parent,
                        sender,
                        (string? s, out TemperatureUnit u) => Enum.TryParse(s, out u),
                        u => setTemperatureUnit(u)
                    );
                },
                u => getTemperatureUnit() == u
            );

            var launchAtStartupMenu = new CustomToolStripMenuItem(Strings.Menu_LaunchAtStartup)
            {
                Checked = getLaunchAtStartup()
            };
            launchAtStartupMenu.Click += (sender, e) => HandleStartupMenuClick(sender, toggleLaunchAtStartup);

            var settingsMenu = new CustomToolStripMenuItem(Strings.Menu_Settings);
            settingsMenu.DropDownItems.AddRange(
                themeMenu,
                speedSourceMenu,
                fpsMaxLimitMenu,
                temperatureUnitMenu,
                launchAtStartupMenu
            );

            var customRunnersMenu = new CustomToolStripMenuItem(Strings.Menu_CustomRunners);
            void OpenCustomRunners() => ShowOrActivateCustomRunnerWindow(
                customRunnerRepository,
                name =>
                {
                    onCustomRunnerDeleted(name);
                    RefreshRunnerSettings();
                },
                ResolveTheme(getSystemAppTheme(), getManualTheme())
            );
            customRunnersMenu.Click += (_, _) => OpenCustomRunners();

            string AnimationCommandText() =>
                getAnimationPaused() ? Strings.Menu_ResumeAnimation : Strings.Menu_PauseAnimation;
            var animationMenu = new ToolStripMenuItem(AnimationCommandText());
            animationMenu.Click += (_, _) =>
            {
                setAnimationPaused(!getAnimationPaused());
                animationMenu.Text = AnimationCommandText();
            };

            var endlessGameMenu = new CustomToolStripMenuItem(Strings.Menu_EndlessGame);
            endlessGameMenu.Click += (_, _) => ShowOrActivateGameWindow(ResolveTheme(getSystemAppTheme(), getManualTheme()));

            var appVersionMenu = new CustomToolStripMenuItem(
                $"{Application.ProductName} v{Application.ProductVersion}"
            )
            {
                Enabled = false
            };

            var projectPageMenu = new CustomToolStripMenuItem(Strings.Menu_OpenProjectPage);
            projectPageMenu.Click += (sender, e) => openProjectPage();

            var informationMenu = new CustomToolStripMenuItem(Strings.Menu_Information);
            informationMenu.DropDownItems.AddRange(
                appVersionMenu,
                projectPageMenu
            );

            var exitMenu = new CustomToolStripMenuItem(Strings.Menu_Exit);
            exitMenu.Click += (sender, e) => onExit();

#if WINUI_TRAY_PROTOTYPE
            var settings = settingsMenu.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
            var commands = settings.SelectMany(setting => setting.HasDropDownItems
                ? setting.DropDownItems.OfType<ToolStripMenuItem>()
                : new[] { setting });
            foreach (var command in commands)
            {
                command.Click += (_, _) => informationWindow?.RefreshSettings();
            }

            openInformationWindow = () =>
                ShowOrActivateInformationWindow(settings, openProjectPage, OpenCustomRunners, getManualTheme(),
                    customRunnerRepository, () => (getRunner(), getCustomRunnerName()), ActivateRunner);
#else
            openInformationWindow = () => ShowOrActivateInformationWindow(getManualTheme());
#endif
            var openMenu = new ToolStripMenuItem(Strings.Menu_OpenRunCat);
            openMenu.Click += (_, _) => OpenInformationWindow();
            var contextMenuStrip = new ContextMenuStrip();
            contextMenuStrip.Items.AddRange(
                openMenu,
                new ToolStripSeparator(),
                runnersMenu,
                customRunnersMenu,
                animationMenu,
                new ToolStripSeparator(),
                settingsMenu,
                informationMenu,
                endlessGameMenu,
                new ToolStripSeparator(),
                exitMenu
            );
            StyleMenu(contextMenuStrip, renderer);
            if (runnersMenu.DropDown is ToolStripDropDownMenu runnerDropDown)
                runnerDropDown.ShowCheckMargin = true;
            contextMenuStrip.Opening += (_, _) => animationMenu.Text = AnimationCommandText();
            contextMenuStrip.Opened += (_, _) => KeepContextMenuInWorkingArea(contextMenuStrip);

            SetIcons(getSystemTheme(), getManualTheme(), getRunner());
            SetNotifyIconText(string.Empty);
            notifyIcon.ContextMenuStrip = contextMenuStrip;
            notifyIcon.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left) OpenInformationWindow();
            };
            notifyIcon.Visible = true;
        }

        internal void OpenInformationWindow() => openInformationWindow();

        private static void KeepContextMenuInWorkingArea(ContextMenuStrip menu)
        {
            var bounds = menu.Bounds;
            var workArea = Screen.FromRectangle(bounds).WorkingArea;
            if (bounds.Width > workArea.Width || bounds.Height > workArea.Height) return;

            var x = Math.Clamp(bounds.Left, workArea.Left, workArea.Right - bounds.Width);
            var y = Math.Clamp(bounds.Top, workArea.Top, workArea.Bottom - bounds.Height);
            if (x != bounds.Left || y != bounds.Top)
            {
                menu.Location = new Point(x, y);
            }
        }

        private static void StyleMenu(ToolStripDropDown menu, ToolStripRenderer renderer)
        {
            menu.Renderer = renderer;
            menu.HandleCreated += (_, _) => NativeMenuWindowStyler.ApplyRoundedMenuCorners(menu.Handle);
            if (menu.IsHandleCreated) NativeMenuWindowStyler.ApplyRoundedMenuCorners(menu.Handle);
            foreach (ToolStripMenuItem item in menu.Items.OfType<ToolStripMenuItem>())
            {
                if (item.HasDropDownItems) StyleMenu(item.DropDown, renderer);
            }
        }

#if WINUI_TRAY_PROTOTYPE
        private void ShowOrActivateInformationWindow(
            ToolStripMenuItem[] settings, Action openProjectPage, Action openCustomRunners, Theme manualTheme,
            CustomRunnerRepository runnerRepository, Func<(Runner BuiltIn, string? Custom)> getSelectedRunner,
            Func<Runner?, string?, bool> activateRunner)
        {
            informationWindow ??= new TrayInformationWindow(
                settings, systemInfoText, openProjectPage, openCustomRunners, manualTheme,
                runnerRepository, getSelectedRunner, activateRunner);
            informationWindow.RefreshSettings();
            informationWindow.ShowOrActivate();
        }
#else
        private void ShowOrActivateInformationWindow(Theme manualTheme)
        {
            if (informationWindow is null)
            {
                informationText = new TextBox
                {
                    AccessibleName = Strings.Menu_Information,
                    Dock = DockStyle.Fill,
                    Font = SystemFonts.MessageBoxFont,
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Both,
                    WordWrap = false,
                    Text = FormatInformationText()
                };
                informationWindow = new Form
                {
                    AutoScaleMode = AutoScaleMode.Dpi,
                    ClientSize = new Size(570, 420),
                    MinimumSize = new Size(320, 240),
                    Padding = new Padding(16),
                    Icon = Resources.AppIcon,
                    StartPosition = FormStartPosition.CenterScreen,
                    Text = $"{Application.ProductName} · {Strings.Menu_Information}"
                };
                informationWindow.Controls.Add(informationText);
                informationWindow.FormClosed += (_, _) =>
                {
                    informationWindow = null;
                    informationText = null;
                };
                ApplyWindowTheme(manualTheme);
                informationWindow.Show();
            }
            else
                ActivateWindow(informationWindow);
        }

        private string FormatInformationText()
        {
            if (systemInfoText is null) return Strings.Information_Loading;
            return systemInfoText.Length == 0 ? Strings.Information_Unavailable
                : systemInfoText.ReplaceLineEndings();
        }
#endif

        internal void ApplyWindowTheme(Theme manualTheme)
        {
            var systemAppTheme = getSystemAppTheme();
            renderer.SystemAppTheme = systemAppTheme;
            var windowTheme = ResolveTheme(systemAppTheme, manualTheme);
            endlessGameForm?.ApplyTheme(windowTheme);
            customRunnerForm?.ApplyTheme(windowTheme);
#if WINUI_TRAY_PROTOTYPE
            informationWindow?.ApplyTheme(manualTheme);
#else
            if (informationWindow is null || informationText is null) return;
            var dark = windowTheme == Theme.Dark;
            var highContrast = SystemInformation.HighContrast;
            informationWindow.BackColor = highContrast ? SystemColors.Control
                : dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243);
            informationText.BackColor = highContrast ? SystemColors.Window
                : dark ? Color.FromArgb(43, 43, 43) : Color.White;
            informationText.ForeColor = highContrast ? SystemColors.WindowText
                : dark ? Color.WhiteSmoke : Color.FromArgb(26, 26, 26);
#endif
        }

        internal void RefreshMotionPreference()
        {
            customRunnerForm?.RefreshMotionPreference();
#if WINUI_TRAY_PROTOTYPE
            informationWindow?.RefreshRunnerMotionPreference();
#endif
        }

        private void RefreshRunnerSettings()
        {
#if WINUI_TRAY_PROTOTYPE
            informationWindow?.RefreshSettings();
#endif
        }

        private static void HandleMenuItemSelection<T>(
            ToolStripMenuItem parentMenu,
            object? sender,
            CustomTryParseDelegate<T> tryParseMethod,
            Action<T> assignValueAction
        )
        {
            if (sender is null) return;
            var item = (ToolStripMenuItem)sender;
            foreach (ToolStripItem childItem in parentMenu.DropDownItems)
            {
                if (childItem is ToolStripMenuItem menuItem)
                {
                    menuItem.Checked = false;
                }
            }
            item.Checked = true;

            if (item.Tag is T tagValue)
            {
                assignValueAction(tagValue);
            }
            else if (tryParseMethod(item.Text, out T parsedValue))
            {
                assignValueAction(parsedValue);
            }
        }

        private static Bitmap? GetRunnerThumbnailBitmap(Color color, Runner runner)
        {
            var iconName = $"{runner.GetString()}_0".ToLowerInvariant();
            return Resources.ResourceManager.GetObject(iconName) is Bitmap bitmap ? bitmap.Recolor(color) : null;
        }

        private void RefreshCustomRunnerMenu(
            CustomRunnerRepository customRunnerRepository,
            Color color,
            Func<Runner> getRunner,
            Func<string?> getCustomRunnerName,
            Action<string> applyCustomRunner
        )
        {
            var activeCustomRunner = getCustomRunnerName();
            var activeRunner = getRunner();
            foreach (ToolStripItem item in runnersMenu.DropDownItems)
            {
                if (item is ToolStripMenuItem menuItem && item.Tag is Runner runner)
                {
                    menuItem.Checked = activeCustomRunner is null && activeRunner == runner;
                    if (runnerThumbnailColor != color)
                    {
                        menuItem.Image?.Dispose();
                        menuItem.Image = GetRunnerThumbnailBitmap(color, runner);
                    }
                }
            }
            runnerThumbnailColor = color;

            var customItems = runnersMenu.DropDownItems
                .Cast<ToolStripItem>()
                .Where(item => item.Tag is CustomRunnerMenuTag)
                .ToList();
            foreach (var item in customItems)
            {
                runnersMenu.DropDownItems.Remove(item);
                if (item is ToolStripMenuItem menuItem)
                {
                    menuItem.Image?.Dispose();
                }
                item.Dispose();
            }

            var profiles = customRunnerRepository.GetAll().OrderBy(p => p.Name).ToList();
            if (profiles.Count == 0) return;

            runnersMenu.DropDownItems.Add(new ToolStripSeparator { Tag = new CustomRunnerMenuTag("") });
            foreach (var profile in profiles)
            {
                var name = profile.Name;
                var item = new CustomToolStripMenuItem(name)
                {
                    Tag = new CustomRunnerMenuTag(name),
                    Checked = string.Equals(activeCustomRunner, name, StringComparison.OrdinalIgnoreCase),
                    Image = CreateCustomRunnerThumbnail(customRunnerRepository, name, color)
                };
                item.Click += (sender, e) => applyCustomRunner(name);
                runnersMenu.DropDownItems.Add(item);
            }
        }

        private static Bitmap? CreateCustomRunnerThumbnail(CustomRunnerRepository repository, string name, Color color)
        {
            using var firstFrame = repository.LoadFirstFrame(name);
            return firstFrame?.Recolor(color);
        }

        internal void SetIcons(Theme systemTheme, Theme manualTheme, Runner runner, bool preserveFrame = false)
        {
            ClearCustomRunnerSourceFrames();

            var runnerName = runner.GetString();
            var rm = Resources.ResourceManager;
            var capacity = runner.GetFrameNumber();
            var bitmaps = new List<Bitmap>(capacity);
            for (int i = 0; i < capacity; i++)
            {
                var iconName = $"{runnerName}_{i}".ToLowerInvariant();
                if (rm.GetObject(iconName) is Bitmap bitmap)
                {
                    bitmaps.Add(bitmap);
                }
            }
            ReplaceIconList(bitmaps, ResolveTheme(systemTheme, manualTheme),
                enlargeCat: runner == Runner.Cat, preserveFrame: preserveFrame);
        }

        internal void SetCustomIcons(List<Bitmap> frames, Theme systemTheme, Theme manualTheme)
        {
            ClearCustomRunnerSourceFrames();
            customRunnerSourceFrames = frames.Select(f => new Bitmap(f)).ToList();
            ReplaceIconList(customRunnerSourceFrames, ResolveTheme(systemTheme, manualTheme));
        }

        internal void RecolorActiveCustomIcons(Theme systemTheme, Theme manualTheme)
        {
            if (customRunnerSourceFrames is null) return;
            ReplaceIconList(customRunnerSourceFrames, ResolveTheme(systemTheme, manualTheme), preserveFrame: true);
        }

        internal bool HasActiveCustomIcons => customRunnerSourceFrames is not null;

        private void ReplaceIconList(IList<Bitmap> frames, Theme theme, bool enlargeCat = false, bool preserveFrame = false)
        {
            var highContrast = SystemInformation.HighContrast;
            var list = new List<Icon>(frames.Count);
            foreach (var sourceFrame in frames)
            {
                list.Add(CreateTrayIcon(sourceFrame, theme, enlargeCat, highContrast));
            }

            List<Icon> oldIcons;
            lock (iconLock)
            {
                oldIcons = new List<Icon>(icons);
                var frameIndex = preserveFrame && notifyIcon.Icon is Icon displayed
                    ? Math.Max(0, icons.IndexOf(displayed))
                    : 0;
                icons.Clear();
                icons.AddRange(list);
                current = 0;
                if (icons.Count > 0)
                {
                    frameIndex = Math.Min(frameIndex, icons.Count - 1);
                    notifyIcon.Icon = icons[frameIndex];
                    current = (frameIndex + 1) % icons.Count;
                }
            }

            foreach (var icon in oldIcons) icon.Dispose();
        }

        internal static Icon CreateTrayIcon(Bitmap sourceFrame, Theme theme, bool enlargeCat = false, bool highContrast = false)
        {
            using var enlarged = enlargeCat ? EnlargeCatFrame(sourceFrame) : null;
            var frame = enlarged ?? sourceFrame;
            if (theme == Theme.Light && !highContrast) return frame.ToIcon();

            var color = highContrast ? SystemColors.WindowText : theme.GetContrastColor();
            using var recolored = frame.Recolor(color);
            return recolored.ToIcon();
        }

        private static Bitmap EnlargeCatFrame(Bitmap frame)
        {
            // The tray cat already fills the width. Stretch only around the shared vertical center.
            var enlarged = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
            using var graphics = Graphics.FromImage(enlarged);
            graphics.InterpolationMode = InterpolationMode.Bilinear;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.DrawImage(frame, new Rectangle(0, -2, 32, 36), 0, 0, 32, 32, GraphicsUnit.Pixel);
            return enlarged;
        }

        private void ClearCustomRunnerSourceFrames()
        {
            if (customRunnerSourceFrames is null) return;
            foreach (var bitmap in customRunnerSourceFrames) bitmap.Dispose();
            customRunnerSourceFrames = null;
        }

        private static Theme ResolveTheme(Theme systemTheme, Theme manualTheme)
        {
            return manualTheme == Theme.System ? systemTheme : manualTheme;
        }

        private static void HandleStartupMenuClick(object? sender, Func<bool, bool> toggleLaunchAtStartup)
        {
            if (sender is null) return;
            var item = (ToolStripMenuItem)sender;
            try
            {
                if (toggleLaunchAtStartup(item.Checked))
                {
                    item.Checked = !item.Checked;
                }
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, Strings.Message_Warning, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

        }

        private void ShowOrActivateGameWindow(Theme theme)
        {
            if (endlessGameForm is null)
            {
                endlessGameForm = new EndlessGameForm(theme);
                endlessGameForm.FormClosed += (sender, e) =>
                {
                    endlessGameForm = null;
                };
                endlessGameForm.Show();
            }
            else
            {
                ActivateWindow(endlessGameForm);
            }
        }

        private void ShowOrActivateCustomRunnerWindow(
            CustomRunnerRepository repository,
            Action<string> onCustomRunnerDeleted,
            Theme theme
        )
        {
            if (customRunnerForm is null)
            {
                customRunnerForm = new CustomRunnerForm(repository, onCustomRunnerDeleted, theme);
                customRunnerForm.FormClosed += (sender, e) =>
                {
                    customRunnerForm = null;
                    if (!disposed) RefreshRunnerSettings();
                };
                customRunnerForm.Show();
            }
            else
            {
                ActivateWindow(customRunnerForm);
            }
        }

        private static void ActivateWindow(Form window)
        {
            if (window.WindowState == FormWindowState.Minimized)
                window.WindowState = FormWindowState.Normal;
            window.Activate();
        }

        internal void ShowBalloonTip(BalloonTipType balloonTipType)
        {
            var info = balloonTipType.GetInfo();
            notifyIcon.ShowBalloonTip(5000, info.Title, info.Text, info.Icon);
        }

        internal void AdvanceFrame()
        {
            lock (iconLock)
            {
                if (icons.Count == 0) return;
                if (icons.Count <= current) current = 0;
                notifyIcon.Icon = icons[current];
                current = (current + 1) % icons.Count;
            }
        }

        internal void ResetFrame()
        {
            lock (iconLock)
            {
                if (icons.Count > 0) notifyIcon.Icon = icons[0];
                current = 0;
            }
        }

        internal void SetSystemInfoText(string text)
        {
            if (systemInfoText == text) return;
            systemInfoText = text;
#if WINUI_TRAY_PROTOTYPE
            informationWindow?.SetSystemInfo(text);
#else
            if (informationText is not null)
            {
                var selectionStart = informationText.SelectionStart;
                var selectionLength = informationText.SelectionLength;
                informationText.Text = FormatInformationText();
                informationText.Select(selectionStart, selectionLength);
            }
#endif
        }

        internal void SetSystemInfoUnavailable()
        {
            if (systemInfoText is null) SetSystemInfoText(string.Empty);
        }

        internal void SetNotifyIconText(string text)
        {
            var productName = Application.ProductName ?? "RunCat 365";
            var tooltip = string.IsNullOrWhiteSpace(text) ? productName : $"{productName}\n{text}";
            if (tooltip.Length > NotifyIconTextLimit)
            {
                var length = char.IsHighSurrogate(tooltip[NotifyIconTextLimit - 1])
                    ? NotifyIconTextLimit - 1 : NotifyIconTextLimit;
                tooltip = tooltip[..length];
            }
            if (notifyIcon.Text != tooltip) notifyIcon.Text = tooltip;
        }

        internal void HideNotifyIcon()
        {
            notifyIcon.Visible = false;
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                notifyIcon.Visible = false;
                foreach (var item in runnersMenu.DropDownItems.OfType<ToolStripMenuItem>())
                {
                    item.Image?.Dispose();
                    item.Image = null;
                }
                notifyIcon.ContextMenuStrip?.Dispose();
                notifyIcon.Dispose();
                lock (iconLock)
                {
                    foreach (var icon in icons) icon.Dispose();
                    icons.Clear();
                }

                ClearCustomRunnerSourceFrames();

#if WINUI_TRAY_PROTOTYPE
                informationWindow?.CloseForApplicationExit();
#else
                informationWindow?.Close();
#endif
                endlessGameForm?.Close();
                customRunnerForm?.Close();
            }
        }

        private delegate bool CustomTryParseDelegate<T>(string? value, out T result);

        private sealed record CustomRunnerMenuTag(string Name);
    }
}
