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
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using XamlComboBox = Microsoft.UI.Xaml.Controls.ComboBox;

namespace RunCat365;

internal static class FluentChoiceStyle
{
    internal static void Apply(XamlComboBox choices)
    {
        var resources = choices.Resources;
        resources.ThemeDictionaries["Light"] = PopupColors(250, 216, 31, 238, 230, 220);
        resources.ThemeDictionaries["Dark"] = PopupColors(43, 79, 245, 57, 67, 77);

        var itemStyle = new Style(typeof(ComboBoxItem));
        itemStyle.Setters.Add(new Setter(ComboBoxItem.CornerRadiusProperty, new CornerRadius(4)));
        choices.ItemContainerStyle = itemStyle;
        choices.Loaded += (_, _) => StyleNativePopup(choices);
        choices.DropDownOpened += (_, _) => StyleNativePopup(choices);
    }

    private static void StyleNativePopup(XamlComboBox choices)
    {
        if (FindPart<Popup>(choices, "Popup") is not { Child: { } popupRoot } ||
            FindPart<Border>(popupRoot, "PopupBorder") is not { } surface ||
            surface.CornerRadius.TopLeft == 8)
        {
            return;
        }

        surface.CornerRadius = new CornerRadius(8);
        surface.Padding = new Thickness(4);
    }

    private static T? FindPart<T>(DependencyObject root, string name) where T : FrameworkElement
    {
        if (root is T part && part.Name == name) return part;
        var children = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < children; i++)
        {
            if (FindPart<T>(VisualTreeHelper.GetChild(root, i), name) is { } child)
                return child;
        }
        return null;
    }

    private static ResourceDictionary PopupColors(byte background, byte border, byte foreground,
        byte hover, byte selected, byte active)
    {
        var text = Gray(foreground);
        var hoverFill = Gray(hover);
        var selectionFill = Gray(selected);
        var activeFill = Gray(active);
        return new ResourceDictionary
        {
            ["ComboBoxDropDownBackground"] = Gray(background),
            ["ComboBoxDropDownBorderBrush"] = Gray(border),
            ["ComboBoxDropDownForeground"] = text,
            ["ComboBoxItemBackgroundPointerOver"] = hoverFill,
            ["ComboBoxItemBackgroundPressed"] = activeFill,
            ["ComboBoxItemBackgroundSelected"] = selectionFill,
            ["ComboBoxItemBackgroundSelectedUnfocused"] = selectionFill,
            ["ComboBoxItemBackgroundSelectedPointerOver"] = activeFill,
            ["ComboBoxItemBackgroundSelectedPressed"] = activeFill,
            // The built-in Reveal template uses a separate set of item state brushes.
            ["ComboBoxItemRevealBackgroundPointerOver"] = hoverFill,
            ["ComboBoxItemRevealBackgroundPressed"] = activeFill,
            ["ComboBoxItemRevealBackgroundSelected"] = selectionFill,
            ["ComboBoxItemRevealBackgroundSelectedUnfocused"] = selectionFill,
            ["ComboBoxItemRevealBackgroundSelectedPointerOver"] = activeFill,
            ["ComboBoxItemRevealBackgroundSelectedPressed"] = activeFill,
        };
    }

    private static SolidColorBrush Gray(byte shade) => new(Windows.UI.Color.FromArgb(255, shade, shade, shade));
}
#endif
