// Copyright 2020 Takuto Nakamura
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

#if WINUI_TRAY_PROTOTYPE
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RunCat365.Properties;
using Windows.Graphics;
using FormsApplication = System.Windows.Forms.Application;
using XamlButton = Microsoft.UI.Xaml.Controls.Button;
using XamlComboBox = Microsoft.UI.Xaml.Controls.ComboBox;
using XamlWindow = Microsoft.UI.Xaml.Window;

namespace RunCat365;

internal sealed class TrayInformationWindow : XamlWindow
{
    private readonly Grid systemInfoCards = new();
    private int renderedSystemInfoColumnCount;
    private readonly List<Action> refreshSettings = [];
    private readonly List<(string Title, string Summary, List<string> Details)> systemInfoSections = [];
    private readonly Dictionary<string, UIElement> pages = [];
    private readonly Dictionary<string, XamlButton> navigationButtons = [];
    private readonly Dictionary<string, Border> navigationIndicators = [];
    private readonly Grid pageHost = new();
    private XamlButton? selectedNavigationButton;
    private bool updatingSettings;
    private bool lifecycleAttached;

    internal TrayInformationWindow(ToolStripMenuItem[] settings, string initialSystemInfo, Action openProjectPage)
    {
        Title = $"{Strings.Menu_Information} - {Strings.Menu_Settings} - {FormsApplication.ProductName}";
        SystemBackdrop = new MicaBackdrop();
        RefreshSystemInfo(initialSystemInfo);
        pages["info"] = CreatePage(Strings.Menu_Information, systemInfoCards);
        pages["settings"] = CreatePage(Strings.Menu_Settings, CreateSettingsPage(settings));
        pages["about"] = CreatePage(Strings.Menu_About, CreateAboutPage(openProjectPage));
        systemInfoCards.SizeChanged += (_, _) => RenderSystemInfoCards();

        var navigation = new StackPanel
        {
            Padding = new Thickness(16, 20, 16, 16),
            Spacing = 8,
            Width = 220,
        };
        navigation.Children.Add(new TextBlock
        {
            Text = FormsApplication.ProductName,
            FontSize = 18,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Margin = new Thickness(12, 0, 12, 16),
        });
        var informationButton = CreateNavigationButton(Strings.Menu_Information, Symbol.Help, "info");
        var settingsButton = CreateNavigationButton(Strings.Menu_Settings, Symbol.Setting, "settings");
        var aboutButton = CreateNavigationButton(Strings.Menu_About, Symbol.Contact, "about");
        navigation.Children.Add(informationButton);
        navigation.Children.Add(settingsButton);
        navigation.Children.Add(aboutButton);

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(navigation);
        var content = new Border
        {
            Padding = new Thickness(8),
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch,
            Child = pageHost,
        };
        Grid.SetColumn(content, 1);
        root.Children.Add(content);
        Content = root;

        NavigateToPage("info");


        RefreshSettings();
    }

    internal void InitializeNativeWindowLifecycle()
    {
        if (lifecycleAttached) return;
        AppWindow.Resize(new SizeInt32(900, 680));
        AppWindow.Closing += OnAppWindowClosing;
        lifecycleAttached = true;
    }

    internal void ShowOrActivate()
    {
        if (!AppWindow.IsVisible) AppWindow.Show();
        Activate();
    }

