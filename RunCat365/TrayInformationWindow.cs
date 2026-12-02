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
using XamlNavigationView = Microsoft.UI.Xaml.Controls.NavigationView;
using XamlNavigationViewItem = Microsoft.UI.Xaml.Controls.NavigationViewItem;
using XamlWindow = Microsoft.UI.Xaml.Window;

namespace RunCat365;

internal sealed class TrayInformationWindow : XamlWindow
{
    private readonly TextBlock systemInfo;
    private readonly List<Action> refreshSettings = [];
    private readonly Dictionary<string, UIElement> pages = [];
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

        var informationItem = new XamlNavigationViewItem
        {
            Content = Strings.Menu_Information,
            Icon = new SymbolIcon(Symbol.Help),
            Tag = "info",
        };
        var settingsItem = new XamlNavigationViewItem
        {
            Content = Strings.Menu_Settings,
            Icon = new SymbolIcon(Symbol.Setting),
            Tag = "settings",
        };
        var aboutItem = new XamlNavigationViewItem
        {
            Content = Strings.Menu_About,
            Icon = new SymbolIcon(Symbol.Contact),
            Tag = "about",
        };
        var navigation = new XamlNavigationView
        {
            PaneDisplayMode = NavigationViewPaneDisplayMode.Left,
            IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed,
            IsPaneToggleButtonVisible = false,
            IsSettingsVisible = false,
            Header = FormsApplication.ProductName,
        };
        navigation.MenuItems.Add(informationItem);
        navigation.MenuItems.Add(settingsItem);
        navigation.MenuItems.Add(aboutItem);
        navigation.SelectionChanged += (sender, args) =>
        {
            if (args.SelectedItemContainer?.Tag is string pageName && pages.TryGetValue(pageName, out var page))
            {
                navigation.Content = page;
            }
        };
        navigation.Content = pages["info"];
        // Wait until the NavigationView template is applied before selecting its initial item.
        navigation.Loaded += (_, _) => navigation.SelectedItem = informationItem;
        Content = navigation;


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
