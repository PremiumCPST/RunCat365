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
    private readonly TextBlock systemInfo;
    private readonly List<Action> refreshSettings = [];
    private readonly Dictionary<string, UIElement> pages = [];
    private readonly Dictionary<string, XamlButton> navigationButtons = [];
    private readonly Grid pageHost = new();
    private XamlButton? selectedNavigationButton;
    private bool updatingSettings;
    private bool lifecycleAttached;

    internal TrayInformationWindow(ToolStripMenuItem[] settings, string initialSystemInfo, Action openProjectPage)
    {
        Title = $"{Strings.Menu_Information} - {Strings.Menu_Settings} - {FormsApplication.ProductName}";
        SystemBackdrop = new MicaBackdrop();
        systemInfo = new TextBlock
        {
            Text = initialSystemInfo,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
        };

        pages["info"] = CreatePage(Strings.Menu_Information, systemInfo);
        pages["settings"] = CreateSettingsPage(settings);
        pages["about"] = CreateAboutPage(openProjectPage);

        var navigation = new StackPanel
        {
            Padding = new Thickness(16, 20, 16, 16),
            Spacing = 8,
            Width = 240,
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
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(navigation);
        var content = new Border { Padding = new Thickness(8), Child = pageHost };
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
        var layout = new StackPanel { Padding = new Thickness(28), Spacing = 16 };
        layout.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 28,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        });
        layout.Children.Add(content);
        return new ScrollViewer { Content = layout };
    }

    private XamlButton CreateNavigationButton(string title, Symbol icon, string pageName)
    {
        var button = new XamlButton
        {
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left,
            Padding = new Thickness(12, 10, 12, 10),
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
        return button;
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
    }

    private UIElement CreateSettingsPage(ToolStripMenuItem[] settings)
    {
        var layout = new StackPanel { Padding = new Thickness(28), Spacing = 10 };
        layout.Children.Add(new TextBlock
        {
            Text = Strings.Menu_Settings,
            FontSize = 28,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        });
        foreach (var setting in settings)
        {
            layout.Children.Add(setting.HasDropDownItems ? CreateChoices(setting) : CreateCheckBox(setting));
        }
        return new ScrollViewer { Content = layout };
    }

    private UIElement CreateAboutPage(Action openProjectPage)
    {
        var layout = new StackPanel { Padding = new Thickness(28), Spacing = 12 };
        layout.Children.Add(new TextBlock
        {
            Text = Strings.Menu_About,
            FontSize = 28,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        });
        layout.Children.Add(new TextBlock { Text = $"{FormsApplication.ProductName} v{FormsApplication.ProductVersion}" });
        layout.Children.Add(new TextBlock { Text = "Fork: PremiumCPST" });
        layout.Children.Add(new TextBlock { Text = Strings.About_AIAssisted, TextWrapping = TextWrapping.Wrap });
        layout.Children.Add(new HyperlinkButton
        {
            Content = $"{Strings.About_Upstream}: Takuto Nakamura / Studio Kyome",
            NavigateUri = new Uri("https://github.com/runcat-dev/RunCat365"),
        });
        var projectPage = new XamlButton { Content = Strings.Menu_OpenProjectPage };
        projectPage.Click += (sender, e) => openProjectPage();
        layout.Children.Add(projectPage);
        return new ScrollViewer { Content = layout };
    }

    private XamlComboBox CreateChoices(ToolStripMenuItem setting)
    {
        var options = setting.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
        var choices = new XamlComboBox { Header = setting.Text, MinWidth = 180 };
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
        var checkBox = new Microsoft.UI.Xaml.Controls.CheckBox { Content = setting.Text };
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

    internal void SetSystemInfo(string text) => systemInfo.Text = text;

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (TrayXamlApplication.IsExiting) return;
        args.Cancel = true;
        sender.Hide();
    }


    internal void CloseForApplicationExit() => Close();
}
#endif
