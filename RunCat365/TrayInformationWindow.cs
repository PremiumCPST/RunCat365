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
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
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
    private readonly List<MetricCard> metricCards = [];
    private readonly List<Action> refreshSettings = [];
    private readonly Dictionary<string, UIElement> pages = [];
    private readonly Dictionary<string, ToggleButton> navigationButtons = [];
    private readonly TrayRunnerPicker runnerPicker;
    private readonly Func<(Runner BuiltIn, string? Custom)> getSelectedRunner;
    private readonly Grid root = new();
    private readonly Grid navigation = new();
    private readonly Grid pageHost = new();
    private readonly TextBlock appName = new();
    private readonly TextBlock informationStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock settingsError = new() { Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap };
    private readonly SolidColorBrush cardFill = new();
    private readonly SolidColorBrush cardStroke = new();
    private readonly SolidColorBrush controlFill = new();
    private readonly SolidColorBrush controlStroke = new();
    private string? latestSystemInfo;
    private string? renderedSystemInfo;
    private string activePage = "info";
    private bool hasRenderedSystemInfo;
    private bool updatingSettings;
    private bool lifecycleAttached;
    private bool? compactNavigation;
    private int metricColumnCount;

    internal TrayInformationWindow(ToolStripMenuItem[] settings, string? initialSystemInfo, Action openProjectPage,
        Action openCustomRunners, Theme manualTheme, CustomRunnerRepository runnerRepository,
        Func<(Runner BuiltIn, string? Custom)> getSelectedRunner, Func<Runner?, string?, bool> activateRunner)
    {
        Title = FormsApplication.ProductName;
        SystemBackdrop = new MicaBackdrop();
        AppWindow.SetIcon(Microsoft.UI.Win32Interop.GetIconIdFromIcon(Resources.AppIcon.Handle));
        latestSystemInfo = initialSystemInfo;
        this.getSelectedRunner = getSelectedRunner;
        runnerPicker = new TrayRunnerPicker(runnerRepository, activateRunner, Strings.Settings_UseRunner,
            Strings.Settings_RunnerPreviewUnavailable, Strings.Settings_CustomRunnerOption);
        runnerPicker.ApplyControlSurface(ApplyControlSurface);

        pages["info"] = CreatePage(Strings.Menu_Information, new StackPanel
        {
            Children = { informationStatus, systemInfoCards },
        });
        pages["settings"] = CreatePage(Strings.Menu_Settings, CreateSettingsPage(settings, openCustomRunners));
        pages["about"] = CreatePage(Strings.Menu_About, CreateAboutPage(openProjectPage));
        systemInfoCards.SizeChanged += (_, _) => LayoutMetrics();

        appName.Text = FormsApplication.ProductName;
        appName.FontSize = 18;
        appName.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        appName.Margin = new Thickness(12, 8, 0, 16);
        navigation.Children.Add(appName);
        navigation.Children.Add(CreateNavigationButton(Strings.Menu_Information, Symbol.ViewAll, "info"));
        navigation.Children.Add(CreateNavigationButton(Strings.Menu_Settings, Symbol.Setting, "settings"));
        navigation.Children.Add(CreateNavigationButton(Strings.Menu_About, Symbol.Help, "about"));
        root.Children.Add(navigation);
        root.Children.Add(pageHost);
        root.SizeChanged += (_, args) => LayoutNavigation(args.NewSize.Width < 680);
        root.ActualThemeChanged += (_, _) => UpdateCardColors();
        LayoutNavigation(false);
        Content = root;
        ApplyTheme(manualTheme);
        NavigateToPage("info");
        RefreshSettings();
    }

    internal void ApplyTheme(Theme theme)
    {
        root.RequestedTheme = theme switch
        {
            Theme.Light => ElementTheme.Light,
            Theme.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            AppWindow.TitleBar.PreferredTheme = theme switch
            {
                Theme.Light => TitleBarTheme.Light,
                Theme.Dark => TitleBarTheme.Dark,
                _ => TitleBarTheme.UseDefaultAppMode,
            };
        }
        UpdateCardColors();
    }

    private void UpdateCardColors()
    {
        var dark = root.ActualTheme == ElementTheme.Dark;
        if (SystemInformation.HighContrast)
        {
            cardFill.Color = ToWindowsColor(SystemColors.Window);
            cardStroke.Color = ToWindowsColor(SystemColors.WindowText);
            controlFill.Color = ToWindowsColor(SystemColors.Control);
            controlStroke.Color = ToWindowsColor(SystemColors.ControlText);
        }
        else
        {
            cardFill.Color = dark ? Windows.UI.Color.FromArgb(220, 43, 43, 43) : Windows.UI.Color.FromArgb(188, 255, 255, 255);
            cardStroke.Color = dark ? Windows.UI.Color.FromArgb(36, 255, 255, 255) : Windows.UI.Color.FromArgb(26, 0, 0, 0);
            controlFill.Color = dark ? Windows.UI.Color.FromArgb(255, 53, 53, 53) : Windows.UI.Color.FromArgb(255, 253, 253, 253);
            controlStroke.Color = dark ? Windows.UI.Color.FromArgb(255, 99, 99, 99) : Windows.UI.Color.FromArgb(255, 138, 138, 138);
        }
    }

    private static Windows.UI.Color ToWindowsColor(Color color) => Windows.UI.Color.FromArgb(color.A, color.R, color.G, color.B);

    internal void ShowOrActivate()
    {
        if (lifecycleAttached && !AppWindow.IsVisible) AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }
        Activate();
        if (!lifecycleAttached)
        {
            var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
            var scale = root.XamlRoot?.RasterizationScale ?? 1;
            AppWindow.Resize(new SizeInt32(Math.Min((int)(930 * scale), area.Width),
                Math.Min((int)(700 * scale), area.Height)));
            AppWindow.Closing += OnAppWindowClosing;
            lifecycleAttached = true;
        }
        if (activePage == "info") RefreshSystemInfo();
        runnerPicker.SetActive(activePage == "settings");
    }

    private void LayoutNavigation(bool compact)
    {
        if (compactNavigation == compact) return;
        compactNavigation = compact;
        root.RowDefinitions.Clear();
        root.ColumnDefinitions.Clear();
        navigation.RowDefinitions.Clear();
        navigation.ColumnDefinitions.Clear();
        navigation.Padding = compact ? new Thickness(12, 12, 12, 0) : new Thickness(16, 20, 12, 0);
        navigation.RowSpacing = 4;
        navigation.ColumnSpacing = 4;
        appName.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;

        if (compact)
        {
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            foreach (var _ in navigationButtons)
                navigation.ColumnDefinitions.Add(new ColumnDefinition());
        }
        else
        {
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(204) });
            root.ColumnDefinitions.Add(new ColumnDefinition());
            for (var i = 0; i <= navigationButtons.Count; i++)
                navigation.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        var index = 0;
        foreach (var button in navigationButtons.Values)
        {
            Grid.SetRow(button, compact ? 0 : index + 1);
            Grid.SetColumn(button, compact ? index : 0);
            index++;
        }
        Grid.SetRow(pageHost, compact ? 1 : 0);
        Grid.SetColumn(pageHost, compact ? 0 : 1);
    }

    private static UIElement CreatePage(string title, UIElement content)
    {
        var layout = new StackPanel
        {
            Padding = new Thickness(24, 24, 24, 28),
            Spacing = 16,
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch,
        };
        var heading = new TextBlock
        {
            Text = title,
            FontSize = 28,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        layout.Children.Add(heading);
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

    private ToggleButton CreateNavigationButton(string title, Symbol icon, string pageName)
    {
        var label = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var glyph = new SymbolIcon(icon);
        var content = new Grid { ColumnSpacing = 8, Children = { glyph, label } };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(label, 1);
        var button = new ToggleButton
        {
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left,
            Padding = new Thickness(10, 8, 10, 8),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0)),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(4),
            MinHeight = 40,
            Content = content,
        };
        AutomationProperties.SetName(button, title);
        navigationButtons.Add(pageName, button);
        button.Click += (_, _) => NavigateToPage(pageName);
        return button;
    }

    internal void NavigateToPage(string pageName)
    {
        if (pageHost.Children.Count == 0 || activePage != pageName)
        {
            pageHost.Children.Clear();
            pageHost.Children.Add(pages[pageName]);
            activePage = pageName;
        }
        foreach (var (name, navigationButton) in navigationButtons)
        {
            navigationButton.IsChecked = name == activePage;
        }
        if (activePage == "info") RefreshSystemInfo();
        if (activePage == "settings") RefreshSettings();
        runnerPicker.SetActive(activePage == "settings" && lifecycleAttached && AppWindow.IsVisible);
    }

    private UIElement CreateSettingsPage(ToolStripMenuItem[] settings, Action openCustomRunners)
    {
        var rows = new StackPanel { Spacing = 8 };
        rows.Children.Add(CreateCard(runnerPicker.Content));
        foreach (var setting in settings)
        {
            rows.Children.Add(CreateSettingRow(setting));
        }
        var runners = CreateActionButton(Strings.Menu_CustomRunners, openCustomRunners);
        runners.Margin = new Thickness(0, 8, 0, 0);
        settingsError.Text = Strings.Settings_ApplyFailed;
        AutomationProperties.SetLiveSetting(settingsError, AutomationLiveSetting.Polite);
        rows.Children.Add(settingsError);
        rows.Children.Add(runners);
        return rows;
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
            Text = $"{Strings.About_Fork} · PremiumCPST",
            TextWrapping = TextWrapping.Wrap,
        });
        layout.Children.Add(new TextBlock
        {
            Text = Strings.About_AIAssisted,
            TextWrapping = TextWrapping.Wrap,
        });
        layout.Children.Add(new HyperlinkButton
        {
            Content = new TextBlock { Text = $"{Strings.About_Upstream} · Takuto Nakamura / Studio Kyome", TextWrapping = TextWrapping.Wrap },
            NavigateUri = new Uri("https://github.com/runcat-dev/RunCat365"),
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left,
        });
        layout.Children.Add(CreateActionButton(Strings.Menu_OpenProjectPage, openProjectPage));
        return CreateCard(layout);
    }

    private UIElement CreateSettingRow(ToolStripMenuItem setting)
    {
        var row = new Grid { RowSpacing = 8, ColumnSpacing = 16, Padding = new Thickness(16, 12, 16, 12) };
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var settingLabel = new TextBlock { Text = setting.Text, TextWrapping = TextWrapping.Wrap };
        label.Children.Add(settingLabel);
        if (!string.IsNullOrWhiteSpace(setting.ToolTipText))
            label.Children.Add(new TextBlock
            {
                Text = setting.ToolTipText,
                TextWrapping = TextWrapping.Wrap,
            });
        row.Children.Add(label);

        FrameworkElement control = setting.HasDropDownItems ? CreateChoices(setting) : CreateToggle(setting);
        AutomationProperties.SetLabeledBy(control, settingLabel);
        AutomationProperties.SetName(control, setting.Text);
        control.VerticalAlignment = VerticalAlignment.Center;
        row.SizeChanged += (_, _) =>
        {
            var narrow = row.ActualWidth < 420;
            Grid.SetRow(control, narrow ? 1 : 0);
            Grid.SetColumn(control, narrow ? 0 : 1);
            Grid.SetColumnSpan(control, narrow ? 2 : 1);
            control.HorizontalAlignment = narrow
                ? Microsoft.UI.Xaml.HorizontalAlignment.Left
                : Microsoft.UI.Xaml.HorizontalAlignment.Right;
        };
        Grid.SetColumn(control, 1);
        row.Children.Add(control);
        return CreateCard(row);
    }

    private Border CreateCard(UIElement? content = null) => new()
    {
        Background = cardFill,
        BorderBrush = cardStroke,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Child = content,
    };

    private XamlButton CreateActionButton(string label, Action action)
    {
        var button = new XamlButton { Content = label };
        ApplyControlSurface(button);
        button.Click += (_, _) => action();
        return button;
    }

    private void ApplyControlSurface(Microsoft.UI.Xaml.Controls.Control control)
    {
        control.MinHeight = 36;
        control.Padding = new Thickness(12, 6, 12, 6);
        control.CornerRadius = new CornerRadius(4);
        control.BorderThickness = new Thickness(1);
        control.Background = controlFill;
        control.BorderBrush = controlStroke;
    }

    private XamlComboBox CreateChoices(ToolStripMenuItem setting)
    {
        var options = setting.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
        var choices = new XamlComboBox { MinWidth = 144 };
        ApplyControlSurface(choices);
        FluentChoiceStyle.Apply(choices);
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

    private ToggleSwitch CreateToggle(ToolStripMenuItem setting)
    {
        var toggle = new ToggleSwitch
        {
            MinWidth = 0,
            MinHeight = 36,
            Width = 56,
            OnContent = null,
            OffContent = null,
        };
        refreshSettings.Add(() => toggle.IsOn = setting.Checked);
        toggle.Toggled += (_, _) => ApplyToggleChange(toggle, setting);
        return toggle;
    }

    private void ApplyToggleChange(ToggleSwitch toggle, ToolStripMenuItem setting)
    {
        if (updatingSettings || toggle.IsOn == setting.Checked) return;
        var requested = toggle.IsOn;
        setting.PerformClick();
        var failed = requested != setting.Checked;
        settingsError.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
        if (failed)
        {
            FrameworkElementAutomationPeer.CreatePeerForElement(settingsError)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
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
        if (activePage == "settings")
        {
            var (builtIn, custom) = getSelectedRunner();
            runnerPicker.Refresh(builtIn, custom);
        }
    }

    internal void RefreshRunnerMotionPreference() => runnerPicker.RefreshMotionPreference();

    internal void SetSystemInfo(string? text)
    {
        latestSystemInfo = text;
        if (activePage == "info" && AppWindow.IsVisible) RefreshSystemInfo();
    }

    private void RefreshSystemInfo()
    {
        if (hasRenderedSystemInfo && latestSystemInfo == renderedSystemInfo) return;
        hasRenderedSystemInfo = true;
        renderedSystemInfo = latestSystemInfo;
        var sections = ParseSystemInfo(latestSystemInfo);
        informationStatus.Visibility = sections.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        informationStatus.Text = latestSystemInfo is null ? Strings.Information_Loading : Strings.Information_Unavailable;
        if (sections.Count != metricCards.Count || sections.Where((section, i) => section.Title != metricCards[i].Title).Any())
        {
            metricCards.Clear();
            systemInfoCards.Children.Clear();
            foreach (var section in sections)
            {
                var card = new MetricCard(section.Title, CreateCard());
                metricCards.Add(card);
                systemInfoCards.Children.Add(card.Container);
            }
            LayoutMetrics(force: true);
        }
        for (var index = 0; index < sections.Count; index++)
        {
            var section = sections[index];
            metricCards[index].Update(section);
        }
    }

    private sealed record MetricSection(string Title, string Value, string Caption, List<string> Details);

    private static List<MetricSection> ParseSystemInfo(string? text)
    {
        List<MetricSection> sections = [];
        if (string.IsNullOrEmpty(text)) return sections;

        var labels = new[]
        {
            Strings.SystemInfo_CPU,
            Strings.SystemInfo_GPU,
            Strings.SystemInfo_Memory,
            Strings.SystemInfo_Temperature,
            Strings.SystemInfo_Storage,
            Strings.SystemInfo_Network,
        };
        List<string>? currentDetails = null;

        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var normalizedLine = line.TrimEnd('\r');
            var label = labels.FirstOrDefault(candidate => normalizedLine.StartsWith($"{candidate}:", StringComparison.Ordinal));
            if (label is not null)
            {
                var summary = normalizedLine[(label.Length + 1)..].Trim();
                currentDetails = [];
                sections.Add(new MetricSection(label, summary, string.Empty, currentDetails));
            }
            else if (currentDetails is not null)
            {
                currentDetails.Add(StripTreePrefix(normalizedLine));
            }
        }

        return sections.Select(PromoteMetricValue).ToList();
    }

    private static MetricSection PromoteMetricValue(MetricSection section)
    {
        if (section.Value.Length != 0 || section.Details.Count == 0) return section;
        if (section.Details is [var onlyDetail] && onlyDetail == Strings.Information_MetricUnavailable)
        {
            section.Details.Clear();
            return section;
        }

        var title = section.Title;
        var mainReading = title == Strings.SystemInfo_GPU ? Strings.SystemInfo_Maximum
            : title == Strings.SystemInfo_Temperature ? Strings.SystemInfo_Average
            : title == Strings.SystemInfo_Network ? Strings.SystemInfo_Received
            : string.Empty;
        var isStorage = title == Strings.SystemInfo_Storage;
        var index = isStorage ? 0 : section.Details.FindIndex(line =>
            mainReading.Length > 0 && line.StartsWith($"{mainReading}:", StringComparison.Ordinal));
        if (index < 0) return section;

        var line = section.Details[index];
        var separator = line.IndexOf(": ", StringComparison.Ordinal);
        if (separator <= 0) return section;
        if (!isStorage) section.Details.RemoveAt(index);
        return section with { Value = line[(separator + 2)..], Caption = line[..separator] };
    }

    private void LayoutMetrics(bool force = false)
    {
        var columns = Math.Clamp((int)((systemInfoCards.ActualWidth + 12) / 208), 1, 3);
        if (!force && columns == metricColumnCount) return;
        metricColumnCount = columns;

        systemInfoCards.RowDefinitions.Clear();
        systemInfoCards.ColumnDefinitions.Clear();
        systemInfoCards.ColumnSpacing = 12;
        systemInfoCards.RowSpacing = 12;
        for (var i = 0; i < columns; i++) systemInfoCards.ColumnDefinitions.Add(new ColumnDefinition());

        for (var i = 0; i < metricCards.Count; i++)
        {
            var row = i / columns;
            if (row >= systemInfoCards.RowDefinitions.Count)
            {
                systemInfoCards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }
            Grid.SetRow(metricCards[i].Container, row);
            Grid.SetColumn(metricCards[i].Container, i % columns);
        }
    }

    private sealed class MetricCard
    {
        private readonly TextBlock summary = new()
        {
            FontSize = 28,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        };
        private readonly TextBlock caption = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock unavailable = new() { Text = Strings.Information_MetricUnavailable, TextWrapping = TextWrapping.Wrap };
        private readonly StackPanel details = new() { Spacing = 4, Visibility = Visibility.Collapsed };
        private readonly FontIcon disclosureGlyph = new() { Glyph = "\uE70D", FontSize = 11 };
        private readonly ToggleButton disclosure = new()
        {
            Padding = new Thickness(8, 4, 8, 4),
            MinHeight = 32,
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0)),
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left,
        };

        internal string Title { get; }
        internal Border Container { get; }

        internal MetricCard(string title, Border container)
        {
            Title = title;
            var heading = new TextBlock
            {
                Text = title,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            };
            AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
            disclosure.Content = new StackPanel
            {
                Orientation = Microsoft.UI.Xaml.Controls.Orientation.Horizontal,
                Spacing = 8,
                Children = { new TextBlock { Text = Strings.Information_Details }, disclosureGlyph },
            };
            AutomationProperties.SetName(disclosure, $"{title} · {Strings.Information_Details}");
            disclosure.Checked += (_, _) => UpdateDisclosure();
            disclosure.Unchecked += (_, _) => UpdateDisclosure();
            Container = container;
            Container.Child = new StackPanel
            {
                Padding = new Thickness(16),
                Spacing = 8,
                Children = { heading, summary, caption, unavailable, disclosure, details },
            };
        }

        internal void Update(MetricSection section)
        {
            summary.Visibility = section.Value.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            caption.Visibility = section.Caption.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (summary.Text != section.Value) summary.Text = section.Value;
            if (caption.Text != section.Caption) caption.Text = section.Caption;
            var lines = section.Details;
            unavailable.Visibility = section.Value.Length == 0 && lines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            while (details.Children.Count > lines.Count) details.Children.RemoveAt(details.Children.Count - 1);
            while (details.Children.Count < lines.Count)
            {
                details.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap });
            }
            for (var i = 0; i < lines.Count; i++)
            {
                var line = (TextBlock)details.Children[i];
                if (line.Text != lines[i]) line.Text = lines[i];
            }
            UpdateDisclosure();
        }

        private void UpdateDisclosure()
        {
            var hasDetails = details.Children.Count > 0;
            var expanded = hasDetails && disclosure.IsChecked == true;
            disclosure.Visibility = hasDetails ? Visibility.Visible : Visibility.Collapsed;
            details.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            disclosureGlyph.Glyph = expanded ? "\uE70E" : "\uE70D";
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
        runnerPicker.SetActive(false);
        args.Cancel = true;
        sender.Hide();
    }


    internal void CloseForApplicationExit()
    {
        runnerPicker.SetActive(false);
        Close();
    }
}
#endif
