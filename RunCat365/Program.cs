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
        internal const string StartupArgument = "--startup";
        private const string DashboardActivationEventName = @"Local\PremiumCPST.RunCat365.OpenDashboard";

        [STAThread]
        static void Main(string[] args)
        {
#if DEBUG
            var defaultCultureInfo = SupportedLanguage.English.GetDefaultCultureInfo();
#else
            var defaultCultureInfo = SupportedLanguageExtension.GetCurrentLanguage().GetDefaultCultureInfo();
#endif
            CultureInfo.CurrentUICulture = defaultCultureInfo;
            CultureInfo.CurrentCulture = defaultCultureInfo;

            // The event can retain a second launch even before the tray message loop starts.
            using var dashboardActivation = new EventWaitHandle(false, EventResetMode.AutoReset, DashboardActivationEventName);
            using var procMutex = new Mutex(true, "_RUNCAT_MUTEX", out var firstInstance);
            if (!firstInstance && !TryAcquireExistingMutex(procMutex))
            {
                if (!IsStartupLaunch(args)) dashboardActivation.Set();
                return;
            }

            try
            {
#if WINUI_TRAY_PROTOTYPE
                TrayXamlApplication.Run(() => RunTray(dashboardActivation));
#else
                RunTray(dashboardActivation);
#endif
            }
            finally
            {
                procMutex.ReleaseMutex();
            }
        }

        private static bool TryAcquireExistingMutex(Mutex mutex)
        {
            try
            {
                return mutex.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                return true;
            }
        }

        private static bool IsStartupLaunch(string[] args)
        {
            if (args.Contains(StartupArgument, StringComparer.OrdinalIgnoreCase)) return true;
            return LaunchAtStartupManager.IsRunningAsPackaged()
                && Windows.ApplicationModel.AppInstance.GetActivatedEventArgs()?.Kind
                    == Windows.ApplicationModel.Activation.ActivationKind.StartupTask;
        }

        internal static void ExitApplication()
        {
#if WINUI_TRAY_PROTOTYPE
            TrayXamlApplication.RequestExit();
#endif
            Application.Exit();
        }
        private static void RunTray(EventWaitHandle dashboardActivation)
        {
            ApplicationConfiguration.Initialize();
            Application.SetColorMode(SystemColorMode.System);
            using var context = new RunCat365ApplicationContext();
            var registration = ThreadPool.RegisterWaitForSingleObject(
                dashboardActivation, (_, _) => context.RequestDashboardActivation(), null, Timeout.Infinite,
                executeOnlyOnce: false);
            try
            {
                Application.Run(context);
            }
            finally
            {
                using var stopped = new ManualResetEvent(false);
                if (registration.Unregister(stopped)) stopped.WaitOne();
            }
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

        internal void RequestDashboardActivation()
        {
            if (closing) return;
            try
            {
                uiContext.Post(_ =>
                {
                    if (!closing) contextMenuManager.OpenInformationWindow();
                }, null);
            }
            catch (InvalidOperationException)
            {
                // WinForms can destroy its marshaling window as the message loop ends.
            }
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

        private readonly record struct SystemReadings(
            CPUInfo? Cpu, GPUInfo? Gpu, float? LatestGpu, MemoryInfo? Memory,
            TemperatureInfo? Temperature, List<StorageInfo>? Storage, NetworkInfo? Network, bool Publish)
        {
            internal bool HasGlobalInput => Cpu.HasValue || LatestGpu.HasValue || Memory.HasValue;
        }

        private string GetInfoDescription(SystemReadings readings)
        {
            static string Unavailable(string title) => $"{title}: {Strings.Information_MetricUnavailable}";

            var baseDescription = speedSource switch
            {
                SpeedSource.CPU => readings.Cpu?.GetDescription() ?? Unavailable(Strings.SystemInfo_CPU),
                SpeedSource.GPU => readings.Gpu?.GetDescription() ?? Unavailable(Strings.SystemInfo_GPU),
                SpeedSource.Memory => readings.Memory?.GetDescription() ?? Unavailable(Strings.SystemInfo_Memory),
                SpeedSource.Global when readings.HasGlobalInput => $"{Strings.SystemInfo_Global}: {globalLoad:f0}%",
                SpeedSource.Global => Unavailable(Strings.SystemInfo_Global),
                _ => null,
            };

            var temperatureDescription = readings.Temperature?.GetDescription(temperatureUnit);
            return string.Join("\n", new[] { baseDescription, temperatureDescription }.Where(text => !string.IsNullOrEmpty(text)));
        }

        private int CalculateInterval(SystemReadings readings)
        {
            var load = speedSource switch
            {
                SpeedSource.CPU => readings.Cpu?.Total ?? 0f,
                SpeedSource.GPU => readings.Gpu?.Maximum ?? 0f,
                SpeedSource.Memory => readings.Memory?.MemoryLoad ?? 0f,
                SpeedSource.Global => globalLoad,
                _ => 0f,
            };
            var speed = (float)Math.Max(1.0f, (load / 5.0f) * fpsMaxLimit.GetRate());
            return (int)Math.Ceiling(500.0f / speed);
        }

        private SystemReadings? SampleSystemInfo(bool updateGlobal)
        {
            lock (sampleLock)
            {
                if (closing) return null;
                var cpu = ReadSample("CPU", cpuRepository.Sample);
                var gpu = ReadSample("GPU", gpuRepository.Sample);
                var latestGpu = gpu.HasValue ? gpuRepository.LatestMaximum : null;
                var publish = ++fetchCounter >= FETCH_COUNTER_SIZE;
                var memory = publish || updateGlobal ? ReadSample("Memory", memoryRepository.Sample) : null;
                if (!publish) return new SystemReadings(cpu, gpu, latestGpu, memory, null, null, null, false);

                fetchCounter = 0;
                var temperature = ReadSample("Temperature", temperatureRepository.Sample);
                var storage = ReadSample("Storage", storageRepository.Sample);
                var network = ReadSample("Network", networkRepository.Sample);
                return new SystemReadings(cpu, gpu, latestGpu, memory, temperature, storage, network, true);
            }
        }

        private static T? ReadSample<T>(string metric, Func<T?> sample)
        {
            try
            {
                return sample();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Debug.WriteLine($"{metric} sample failed: {exception.Message}");
                return default;
            }
        }

        private static string FormatSystemInfo(CPUInfo? cpuInfo, GPUInfo? gpuInfo, MemoryInfo? memoryInfo,
            TemperatureInfo? temperatureInfo, List<StorageInfo>? storageInfo, NetworkInfo? networkInfo,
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
                .. (storageInfo is { Count: > 0 } ? storageInfo.GenerateIndicator() : Unavailable(Strings.SystemInfo_Storage)),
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
                var sample = await Task.Run(() => SampleSystemInfo(updateGlobal));
                if (closing || sample is not { } readings) return;

                if (speedSource == SpeedSource.Global)
                {
                    globalLoad = readings.HasGlobalInput
                        ? GlobalLoad.Advance(globalLoad, GlobalLoad.Target(readings.Cpu?.Total, readings.LatestGpu,
                            readings.Memory?.TotalMemory ?? 0, readings.Memory?.AvailableMemory))
                        : 0;
                }
                if (readings.Publish)
                {
                    contextMenuManager.SetNotifyIconText(GetInfoDescription(readings));
                    contextMenuManager.SetSystemInfoText(FormatSystemInfo(readings.Cpu, readings.Gpu, readings.Memory,
                        readings.Temperature, readings.Storage, readings.Network, temperatureUnit));
                }

                if (readings.Publish || speedSource == SpeedSource.Global)
                    animateTimer.Interval = CalculateInterval(readings);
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
