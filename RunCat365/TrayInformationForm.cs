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

using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using RunCat365.Properties;
using Windows.Graphics;
using FormsApplication = System.Windows.Forms.Application;
using XamlButton = Microsoft.UI.Xaml.Controls.Button;
using XamlComboBox = Microsoft.UI.Xaml.Controls.ComboBox;

namespace RunCat365
{
    internal sealed class TrayInformationForm : Form
    {
        private readonly ScrollViewer content;
        private readonly TextBlock systemInfo;
        private readonly List<Action> refreshSettings = [];
        private DesktopWindowXamlSource? island;
        private bool updatingSettings;

        internal TrayInformationForm(ToolStripMenuItem[] settings, string initialSystemInfo, Action openProjectPage)
        {
            Text = $"{Strings.Menu_Information} · {Strings.Menu_Settings} — {FormsApplication.ProductName}";
            Icon = Resources.AppIcon;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(480, 640);
            MinimumSize = new Size(320, 320);
            StartPosition = FormStartPosition.CenterScreen;

            var layout = new StackPanel { Padding = new Thickness(24), Spacing = 16 };
            layout.Children.Add(new TextBlock { Text = Strings.Menu_Information, FontSize = 24 });
            systemInfo = new TextBlock
            {
                Text = initialSystemInfo,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            };
            layout.Children.Add(systemInfo);
            var projectPage = new XamlButton { Content = Strings.Menu_OpenProjectPage };
            projectPage.Click += (sender, e) => openProjectPage();
            layout.Children.Add(new TextBlock { Text = Strings.Menu_Settings, FontSize = 24 });
            foreach (var setting in settings)
            {
                layout.Children.Add(setting.HasDropDownItems ? CreateChoices(setting) : CreateCheckBox(setting));
            }

            layout.Children.Add(new TextBlock { Text = Strings.Menu_About, FontSize = 24 });
            layout.Children.Add(new TextBlock { Text = $"{FormsApplication.ProductName} v{FormsApplication.ProductVersion}" });
            layout.Children.Add(new TextBlock { Text = "Fork: PremiumCPST" });
            layout.Children.Add(new TextBlock { Text = Strings.About_AIAssisted, TextWrapping = TextWrapping.Wrap });
            layout.Children.Add(new HyperlinkButton
            {
                Content = $"{Strings.About_Upstream}: Takuto Nakamura / Studio Kyome",
                NavigateUri = new Uri("https://github.com/runcat-dev/RunCat365"),
            });
            layout.Children.Add(projectPage);
            content = new ScrollViewer { Content = layout };
            RefreshSettings();
        }

        private XamlComboBox CreateChoices(ToolStripMenuItem setting)
        {
            var options = setting.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
            var choices = new XamlComboBox { Header = setting.Text, MinWidth = 180 };
            foreach (var option in options)
            {
                choices.Items.Add(option.Text);
            }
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
            void OnCheckedChanged(object sender, RoutedEventArgs e)
            {
                if (updatingSettings || checkBox.IsChecked == setting.Checked) return;
                setting.PerformClick();
                RefreshSettings();
            }
            checkBox.Checked += OnCheckedChanged;
            checkBox.Unchecked += OnCheckedChanged;
            return checkBox;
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

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            island = new DesktopWindowXamlSource();
            island.Initialize(Win32Interop.GetWindowIdFromWindow(Handle));
            island.SystemBackdrop = new DesktopAcrylicBackdrop();
            island.Content = content;
            ResizeIsland();
        }

        protected override void OnClientSizeChanged(EventArgs e)
        {
            base.OnClientSizeChanged(e);
            ResizeIsland();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (island is { HasFocus: false })
            {
                island.NavigateFocus(new XamlSourceFocusNavigationRequest(XamlSourceFocusNavigationReason.First));
            }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            island?.Dispose();
            island = null;
            base.OnHandleDestroyed(e);
        }

        private void ResizeIsland()
        {
            if (ClientSize.Width > 0 && ClientSize.Height > 0)
            {
                island?.SiteBridge.MoveAndResize(new RectInt32(0, 0, ClientSize.Width, ClientSize.Height));
            }
        }
    }
}
