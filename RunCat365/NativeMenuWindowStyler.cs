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

using System.Runtime.InteropServices;

namespace RunCat365
{
    internal static class NativeMenuWindowStyler
    {
        internal const uint WindowCornerPreferenceAttribute = 33;
        internal const int RoundedMenuCornerPreference = 2;

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(
            IntPtr hwnd,
            uint attribute,
            ref int value,
            uint valueSize
        );

        internal static bool ShouldApplyRoundedMenuCorners(IntPtr hwnd, bool supportsRoundedCorners) =>
            hwnd != IntPtr.Zero && supportsRoundedCorners;

        internal static void ApplyRoundedMenuCorners(IntPtr hwnd)
        {
            if (!ShouldApplyRoundedMenuCorners(hwnd, OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)))
            {
                return;
            }

            var preference = RoundedMenuCornerPreference;
            _ = DwmSetWindowAttribute(
                hwnd,
                WindowCornerPreferenceAttribute,
                ref preference,
                sizeof(int)
            );
        }
    }
}
