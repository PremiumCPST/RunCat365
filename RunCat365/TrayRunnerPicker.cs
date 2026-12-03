#if WINUI_TRAY_PROTOTYPE
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using RunCat365.Properties;
using Drawing = System.Drawing;
using XamlButton = Microsoft.UI.Xaml.Controls.Button;
using XamlComboBox = Microsoft.UI.Xaml.Controls.ComboBox;
using XamlControl = Microsoft.UI.Xaml.Controls.Control;
using XamlImage = Microsoft.UI.Xaml.Controls.Image;

namespace RunCat365;

internal sealed class TrayRunnerPicker
{
    private const int IconSize = 16;
    private static readonly Drawing.Color LightSurface = Drawing.Color.FromArgb(240, 241, 244);
    private static readonly Drawing.Color DarkSurface = Drawing.Color.FromArgb(32, 33, 36);
    private readonly CustomRunnerRepository repository;
    private readonly Func<Runner?, string?, bool> activate;
    private readonly string unavailableLabel;
    private readonly string? customLabelFormat;
    private readonly XamlComboBox choices = new() { HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch };
    private readonly XamlButton useRunner = new() { IsEnabled = false };
    private readonly XamlImage lightImage = new() { Width = IconSize, Height = IconSize };
    private readonly XamlImage darkImage = new() { Width = IconSize, Height = IconSize };
    private readonly TextBlock status = new() { Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap };
    private readonly DispatcherQueueTimer timer;
    private readonly List<PreviewFrame> frames = [];
    private List<Choice> entries = [];
    private Choice? current;
    private int frameIndex;
    private bool active;
    private bool updatingChoices;

    internal TrayRunnerPicker(CustomRunnerRepository repository, Func<Runner?, string?, bool> activate,
        string activateLabel, string unavailableLabel, string? customLabelFormat = null)
    {
        this.repository = repository;
        this.activate = activate;
        this.unavailableLabel = unavailableLabel;
        this.customLabelFormat = customLabelFormat;
        StyleControl(choices);
        StyleControl(useRunner);
        FluentChoiceStyle.Apply(choices);
        choices.Header = Strings.Menu_Runner;
        choices.SelectionChanged += (_, _) =>
        {
            if (!updatingChoices && active) LoadPreview();
        };
        useRunner.Content = activateLabel;
        useRunner.Click += (_, _) => ActivateChoice();
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);

