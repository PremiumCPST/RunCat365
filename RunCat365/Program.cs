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

using Microsoft.Win32;
using RunCat365.Properties;
using System.Diagnostics;
using System.Globalization;
using FormsTimer = System.Windows.Forms.Timer;

namespace RunCat365
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
#if DEBUG
            var defaultCultureInfo = SupportedLanguage.English.GetDefaultCultureInfo();
#else
            var defaultCultureInfo = SupportedLanguageExtension.GetCurrentLanguage().GetDefaultCultureInfo();
#endif
            CultureInfo.CurrentUICulture = defaultCultureInfo;
            CultureInfo.CurrentCulture = defaultCultureInfo;

            using var procMutex = new Mutex(true, "_RUNCAT_MUTEX", out var result);
            if (!result) return;

            try
            {
#if WINUI_TRAY_PROTOTYPE
                TrayXamlApplication.Run(RunTray);
#else
                RunTray();
#endif
            }
            finally
            {
                procMutex?.ReleaseMutex();
            }
        }

        internal static void ExitApplication()
        {
#if WINUI_TRAY_PROTOTYPE
            TrayXamlApplication.RequestExit();
#endif
            Application.Exit();
        }
        private static void RunTray()
        {
            ApplicationConfiguration.Initialize();
            Application.SetColorMode(SystemColorMode.System);
            using var context = new RunCat365ApplicationContext();
            Application.Run(context);
        }
    }

    internal class RunCat365ApplicationContext : ApplicationContext
    {
        private const int FETCH_TIMER_DEFAULT_INTERVAL = 1000;
        private const int FETCH_COUNTER_SIZE = 5;
        private const int ANIMATE_TIMER_DEFAULT_INTERVAL = 200;
        private readonly CPURepository cpuRepository;
        private readonly GPURepository gpuRepository;
        private readonly MemoryRepository memoryRepository;
        private readonly TemperatureRepository temperatureRepository;
        private readonly StorageRepository storageRepository;
        private readonly NetworkRepository networkRepository;
        private readonly CustomRunnerRepository customRunnerRepository;
        private readonly LaunchAtStartupManager launchAtStartupManager;
        private readonly ContextMenuManager contextMenuManager;
        private readonly FormsTimer fetchTimer;
        private readonly FormsTimer animateTimer;
        private readonly SynchronizationContext uiContext;
        private readonly Lock sampleLock = new();
        private Runner runner = Runner.Cat;
        private Theme manualTheme = Theme.System;
        private TemperatureUnit temperatureUnit = TemperatureUnit.System;
        private FPSMaxLimit fpsMaxLimit = FPSMaxLimit.FPS40;
        private SpeedSource speedSource = SpeedSource.CPU;
        private float globalLoad;
        private string? customRunnerName;
        private int fetchCounter = 5;
        private bool isFetching;
        private bool animationPaused;
        private volatile bool closing;

        public RunCat365ApplicationContext()
        {
            UserSettings.Default.Reload();
            if (!Enum.TryParse(UserSettings.Default.Runner, out runner) || !Enum.IsDefined(runner))
            {
                runner = Runner.Cat;
            }
            _ = Enum.TryParse(UserSettings.Default.Theme, out manualTheme);
            _ = Enum.TryParse(UserSettings.Default.TemperatureUnit, out temperatureUnit);
            _ = Enum.TryParse(UserSettings.Default.FPSMaxLimit, out fpsMaxLimit);
            _ = Enum.TryParse(UserSettings.Default.SpeedSource, out speedSource);
            animationPaused = UserSettings.Default.AnimationPaused;
            customRunnerName = string.IsNullOrEmpty(UserSettings.Default.CustomRunnerName)
                ? null
                : UserSettings.Default.CustomRunnerName;

            cpuRepository = new CPURepository();
            gpuRepository = new GPURepository();
            memoryRepository = new MemoryRepository();
            temperatureRepository = new TemperatureRepository();
            storageRepository = new StorageRepository();
            networkRepository = new NetworkRepository();
            customRunnerRepository = new CustomRunnerRepository();
            launchAtStartupManager = new LaunchAtStartupManager();

            ResolveSpeedSource();

            contextMenuManager = new ContextMenuManager(
                () => runner,
                r => ChangeRunner(r),
                customRunnerRepository,
                () => customRunnerName,
                name => ApplyCustomRunner(name),
                deletedName => HandleCustomRunnerDeleted(deletedName),
                () => animationPaused,
                paused => SetAnimationPaused(paused),
                () => GetSystemTheme(),
                () => GetSystemTheme("AppsUseLightTheme"),
                () => manualTheme,
                t => ChangeManualTheme(t),
                () => speedSource,
                s => ChangeSpeedSource(s),
                s => IsSpeedSourceAvailable(s),
                () => fpsMaxLimit,
                f => ChangeFPSMaxLimit(f),
                () => temperatureUnit,
                u => ChangeTemperatureUnit(u),
                () => launchAtStartupManager.GetStartup(),
                s => launchAtStartupManager.ToggleStartup(s),
                () => OpenProjectPage(),
                () => Program.ExitApplication()
            );

            if (customRunnerName is not null && !ApplyCustomRunner(customRunnerName))
            {
                ChangeRunner(runner);
            }

            animateTimer = new FormsTimer
            {
                Interval = ANIMATE_TIMER_DEFAULT_INTERVAL
            };
            animateTimer.Tick += new EventHandler(AnimationTick);

            fetchTimer = new FormsTimer
            {
                Interval = FETCH_TIMER_DEFAULT_INTERVAL
            };
            fetchTimer.Tick += new EventHandler(FetchTick);
            fetchTimer.Start();

            uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            SystemEvents.UserPreferenceChanged += UserPreferenceChanged;
            WindowsMotion.Settings.AnimationsEnabledChanged += AnimationsEnabledChanged;
            UpdateAnimation();

            ShowBalloonTipIfNeeded();
        }

        private static Theme GetSystemTheme(string valueName = "SystemUsesLightTheme")
        {
            var keyName = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
            using var rKey = Registry.CurrentUser.OpenSubKey(keyName);
            if (rKey is null) return Theme.Light;
            return rKey.GetValue(valueName) is 0 ? Theme.Dark : Theme.Light;
        }

        private bool IsSpeedSourceAvailable(SpeedSource speedSource)
        {
            return speedSource switch
            {
                SpeedSource.CPU => true,
                SpeedSource.GPU => gpuRepository.IsAvailable,
                SpeedSource.Memory => true,
                SpeedSource.Global => true,
                _ => false,
            };
        }

        private void ResolveSpeedSource()
        {
            if (!IsSpeedSourceAvailable(speedSource))
            {
                ChangeSpeedSource(SpeedSource.CPU);
            }
        }

        private void ShowBalloonTipIfNeeded()
        {
            if (!cpuRepository.IsAvailable)
            {
                contextMenuManager.ShowBalloonTip(BalloonTipType.CPUInfoUnavailable);
            }
            else if (UserSettings.Default.FirstLaunch)
            {
                contextMenuManager.ShowBalloonTip(BalloonTipType.AppLaunched);
                UserSettings.Default.FirstLaunch = false;
                UserSettings.Default.Save();
            }
        }

        private void UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (closing || e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color
                or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Accessibility)) return;
            uiContext.Post(_ =>
            {
                if (closing) return;
                var systemTheme = GetSystemTheme();
                if (contextMenuManager.HasActiveCustomIcons)
                {
                    contextMenuManager.RecolorActiveCustomIcons(systemTheme, manualTheme);
                }
                else
                {
                    contextMenuManager.SetIcons(systemTheme, manualTheme, runner, preserveFrame: true);
                }
                contextMenuManager.ApplyWindowTheme(manualTheme);
            }, null);
        }

        private void AnimationsEnabledChanged(Windows.UI.ViewManagement.UISettings sender, object args)
        {
            if (closing) return;
            uiContext.Post(_ =>
            {
                if (!closing) UpdateAnimation();
            }, null);
        }

        private void UpdateAnimation()
        {
            var animationsEnabled = WindowsMotion.AnimationsEnabled;
            animateTimer.Enabled = !animationPaused && animationsEnabled;
            if (!animationsEnabled) contextMenuManager.ResetFrame();
            contextMenuManager.RefreshMotionPreference();
        }

        private void SetAnimationPaused(bool paused)
        {
            animationPaused = paused;
            UserSettings.Default.AnimationPaused = paused;
            UserSettings.Default.Save();
            UpdateAnimation();
        }

        private static void OpenProjectPage()
        {
            try
            {
                Process.Start(new ProcessStartInfo()
                {
                    FileName = "https://github.com/PremiumCPST/RunCat365",
                    UseShellExecute = true
                });
            }
            catch (Exception e)
            {
                Console.WriteLine($"Error: {e.Message}");
            }
        }

        private void ChangeRunner(Runner r)
        {
            if (runner == r && customRunnerName is null) return;
            runner = r;
            customRunnerName = null;
            UserSettings.Default.Runner = runner.ToString();
            UserSettings.Default.CustomRunnerName = string.Empty;
            UserSettings.Default.Save();
            contextMenuManager.SetIcons(GetSystemTheme(), manualTheme, runner);
        }

        private bool ApplyCustomRunner(string name)
        {
            var frames = customRunnerRepository.LoadFrames(name);
            if (frames.Count == 0) return false;
            try
            {
                customRunnerName = name;
                UserSettings.Default.CustomRunnerName = name;
                UserSettings.Default.Save();
                contextMenuManager.SetCustomIcons(frames, GetSystemTheme(), manualTheme);
                return true;
            }
            finally
            {
                foreach (var frame in frames) frame.Dispose();
            }
        }

        private void HandleCustomRunnerDeleted(string deletedName)
        {
            if (!string.Equals(customRunnerName, deletedName, StringComparison.OrdinalIgnoreCase)) return;
            ChangeRunner(runner);
        }

        private void ChangeManualTheme(Theme t)
        {
            manualTheme = t;
            UserSettings.Default.Theme = manualTheme.ToString();
            UserSettings.Default.Save();
            contextMenuManager.ApplyWindowTheme(manualTheme);
        }

        private void ChangeTemperatureUnit(TemperatureUnit u)
        {
            temperatureUnit = u;
            UserSettings.Default.TemperatureUnit = temperatureUnit.ToString();
            UserSettings.Default.Save();
        }

        private void ChangeSpeedSource(SpeedSource s)
        {
            if (speedSource != s) globalLoad = 0;
            speedSource = s;
            UserSettings.Default.SpeedSource = speedSource.ToString();
            UserSettings.Default.Save();
        }

        private void ChangeFPSMaxLimit(FPSMaxLimit f)
        {
            fpsMaxLimit = f;
            UserSettings.Default.FPSMaxLimit = fpsMaxLimit.ToString();
            UserSettings.Default.Save();
        }

        private void AnimationTick(object? sender, EventArgs e)
        {
            contextMenuManager.AdvanceFrame();
        }

        private string GetInfoDescription(CPUInfo? cpuInfo, GPUInfo? gpuInfo, MemoryInfo? memoryInfo, TemperatureInfo? temperatureInfo)
        {
            var baseDescription = speedSource switch
            {
                SpeedSource.CPU => cpuInfo?.GetDescription(),
                SpeedSource.GPU => gpuInfo?.GetDescription(),
                SpeedSource.Memory => memoryInfo?.GetDescription(),
                SpeedSource.Global => $"{Strings.SystemInfo_Global}: {globalLoad:f0}%",
                _ => null,
            };

            var temperatureDescription = temperatureInfo?.GetDescription(temperatureUnit);
            return string.Join("\n", new[] { baseDescription, temperatureDescription }.Where(text => !string.IsNullOrEmpty(text)));
        }

        private int CalculateInterval(CPUInfo cpuInfo, GPUInfo? gpuInfo, MemoryInfo memoryInfo)
        {
            var load = speedSource switch
            {
                SpeedSource.CPU => cpuInfo.Total,
                SpeedSource.GPU => gpuInfo?.Maximum ?? 0f,
                SpeedSource.Memory => memoryInfo.MemoryLoad,
                SpeedSource.Global => globalLoad,
                _ => 0f,
            };
            var speed = (float)Math.Max(1.0f, (load / 5.0f) * fpsMaxLimit.GetRate());
            return (int)Math.Ceiling(500.0f / speed);
        }

        private int FetchSystemInfo()
        {
            var cpuInfo = cpuRepository.IsAvailable ? cpuRepository.Get() : (CPUInfo?)null;
            var gpuInfo = gpuRepository.Get();
            var memoryInfo = memoryRepository.HasFreshReading ? memoryRepository.Get() : (MemoryInfo?)null;
            var temperatureInfo = temperatureRepository.Get();
            var storageInfo = storageRepository.Get();
            var networkInfo = networkRepository.Get();

            contextMenuManager.SetNotifyIconText(GetInfoDescription(cpuInfo, gpuInfo, memoryInfo, temperatureInfo));

            contextMenuManager.SetSystemInfoText(FormatSystemInfo(cpuInfo, gpuInfo, memoryInfo, temperatureInfo, storageInfo, networkInfo, temperatureUnit));

            return CalculateInterval(cpuInfo.GetValueOrDefault(), gpuInfo, memoryInfo.GetValueOrDefault());
        }

        private static string FormatSystemInfo(CPUInfo? cpuInfo, GPUInfo? gpuInfo, MemoryInfo? memoryInfo,
            TemperatureInfo? temperatureInfo, List<StorageInfo> storageInfo, NetworkInfo? networkInfo,
            TemperatureUnit temperatureUnit)
        {
            static List<string> Unavailable(string title) =>
                [$"{title}:", TreeFormatter.CreateNode(Strings.Information_MetricUnavailable, true)];

            string[] lines =
            [
                .. (cpuInfo?.GenerateIndicator() ?? Unavailable(Strings.SystemInfo_CPU)),
                .. (gpuInfo?.GenerateIndicator() ?? Unavailable(Strings.SystemInfo_GPU)),
                .. (memoryInfo?.GenerateIndicator() ?? Unavailable(Strings.SystemInfo_Memory)),
                .. (temperatureInfo?.GenerateIndicator(temperatureUnit) ?? Unavailable(Strings.SystemInfo_Temperature)),
                .. (storageInfo.Count > 0 ? storageInfo.GenerateIndicator() : Unavailable(Strings.SystemInfo_Storage)),
                .. (networkInfo?.GenerateIndicator() ?? Unavailable(Strings.SystemInfo_Network)),
            ];
            return string.Join("\n", lines);
        }

        private async void FetchTick(object? sender, EventArgs e)
        {
            if (closing || isFetching) return;
            isFetching = true;
            try
            {
                var updateGlobal = speedSource == SpeedSource.Global;
                var doHeavySlice = await Task.Run(() =>
                {
                    lock (sampleLock)
                    {
                        if (closing) return false;
                        cpuRepository.Update();
                        gpuRepository.Update();
                        fetchCounter += 1;
                        var heavySlice = fetchCounter >= FETCH_COUNTER_SIZE;
                        if (heavySlice || updateGlobal) memoryRepository.Update();
                        if (!heavySlice) return false;
                        fetchCounter = 0;
                        temperatureRepository.Update();
                        storageRepository.Update();
                        networkRepository.Update();
                        return true;
                    }
                });
                if (closing) return;

                if (updateGlobal && speedSource == SpeedSource.Global)
                {
                    var memory = memoryRepository.Get();
                    var cpu = cpuRepository.IsAvailable ? cpuRepository.Get().Total : (float?)null;
                    var available = memoryRepository.HasFreshReading ? memory.AvailableMemory : (long?)null;
                    globalLoad = GlobalLoad.Advance(globalLoad,
                        GlobalLoad.Target(cpu, gpuRepository.LatestMaximum, memory.TotalMemory, available));
                }
                if (!doHeavySlice && speedSource != SpeedSource.Global) return;

                var interval = doHeavySlice
                    ? FetchSystemInfo()
                    : CalculateInterval(default, null, default);
                animateTimer.Interval = interval;
            }
            catch (Exception exception)
            {
                Console.WriteLine($"FetchTick failed: {exception.Message}");
                if (!closing) contextMenuManager.SetSystemInfoUnavailable();
            }
            finally
            {
                isFetching = false;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !closing)
            {
                closing = true;
                SystemEvents.UserPreferenceChanged -= UserPreferenceChanged;
                WindowsMotion.Settings.AnimationsEnabledChanged -= AnimationsEnabledChanged;

                animateTimer?.Stop();
                animateTimer?.Dispose();
                fetchTimer?.Stop();
                fetchTimer?.Dispose();

                lock (sampleLock)
                {
                    cpuRepository.Close();
                    gpuRepository.Close();
                    temperatureRepository.Close();
                }

                contextMenuManager?.HideNotifyIcon();
                contextMenuManager?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
