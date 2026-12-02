using Windows.UI.ViewManagement;

namespace RunCat365;

internal static class WindowsMotion
{
    internal static UISettings Settings { get; } = new();

    internal static bool AnimationsEnabled => Settings.AnimationsEnabled;
}
