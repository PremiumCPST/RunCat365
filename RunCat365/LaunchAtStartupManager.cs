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

using Microsoft.Win32;
using Windows.ApplicationModel;

namespace RunCat365
{
    internal interface ILaunchAtStartupManager
    {
        bool GetEnabled();
        bool Toggle(bool currentlyEnabled);
    }

    internal sealed class PackagedLaunchAtStartupManager : ILaunchAtStartupManager
    {
        private static StartupTask? startupTask;

        public bool GetEnabled()
        {
            startupTask ??= Task.Run(async () => await StartupTask.GetAsync("RunCatStartup")).Result;
            if (startupTask is null) return false;
            if (startupTask.State == StartupTaskState.Enabled) return true;
            return false;
        }

        public bool Toggle(bool currentlyEnabled)
        {
            startupTask ??= Task.Run(async () => await StartupTask.GetAsync("RunCatStartup")).Result;
            if (currentlyEnabled)
            {
                if (startupTask.State == StartupTaskState.Enabled) startupTask.Disable();
                return true;
            }
            else
            {
                switch (startupTask.State)
                {
                    case StartupTaskState.Enabled:
                        return true;
                    case StartupTaskState.Disabled:
                        var newStartupState = Task.Run(async () => await startupTask.RequestEnableAsync()).Result;
                        if (newStartupState == StartupTaskState.Enabled)
                        {
                            return true;
                        }
                        else
                        {
                            throw new InvalidOperationException("Launch at Startup could not be activated.");
                        }
                    case StartupTaskState.DisabledByUser:
                        throw new InvalidOperationException("Launch at startup was disabled by the user, enable it in Task Manager > Startup, search RunCat 365 and enable it.");
                    case StartupTaskState.DisabledByPolicy:
                        throw new InvalidOperationException("Launch at startup was disabled by policy.");
                    default:
                        return false;
                }
            }
        }
    }

    internal sealed class UnpackagedLaunchAtStartupManager : ILaunchAtStartupManager
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public bool GetEnabled()
        {
            var productName = Application.ProductName;
            var fileName = Environment.ProcessPath;
            if (productName is null || fileName is null) return false;

            using var rKey = Registry.CurrentUser.OpenSubKey(RunKey);
            var command = (rKey?.GetValue(productName) as string)?.Trim();
            return string.Equals(command, fileName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(command, $"\"{fileName}\"", StringComparison.OrdinalIgnoreCase)
                || string.Equals(command, StartupCommand(fileName), StringComparison.OrdinalIgnoreCase);
        }

        public bool Toggle(bool currentlyEnabled)
        {
            var productName = Application.ProductName;
            if (productName is null) return false;
            if (currentlyEnabled)
            {
                using var existing = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
                existing?.DeleteValue(productName, throwOnMissingValue: false);
                return true;
            }

            if (Environment.ProcessPath is not string fileName) return false;
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (key is null) return false;
            key.SetValue(productName, StartupCommand(fileName));
            return true;
        }

        private static string StartupCommand(string executablePath) =>
            $"\"{executablePath}\" {Program.StartupArgument}";
    }

    internal class LaunchAtStartupManager
    {
        private readonly ILaunchAtStartupManager launchAtStartupManager;

        public LaunchAtStartupManager()
        {
            launchAtStartupManager = IsRunningAsPackaged()
                ? new PackagedLaunchAtStartupManager()
                : new UnpackagedLaunchAtStartupManager();
        }

        public bool GetStartup() => launchAtStartupManager.GetEnabled();

        public bool ToggleStartup(bool currentlyEnabled) => launchAtStartupManager.Toggle(currentlyEnabled);

        internal static bool IsRunningAsPackaged()
        {
            try
            {
                _ = Package.Current;
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }
}