    private static UIElement CreatePage(string title, UIElement content)
    {
        var layout = new StackPanel
        {
            Padding = new Thickness(32, 28, 32, 32),
            Spacing = 24,
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch,
        };
        layout.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 26,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        });
        layout.Children.Add(content);
        return new ScrollViewer
        {
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Top,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Disabled,
            Content = layout,
        };
    }

    private Grid CreateNavigationButton(string title, Symbol icon, string pageName)
    {
        var button = new XamlButton
        {
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left,
            Padding = new Thickness(16, 10, 12, 10),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0)),
            Content = new StackPanel
            {
                Orientation = Microsoft.UI.Xaml.Controls.Orientation.Horizontal,
                Spacing = 12,
                Children =
                {
                    new SymbolIcon(icon),
                    new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center },
                },
            },
        };
        navigationButtons.Add(pageName, button);
        button.Click += (_, _) => NavigateToPage(pageName);

        var indicator = new Border
        {
            Width = 3,
            Height = 20,
            CornerRadius = new CornerRadius(4),
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        navigationIndicators.Add(pageName, indicator);
        var item = new Grid();
        item.Children.Add(button);
        item.Children.Add(indicator);
        return item;
    }

    internal void NavigateToPage(string pageName)
    {
        if (!pages.TryGetValue(pageName, out var page) || !navigationButtons.TryGetValue(pageName, out var button)) return;
        pageHost.Children.Clear();
        pageHost.Children.Add(page);
        if (selectedNavigationButton is not null)
            selectedNavigationButton.FontWeight = Microsoft.UI.Text.FontWeights.Normal;
        selectedNavigationButton = button;
        selectedNavigationButton.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        foreach (var (name, navigationButton) in navigationButtons)
        {
            var selected = ReferenceEquals(navigationButton, button);
            navigationButton.Background = selected
                ? GetThemeBrush("SubtleFillColorSecondaryBrush", Windows.UI.Color.FromArgb(0x24, 128, 128, 128))
                : new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
            var indicator = navigationIndicators[name];
            indicator.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            if (selected) indicator.Background = GetThemeBrush("AccentFillColorDefaultBrush", Windows.UI.Color.FromArgb(255, 0, 103, 192));
        }
    }

    private UIElement CreateSettingsPage(ToolStripMenuItem[] settings)
    {
        var rows = new StackPanel();
        for (var i = 0; i < settings.Length; i++)
        {
            if (i > 0)
                rows.Children.Add(new Border
                {
                    Height = 1,
                    Margin = new Thickness(16, 0, 16, 0),
                    Background = GetThemeBrush("CardStrokeColorDefaultBrush", Windows.UI.Color.FromArgb(0x30, 128, 128, 128)),
                });
            rows.Children.Add(CreateSettingRow(settings[i]));
        }
        return CreateCard(rows);
    }

    private UIElement CreateAboutPage(Action openProjectPage)
    {
        var layout = new StackPanel { Padding = new Thickness(20), Spacing = 16 };
        layout.Children.Add(new TextBlock
        {
            Text = $"{FormsApplication.ProductName} v{FormsApplication.ProductVersion}",
            FontSize = 20,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        });
        layout.Children.Add(new TextBlock
        {
            Text = "Fork: PremiumCPST",
            Opacity = 0.82,
            TextWrapping = TextWrapping.Wrap,
        });
        layout.Children.Add(new TextBlock
        {
            Text = Strings.About_AIAssisted,
            Opacity = 0.82,
            TextWrapping = TextWrapping.Wrap,
        });
        layout.Children.Add(new HyperlinkButton
        {
            Content = $"{Strings.About_Upstream}: Takuto Nakamura / Studio Kyome",
            NavigateUri = new Uri("https://github.com/runcat-dev/RunCat365"),
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left,
        });
        var projectPage = new XamlButton { Content = Strings.Menu_OpenProjectPage };
        ApplyNativeSurfaceStyle(projectPage);
        projectPage.Click += (sender, e) => openProjectPage();
        layout.Children.Add(projectPage);
        return CreateCard(layout);
    }

    private UIElement CreateSettingRow(ToolStripMenuItem setting)
    {
        var row = new Grid { RowSpacing = 4 };
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(new TextBlock { Text = setting.Text, TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrWhiteSpace(setting.ToolTipText))
            label.Children.Add(new TextBlock
            {
                Text = setting.ToolTipText,
                Opacity = 0.75,
                TextWrapping = TextWrapping.Wrap,
            });
        row.Children.Add(label);

        FrameworkElement control = setting.HasDropDownItems ? CreateChoices(setting) : CreateCheckBox(setting);
        control.VerticalAlignment = VerticalAlignment.Center;
        row.SizeChanged += (_, _) =>
        {
            var narrow = row.ActualWidth < 420;
            Grid.SetRow(control, narrow ? 1 : 0);
            Grid.SetColumn(control, narrow ? 0 : 1);
            control.HorizontalAlignment = narrow
                ? Microsoft.UI.Xaml.HorizontalAlignment.Left
                : Microsoft.UI.Xaml.HorizontalAlignment.Right;
        };
        Grid.SetColumn(control, 1);
        row.Children.Add(control);
        return new Border { Padding = new Thickness(20, 16, 20, 16), Child = row };
    }

    private static Border CreateCard(UIElement content) => new()
    {
        Background = GetThemeBrush("CardBackgroundFillColorDefaultBrush", Windows.UI.Color.FromArgb(0x18, 128, 128, 128)),
        BorderBrush = GetThemeBrush("CardStrokeColorDefaultBrush", Windows.UI.Color.FromArgb(0x40, 128, 128, 128)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(4),
        Child = content,
    };

    private static Microsoft.UI.Xaml.Media.Brush GetThemeBrush(string key, Windows.UI.Color fallback) =>
        Microsoft.UI.Xaml.Application.Current.Resources.TryGetValue(key, out var value) && value is Microsoft.UI.Xaml.Media.Brush brush
            ? brush
            : new SolidColorBrush(fallback);

    private static void ApplyNativeSurfaceStyle(Microsoft.UI.Xaml.Controls.Control control)
    {
        control.CornerRadius = new CornerRadius(4);
        control.BorderThickness = new Thickness(1);
        if (TryGetThemeBrush("ControlFillColorDefaultBrush") is { } fill)
            control.Background = fill;
        if (TryGetThemeBrush("ControlStrokeColorDefaultBrush") is { } stroke)
            control.BorderBrush = stroke;
    }

    private static Microsoft.UI.Xaml.Media.Brush? TryGetThemeBrush(string key) =>
        Microsoft.UI.Xaml.Application.Current.Resources.TryGetValue(key, out var value)
            ? value as Microsoft.UI.Xaml.Media.Brush
            : null;

    private XamlComboBox CreateChoices(ToolStripMenuItem setting)
    {
        var options = setting.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
        var choices = new XamlComboBox { MinWidth = 180 };
        ApplyNativeSurfaceStyle(choices);
        foreach (var option in options) choices.Items.Add(option.Text);
        refreshSettings.Add(() => choices.SelectedIndex = Array.FindIndex(options, option => option.Checked));
        choices.SelectionChanged += (sender, e) =>
        {
            if (updatingSettings || choices.SelectedIndex < 0) return;
            var option = options[choices.SelectedIndex];
            if (!option.Checked) option.PerformClick();
        };
        return choices;
    }

    private Microsoft.UI.Xaml.Controls.CheckBox CreateCheckBox(ToolStripMenuItem setting)
    {
        var checkBox = new Microsoft.UI.Xaml.Controls.CheckBox
        {
            Width = 32,
            Height = 32,
            MinWidth = 32,
            MinHeight = 32,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(4),
            IsThreeState = false,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(checkBox, setting.Text);
        refreshSettings.Add(() => checkBox.IsChecked = setting.Checked);
        checkBox.Checked += (sender, e) => ApplyCheckBoxChange(checkBox, setting);
        checkBox.Unchecked += (sender, e) => ApplyCheckBoxChange(checkBox, setting);
        return checkBox;
    }

    private void ApplyCheckBoxChange(Microsoft.UI.Xaml.Controls.CheckBox checkBox, ToolStripMenuItem setting)
    {
        if (updatingSettings || checkBox.IsChecked == setting.Checked) return;
        setting.PerformClick();
        RefreshSettings();
    }

    internal void RefreshSettings()
    {
        updatingSettings = true;
        try
        {
            foreach (var refresh in refreshSettings) refresh();
        }
        finally
        {
            updatingSettings = false;
        }
    }

    internal void SetSystemInfo(string text) => RefreshSystemInfo(text);

    private void RefreshSystemInfo(string text)
    {
        var labels = new[]
        {
            Strings.SystemInfo_CPU,
            Strings.SystemInfo_GPU,
            Strings.SystemInfo_Memory,
            Strings.SystemInfo_Temperature,
            Strings.SystemInfo_Storage,
            Strings.SystemInfo_Network,
        };
        systemInfoSections.Clear();
        List<string>? currentDetails = null;

        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var normalizedLine = line.TrimEnd('\r');
            var label = labels.FirstOrDefault(candidate => normalizedLine.StartsWith($"{candidate}:", StringComparison.Ordinal));
            if (label is not null)
            {
                var summary = normalizedLine[(label.Length + 1)..].Trim();
                currentDetails = [];
                systemInfoSections.Add((label, summary, currentDetails));
            }
            else if (currentDetails is not null)
            {
                currentDetails.Add(StripTreePrefix(normalizedLine));
            }
        }

        if (systemInfoSections.Count == 0)
        {
            systemInfoSections.Add((Strings.Menu_Information, string.Empty, text.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList()));
        }

        RenderSystemInfoCards(forceRefresh: true);
    }

    private void RenderSystemInfoCards(bool forceRefresh = false)
    {
        var columns = systemInfoCards.ActualWidth < 560 ? 1 : 2;
        if (!forceRefresh && columns == renderedSystemInfoColumnCount) return;
        renderedSystemInfoColumnCount = columns;

        systemInfoCards.Children.Clear();
        systemInfoCards.RowDefinitions.Clear();
        systemInfoCards.ColumnDefinitions.Clear();
        systemInfoCards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (columns == 2)
            systemInfoCards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        systemInfoCards.ColumnSpacing = 12;
        systemInfoCards.RowSpacing = 12;

        for (var i = 0; i < systemInfoSections.Count; i++)
        {
            var (title, summary, details) = systemInfoSections[i];
            var content = new StackPanel { Margin = new Thickness(20), Spacing = 8 };
            content.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            });
            if (!string.IsNullOrWhiteSpace(summary))
            {
                content.Children.Add(new TextBlock
                {
                    Text = summary,
                    FontSize = 22,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                });
            }
            foreach (var detail in details)
            {
                content.Children.Add(new TextBlock
                {
                    Text = detail,
                    Opacity = 0.86,
                    TextWrapping = TextWrapping.Wrap,
                });
            }

            var row = i / columns;
            if (row >= systemInfoCards.RowDefinitions.Count)
                systemInfoCards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var card = CreateCard(content);
            Grid.SetRow(card, row);
            Grid.SetColumn(card, i % columns);
            systemInfoCards.Children.Add(card);
        }
    }

    private static string StripTreePrefix(string line)
    {
        var start = 0;
        while (start < line.Length && (char.IsWhiteSpace(line[start]) || char.IsBetween(line[start], '\u2500', '\u257F')))
            start++;
        return line[start..].TrimStart();
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (TrayXamlApplication.IsExiting) return;
        args.Cancel = true;
        sender.Hide();
    }


    internal void CloseForApplicationExit() => Close();
}
#endif