        var swatches = new StackPanel
        {
            Orientation = Microsoft.UI.Xaml.Controls.Orientation.Horizontal,
            Spacing = 16,
            Children =
            {
                CreateSwatch(lightImage, LightSurface, Strings.Theme_Light),
                CreateSwatch(darkImage, DarkSurface, Strings.Theme_Dark),
            },
        };
        Content = new StackPanel
        {
            Padding = new Thickness(16, 12, 16, 12),
            Spacing = 12,
            Children = { choices, swatches, useRunner, status },
        };
        timer = Content.DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(90);
        timer.Tick += (_, _) =>
        {
            if (!active || !Content.IsLoaded || !WindowsMotion.AnimationsEnabled || frames.Count < 2)
            {
                RefreshMotionPreference();
                return;
            }
            frameIndex = (frameIndex + 1) % frames.Count;
            ShowFrame();
        };
        Content.Loaded += (_, _) => LoadPreview();
        Content.Unloaded += (_, _) => ClearPreview();
    }

    internal FrameworkElement Content { get; }

    internal void ApplyControlSurface(Action<XamlControl> applySurface)
    {
        applySurface(choices);
        applySurface(useRunner);
    }

    internal void Refresh(Runner currentBuiltInRunner, string? currentCustomRunnerName)
    {
        var previousChoice = SelectedChoice;
        var builtIn = Enum.GetValues<Runner>().Select(runner => new Choice(runner, null));
        var custom = repository.GetAll().OrderBy(profile => profile.Name).Select(profile => new Choice(null, profile.Name));
        var nextEntries = builtIn.Concat(custom).ToList();
        var nextCurrent = nextEntries.Find(choice => choice.CustomName is not null &&
            string.Equals(choice.CustomName, currentCustomRunnerName, StringComparison.OrdinalIgnoreCase))
            ?? new Choice(currentBuiltInRunner, null);
        var pending = nextCurrent == current ? previousChoice : null;
        current = nextCurrent;

        updatingChoices = true;
        try
        {
            if (!entries.SequenceEqual(nextEntries))
            {
                entries = nextEntries;
                choices.Items.Clear();
                foreach (var entry in entries) choices.Items.Add(GetDisplayName(entry));
            }
            var pendingIndex = pending is null ? -1 : entries.IndexOf(pending);
            choices.SelectedIndex = pendingIndex >= 0 ? pendingIndex : entries.IndexOf(nextCurrent);
        }
        finally
        {
            updatingChoices = false;
        }
        // Built-in art is immutable. A custom profile can keep its name when its frames are replaced.
        if (previousChoice?.BuiltIn is not null && previousChoice == SelectedChoice && frames.Count > 0)
            useRunner.IsEnabled = previousChoice != current;
        else
            LoadPreview();
    }

    internal void SetActive(bool isActive)
    {
        if (active == isActive) return;
        active = isActive;
        if (!active && current is not null) choices.SelectedIndex = entries.IndexOf(current);
        LoadPreview();
    }

    internal void RefreshMotionPreference()
    {
        if (active && Content.IsLoaded && frames.Count > 1 && WindowsMotion.AnimationsEnabled)
        {
            if (!timer.IsRunning) timer.Start();
            return;
        }
        timer.Stop();
        if (frameIndex == 0) return;
        frameIndex = 0;
        ShowFrame();
    }

    private Choice? SelectedChoice => choices.SelectedIndex < 0 ? null : entries[choices.SelectedIndex];

    private static void StyleControl(XamlControl control)
    {
        control.MinHeight = 36;
        control.Padding = new Thickness(12, 6, 12, 6);
        control.CornerRadius = new CornerRadius(4);
        control.BorderThickness = new Thickness(1);
        control.UseSystemFocusVisuals = true;
    }

    private string GetDisplayName(Choice choice)
    {
        if (choice.BuiltIn is Runner runner) return runner.GetLocalizedString();
        return customLabelFormat is null
            ? $"{choice.CustomName} ({Strings.Menu_CustomRunners})"
            : string.Format(CultureInfo.CurrentCulture, customLabelFormat, choice.CustomName);
    }

    private void ActivateChoice()
    {
        var choice = SelectedChoice;
        if (choice is null || choice == current || frames.Count == 0) return;
        if (activate(choice.BuiltIn, choice.CustomName))
        {
            current = choice;
            useRunner.IsEnabled = false;
            UpdateStatus(null);
        }
        else
        {
            UpdateStatus(Strings.Settings_ApplyFailed);
        }
    }

    private void LoadPreview()
    {
        ClearPreview();
        if (!active || !Content.IsLoaded || SelectedChoice is not Choice choice) return;

        if (choice.BuiltIn is Runner runner)
        {
            var name = runner.GetString().ToLowerInvariant();
            for (var i = 0; i < runner.GetFrameNumber(); i++)
            {
                if (Resources.ResourceManager.GetObject($"{name}_{i}") is Drawing.Bitmap bitmap)
                    AddFrame(bitmap, enlargeCat: runner == Runner.Cat);
            }
        }
        else if (choice.CustomName is string customName)
        {
            var bitmaps = repository.LoadFrames(customName);
            try
            {
                foreach (var bitmap in bitmaps) AddFrame(bitmap);
            }
            finally
            {
                foreach (var bitmap in bitmaps) bitmap.Dispose();
            }
        }

        useRunner.IsEnabled = frames.Count > 0 && choice != current;
        if (frames.Count == 0)
        {
            UpdateStatus(unavailableLabel);
            return;
        }
        ShowFrame();
        RefreshMotionPreference();
    }

    private void ClearPreview()
    {
        timer.Stop();
        frames.Clear();
        frameIndex = 0;
        lightImage.Source = null;
        darkImage.Source = null;
        useRunner.IsEnabled = false;
        UpdateStatus(null);
    }

    private void ShowFrame()
    {
        var frame = frames[frameIndex];
        lightImage.Source = frame.Light;
        darkImage.Source = frame.Dark;
    }

    private void UpdateStatus(string? message)
    {
        if (status.Text == (message ?? string.Empty)) return;
        status.Text = message ?? string.Empty;
        status.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        if (message is not null)
            FrameworkElementAutomationPeer.CreatePeerForElement(status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void AddFrame(Drawing.Bitmap bitmap, bool enlargeCat = false)
    {
        frames.Add(new PreviewFrame(
            RenderPreview(bitmap, Theme.Light, LightSurface, enlargeCat),
            RenderPreview(bitmap, Theme.Dark, DarkSurface, enlargeCat)));
    }

    private static WriteableBitmap RenderPreview(Drawing.Bitmap bitmap, Theme theme, Drawing.Color surface, bool enlargeCat)
    {
        using var icon = ContextMenuManager.CreateTrayIcon(bitmap, theme, enlargeCat);
        using var drawing = new Drawing.Bitmap(IconSize, IconSize, PixelFormat.Format32bppPArgb);
        var bounds = new Drawing.Rectangle(0, 0, IconSize, IconSize);
        using (var graphics = Drawing.Graphics.FromImage(drawing))
        {
            graphics.Clear(surface);
            graphics.DrawIcon(icon, bounds);
        }

        var preview = new WriteableBitmap(IconSize, IconSize);
        using var pixels = preview.PixelBuffer.AsStream();
        var row = new byte[IconSize * 4];
        var data = drawing.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            for (var y = 0; y < IconSize; y++)
            {
                Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, row.Length);
                pixels.Write(row);
            }
        }
        finally
        {
            drawing.UnlockBits(data);
        }
        preview.Invalidate();
        return preview;
    }

    private static StackPanel CreateSwatch(XamlImage image, Drawing.Color surface, string label)
    {
        AutomationProperties.SetAccessibilityView(image, AccessibilityView.Raw);
        return new StackPanel
        {
            Orientation = Microsoft.UI.Xaml.Controls.Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                new Border
                {
                    Width = 32,
                    Height = 28,
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(Windows.UI.Color.FromArgb(surface.A, surface.R, surface.G, surface.B)),
                    Child = image,
                },
                new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center },
            },
        };
    }

    private sealed record Choice(Runner? BuiltIn, string? CustomName);
    private sealed record PreviewFrame(WriteableBitmap Light, WriteableBitmap Dark);
}
#endif
