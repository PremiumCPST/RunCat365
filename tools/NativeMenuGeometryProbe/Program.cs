using RunCat365;

var passed = 0;
void Check(string name, bool condition)
{
    if (!condition) throw new InvalidOperationException($"FAIL: {name}");
    Console.WriteLine($"PASS: {name}");
    passed++;
}

Check("DWM corner preference attribute is 33", NativeMenuWindowStyler.WindowCornerPreferenceAttribute == 33);
Check("menu requests DWMWCP_ROUND (2)", NativeMenuWindowStyler.RoundedMenuCornerPreference == 2);
Check("null menu HWND skips DWM dispatch", !NativeMenuWindowStyler.ShouldApplyRoundedMenuCorners(IntPtr.Zero, true));
Check("pre-Windows-11 dispatch is skipped", !NativeMenuWindowStyler.ShouldApplyRoundedMenuCorners(new IntPtr(1), false));
Check("valid HWND on supported system dispatches", NativeMenuWindowStyler.ShouldApplyRoundedMenuCorners(new IntPtr(1), true));
Console.WriteLine($"Passed {passed} isolated DWM dispatch checks; DwmSetWindowAttribute was not called.");
