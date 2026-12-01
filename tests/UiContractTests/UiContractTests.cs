using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using BraltiDNS.Core.Models;
using BraltiDNS.Core.Storage;
using BraltiDNS.Core.SystemIntegration;
using BraltiDNS.UI.Localization;
using BraltiDNS.UI.Services;
using BraltiDNS.UI.Theme;
using BraltiDNS.UI.Tray;
using BraltiDNS.UI.Views;

namespace BraltiDNS.Tests
{
    public static class UiContractTests
    {
        private sealed class FakeScmClient : IScmClient
        {
            public int StartServiceCallCount;
            public int StopServiceCallCount;
            public int StartServiceReturnCode;
            public ScmStartType SimulatedStartType = ScmStartType.DemandStart;

            public ScmServiceInfo QueryServiceInfo(string serviceName)
            {
                ScmServiceInfo info = new ScmServiceInfo();
                info.Exists = true;
                info.State = ScmServiceState.Stopped;
                info.StartType = SimulatedStartType;
                return info;
            }

            public bool ServiceExists(string serviceName)
            {
                return true;
            }

            public int StartService(string serviceName, string[] args)
            {
                StartServiceCallCount++;
                return StartServiceReturnCode;
            }

            public int StopService(string serviceName)
            {
                StopServiceCallCount++;
                return 0;
            }

            public bool WaitForState(string serviceName, ScmServiceState targetState, int timeoutMs, int pollIntervalMs)
            {
                return true;
            }
        }

        public static void RunAll(Action<string, bool, string> record)
        {
            if (record == null)
            {
                throw new ArgumentNullException("record");
            }

            RunTest(record, "UI.FF6.SurfaceCanvasLuminance", TestSurfaceCanvasLuminance);
            RunTest(record, "UI.FF6.WcagContrastMatrix", TestWcagContrastMatrix);
            RunTest(record, "UI.FF6.BilingualKeyParityAndErrorCoverage", TestBilingualKeyParity);
            RunTest(record, "UI.FF6.TrayTooltipLengths", TestTrayTooltipLengths);
            RunTest(record, "UI.FF1.StaticSoftwareOnlyAndNoForbiddenEffects", TestStaticSourceAudit);
            RunTest(record, "UI.FR21.TrayIconRenderingAllStates", TestTrayIconRendering);
            RunTest(record, "UI.M4.StoppedServiceReadsConfigWithoutWaking", TestStoppedServiceReadOnlyConfig);
            RunTest(record, "UI.G1ACT7.PresetEditWhileDisconnectedDoesNotAutoStart", TestPresetEditWhileDisconnectedDoesNotAutoStart);
            RunTest(record, "UI.FF6.StaMainWindowRtlSwapUnder500ms", TestStaMainWindowRtlSwap);
            RunTest(record, "UI.G4.SettingsRetryPreservesContextAndCleanExit", TestSettingsRetryPreservesContextAndCleanExit);
        }

        private static void RunTest(Action<string, bool, string> record, string name, Action test)
        {
            try
            {
                test();
                record(name, true, "OK");
            }
            catch (Exception ex)
            {
                record(name, false, ex.Message);
            }
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static void TestSurfaceCanvasLuminance()
        {
            double canvasLum = LightTheme.GetRelativeLuminance(LightTheme.SurfaceCanvasColor);
            double cardLum = LightTheme.GetRelativeLuminance(LightTheme.SurfaceCardColor);

            AssertTrue(
                canvasLum >= 0.92,
                string.Format("Expected SurfaceCanvas luminance >= 0.92, got {0:F4}.", canvasLum));
            AssertTrue(
                cardLum >= 0.999,
                string.Format("Expected SurfaceCard luminance == 1.0, got {0:F4}.", cardLum));
        }

        private static void TestWcagContrastMatrix()
        {
            // Text contrast pairs (WCAG 2.1 AA >= 4.5:1)
            AssertContrast("TextPrimary on SurfaceCard", LightTheme.TextPrimaryColor, LightTheme.SurfaceCardColor, 4.5);
            AssertContrast("TextPrimary on SurfaceCanvas", LightTheme.TextPrimaryColor, LightTheme.SurfaceCanvasColor, 4.5);
            AssertContrast("TextPrimary on SurfaceSubtle", LightTheme.TextPrimaryColor, LightTheme.SurfaceSubtleColor, 4.5);
            AssertContrast("TextPrimary on StatusErrorSoft", LightTheme.TextPrimaryColor, LightTheme.StatusErrorSoftColor, 4.5);

            AssertContrast("TextSecondary on SurfaceCard", LightTheme.TextSecondaryColor, LightTheme.SurfaceCardColor, 4.5);
            AssertContrast("TextSecondary on SurfaceCanvas", LightTheme.TextSecondaryColor, LightTheme.SurfaceCanvasColor, 4.5);
            AssertContrast("TextSecondary on SurfaceSubtle", LightTheme.TextSecondaryColor, LightTheme.SurfaceSubtleColor, 4.5);

            AssertContrast("TextTertiary on SurfaceCard", LightTheme.TextTertiaryColor, LightTheme.SurfaceCardColor, 4.5);
            AssertContrast("TextTertiary on SurfaceCanvas", LightTheme.TextTertiaryColor, LightTheme.SurfaceCanvasColor, 4.5);
            AssertContrast("TextTertiary on SurfaceSubtle", LightTheme.TextTertiaryColor, LightTheme.SurfaceSubtleColor, 4.5);

            AssertContrast("TextInverse on AccentPrimary", LightTheme.TextInverseColor, LightTheme.AccentPrimaryColor, 4.5);
            AssertContrast("TextInverse on AccentPrimaryHover", LightTheme.TextInverseColor, LightTheme.AccentPrimaryHoverColor, 4.5);
            AssertContrast("TextInverse on AccentPrimaryPressed", LightTheme.TextInverseColor, LightTheme.AccentPrimaryPressedColor, 4.5);
            AssertContrast("TextInverse on StatusProtectedFill", LightTheme.TextInverseColor, LightTheme.StatusProtectedFillColor, 4.5);
            AssertContrast("TextInverse on StatusProtectedHover", LightTheme.TextInverseColor, LightTheme.StatusProtectedHoverColor, 4.5);
            AssertContrast("TextInverse on StatusTransitionFill", LightTheme.TextInverseColor, LightTheme.StatusTransitionFillColor, 4.5);
            AssertContrast("TextInverse on StatusErrorFill", LightTheme.TextInverseColor, LightTheme.StatusErrorFillColor, 4.5);

            AssertContrast("AccentPrimary on SurfaceCard", LightTheme.AccentPrimaryColor, LightTheme.SurfaceCardColor, 4.5);
            AssertContrast("AccentPrimary on SurfaceCanvas", LightTheme.AccentPrimaryColor, LightTheme.SurfaceCanvasColor, 4.5);
            AssertContrast("AccentPrimary on AccentSoftSurface", LightTheme.AccentPrimaryColor, LightTheme.AccentSoftSurfaceColor, 4.5);

            AssertContrast("StatusProtectedText on StatusProtectedSoft", LightTheme.StatusProtectedTextColor, LightTheme.StatusProtectedSoftColor, 4.5);
            AssertContrast("StatusProtectedText on SurfaceCard", LightTheme.StatusProtectedTextColor, LightTheme.SurfaceCardColor, 4.5);

            AssertContrast("StatusTransitionText on StatusTransitionSoft", LightTheme.StatusTransitionTextColor, LightTheme.StatusTransitionSoftColor, 4.5);
            AssertContrast("StatusTransitionText on SurfaceCard", LightTheme.StatusTransitionTextColor, LightTheme.SurfaceCardColor, 4.5);

            AssertContrast("StatusErrorText on StatusErrorSoft", LightTheme.StatusErrorTextColor, LightTheme.StatusErrorSoftColor, 4.5);
            AssertContrast("StatusErrorText on SurfaceCard", LightTheme.StatusErrorTextColor, LightTheme.SurfaceCardColor, 4.5);

            AssertContrast("StatusNeutralText on SurfaceSubtle", LightTheme.StatusNeutralTextColor, LightTheme.SurfaceSubtleColor, 4.5);
            AssertContrast("StatusNeutralText on SurfaceCard", LightTheme.StatusNeutralTextColor, LightTheme.SurfaceCardColor, 4.5);

            // UI control & focus ring contrast pairs (WCAG 2.1 AA UI >= 3.0:1)
            AssertContrast("BorderControl on SurfaceCard", LightTheme.BorderControlColor, LightTheme.SurfaceCardColor, 3.0);
            AssertContrast("BorderControl on SurfaceCanvas", LightTheme.BorderControlColor, LightTheme.SurfaceCanvasColor, 3.0);
            AssertContrast("BorderControlHover on SurfaceCard", LightTheme.BorderControlHoverColor, LightTheme.SurfaceCardColor, 3.0);
            AssertContrast("StatusNeutralFill on SurfaceCard", LightTheme.StatusNeutralFillColor, LightTheme.SurfaceCardColor, 3.0);
            AssertContrast("StatusNeutralFill on SurfaceCanvas", LightTheme.StatusNeutralFillColor, LightTheme.SurfaceCanvasColor, 3.0);
            AssertContrast("FocusRing on SurfaceCard", LightTheme.FocusRingColor, LightTheme.SurfaceCardColor, 3.0);
            AssertContrast("FocusRing on SurfaceCanvas", LightTheme.FocusRingColor, LightTheme.SurfaceCanvasColor, 3.0);
        }

        private static void AssertContrast(string label, System.Windows.Media.Color fg, System.Windows.Media.Color bg, double minRatio)
        {
            double ratio = LightTheme.GetContrastRatio(fg, bg);
            AssertTrue(
                ratio >= minRatio,
                string.Format("{0} contrast {1:F2}:1 is below {2:F1}:1.", label, ratio, minRatio));
        }

        private static void TestBilingualKeyParity()
        {
            IDictionary<string, string> en = StringsEn.All;
            IDictionary<string, string> ar = StringsAr.All;

            AssertTrue(en.Count == ar.Count, string.Format("Key count mismatch: en={0}, ar={1}.", en.Count, ar.Count));

            foreach (KeyValuePair<string, string> pair in en)
            {
                AssertTrue(!string.IsNullOrWhiteSpace(pair.Value), "English value is empty for key: " + pair.Key);
                string arVal;
                AssertTrue(ar.TryGetValue(pair.Key, out arVal), "Arabic dictionary missing key: " + pair.Key);
                AssertTrue(!string.IsNullOrWhiteSpace(arVal), "Arabic value is empty for key: " + pair.Key);
            }

            foreach (BraltiErrorCode code in Enum.GetValues(typeof(BraltiErrorCode)))
            {
                if (code == BraltiErrorCode.None)
                {
                    continue;
                }

                ErrorDescriptor desc = ErrorCodeMapper.GetDescriptor(code);
                AssertTrue(en.ContainsKey(desc.TitleKey), "Missing TitleKey in StringsEn: " + desc.TitleKey);
                AssertTrue(en.ContainsKey(desc.BodyKey), "Missing BodyKey in StringsEn: " + desc.BodyKey);
                AssertTrue(en.ContainsKey(desc.TagKey), "Missing TagKey in StringsEn: " + desc.TagKey);
                AssertTrue(ar.ContainsKey(desc.TitleKey), "Missing TitleKey in StringsAr: " + desc.TitleKey);
                AssertTrue(ar.ContainsKey(desc.BodyKey), "Missing BodyKey in StringsAr: " + desc.BodyKey);
                AssertTrue(ar.ContainsKey(desc.TagKey), "Missing TagKey in StringsAr: " + desc.TagKey);
            }
        }

        private static void TestTrayTooltipLengths()
        {
            CheckTooltipsForMap("StringsEn", StringsEn.All);
            CheckTooltipsForMap("StringsAr", StringsAr.All);
        }

        private static void CheckTooltipsForMap(string mapName, IDictionary<string, string> map)
        {
            int checkedCount = 0;
            foreach (KeyValuePair<string, string> pair in map)
            {
                if (pair.Key.StartsWith("Tray.Tooltip.", StringComparison.Ordinal))
                {
                    checkedCount++;
                    AssertTrue(
                        pair.Value != null && pair.Value.Length <= 63,
                        string.Format("{0}[{1}] length {2} exceeds 63 chars.", mapName, pair.Key, pair.Value != null ? pair.Value.Length : 0));
                }
            }

            AssertTrue(checkedCount >= 7, mapName + " missing expected Tray.Tooltip.* entries.");
        }

        private static void TestStaticSourceAudit()
        {
            string uiDir = FindUiSourceDirectory();
            AssertTrue(!string.IsNullOrEmpty(uiDir) && Directory.Exists(uiDir), "Could not locate src_app\\BraltiDNS.UI directory.");

            string programPath = Path.Combine(uiDir, "Program.cs");
            AssertTrue(File.Exists(programPath), "Program.cs missing.");
            string programText = File.ReadAllText(programPath);
            AssertTrue(
                programText.IndexOf("RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;", StringComparison.Ordinal) >= 0,
                "Program.cs must enforce RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly.");

            string[] csFiles = Directory.GetFiles(uiDir, "*.cs", SearchOption.AllDirectories);
            AssertTrue(csFiles.Length >= 10, "Unexpectedly few UI .cs files.");

            Regex windowHideRegex = new Regex(@"\b(mainWindow|_mainWindow|window|Window|this)\s*\.\s*Hide\s*\(", RegexOptions.CultureInvariant);

            for (int i = 0; i < csFiles.Length; i++)
            {
                string file = csFiles[i];
                string content = File.ReadAllText(file);

                AssertTrue(
                    content.IndexOf("DropShadowEffect", StringComparison.Ordinal) < 0,
                    "Prohibited DropShadowEffect found in " + file);
                AssertTrue(
                    content.IndexOf("BlurEffect", StringComparison.Ordinal) < 0,
                    "Prohibited BlurEffect found in " + file);
                AssertTrue(
                    content.IndexOf("ShaderEffect", StringComparison.Ordinal) < 0,
                    "Prohibited ShaderEffect found in " + file);
                AssertTrue(
                    content.IndexOf("DarkTheme", StringComparison.OrdinalIgnoreCase) < 0 &&
                    content.IndexOf("IsDarkMode", StringComparison.OrdinalIgnoreCase) < 0,
                    "Prohibited dark-mode toggle/theme found in " + file);
                AssertTrue(
                    !windowHideRegex.IsMatch(content),
                    "Prohibited Window.Hide() call found in " + file);
            }

            string mainViewPath = Path.Combine(Path.Combine(uiDir, "Views"), "MainView.cs");
            string mainViewText = File.ReadAllText(mainViewPath);
            AssertTrue(
                mainViewText.IndexOf("BoundedLogViewer", StringComparison.Ordinal) < 0 &&
                mainViewText.IndexOf("ArgumentValidator", StringComparison.Ordinal) < 0 &&
                mainViewText.IndexOf("ComboBox", StringComparison.Ordinal) < 0,
                "MainView.cs must strictly remain minimalist with zero presets/CLI args/logs.");
        }

        private static void TestTrayIconRendering()
        {
            int[] sizes = new int[] { 16, 24, 32 };
            TrayVisualState[] states = new TrayVisualState[]
            {
                TrayVisualState.Disconnected,
                TrayVisualState.Protected,
                TrayVisualState.Transitioning,
                TrayVisualState.Error
            };

            for (int i = 0; i < sizes.Length; i++)
            {
                for (int j = 0; j < states.Length; j++)
                {
                    using (Icon icon = TrayIconRenderer.RenderShieldIcon(states[j], sizes[i]))
                    {
                        AssertTrue(icon != null && icon.Width == sizes[i] && icon.Height == sizes[i],
                            string.Format("Failed rendering {0} at {1}px.", states[j], sizes[i]));
                    }
                }
            }
        }

        private static void TestStoppedServiceReadOnlyConfig()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "BraltiIpcReadOnly_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                ServiceConfigStore cfgStore = new ServiceConfigStore(Path.Combine(tempDir, "service_config.json"));
                ServiceConfig saved = new ServiceConfig();
                saved.PresetIndex = 3;
                saved.DnsResolver = ServiceConfig.DnsQuad9Name;
                cfgStore.Save(saved);

                FakeScmClient fakeScm = new FakeScmClient();
                using (IpcClient client = new IpcClient(fakeScm, cfgStore))
                {
                    IpcOperationResult<StatusSnapshot> res =
                        client.GetStatusOrReadStoppedConfigAsync(CancellationToken.None).GetAwaiter().GetResult();

                    AssertTrue(res.Success && res.Value != null, "Expected stopped read-only status read to succeed.");
                    AssertTrue(fakeScm.StartServiceCallCount == 0, "M-4 violated: stopped read-only check must NOT wake the service.");
                    AssertTrue(res.Value.GetProtectionState() == ProtectionState.Disconnected, "Expected Disconnected state.");
                    AssertTrue(res.Value.ActivePresetIndex == 3, "Expected PresetIndex 3 from read-only config.");
                    AssertTrue(string.Equals(res.Value.DnsResolver, ServiceConfig.DnsQuad9Name, StringComparison.Ordinal),
                        "Expected Quad9 resolver from read-only config.");
                }
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, true);
                    }
                }
                catch
                {
                }
            }
        }

        private static void TestPresetEditWhileDisconnectedDoesNotAutoStart()
        {
            Exception threadException = null;
            Thread staThread = new Thread(delegate()
            {
                string tempDir = Path.Combine(Path.GetTempPath(), "BraltiPresetTest_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempDir);
                Dispatcher dispatcher = Dispatcher.CurrentDispatcher;

                try
                {
                    UiPrefsStore prefsStore = new UiPrefsStore(Path.Combine(tempDir, "ui_prefs.json"));
                    ServiceConfigStore cfgStore = new ServiceConfigStore(Path.Combine(tempDir, "service_config.json"));
                    StartupRegistryManager startupMgr = new StartupRegistryManager(
                        @"Software\BraltiDNS_TestIsolation_DoNotUse",
                        "TestValue");
                    LocalizationService loc = new LocalizationService(UiPreferences.LanguageEnglish);
                    FakeScmClient fakeScm = new FakeScmClient();
                    fakeScm.StartServiceReturnCode = 1058;

                    using (AppStateController controller = new AppStateController(
                        dispatcher,
                        loc,
                        prefsStore,
                        cfgStore,
                        startupMgr,
                        fakeScm,
                        @"C:\Program Files\BraltiDNS\BraltiDNS.exe",
                        false))
                    {
                        AssertTrue(controller.CurrentState.ProtectionState == ProtectionState.Disconnected,
                            "Expected initial state Disconnected.");

                        controller.SavePresetOrDnsAsync(2, DnsResolverChoice.Quad9).GetAwaiter().GetResult();
                        AppUiState afterPreset = controller.CurrentState;
                        AssertTrue(
                            afterPreset.ProtectionState != ProtectionState.Protected &&
                            afterPreset.ProtectionState != ProtectionState.Connecting,
                            "G1-ACT-7 violated: changing preset/DNS while Disconnected must never start protection.");

                        string valErr = controller.SaveCustomArgsAsync("-5 --set-ttl 5").GetAwaiter().GetResult();
                        AppUiState after = controller.CurrentState;
                        AssertTrue(
                            after.ProtectionState != ProtectionState.Protected &&
                            after.ProtectionState != ProtectionState.Connecting,
                            "G1-ACT-7 violated: editing custom args while Disconnected must never start protection.");

                        int callsBeforeInvalid = fakeScm.StartServiceCallCount;
                        string invalidKey = controller.SaveCustomArgsAsync("--blacklist hosts.txt").GetAwaiter().GetResult();
                        AssertTrue(invalidKey == "Settings.CustomArgs.ValRestrictedFlag",
                            "Expected ValRestrictedFlag for --blacklist, got: " + invalidKey);
                        AssertTrue(fakeScm.StartServiceCallCount == callsBeforeInvalid,
                            "Invalid custom args must be rejected locally without touching SCM.");
                        AssertTrue(valErr != null, "Expected string validation result.");
                    }
                }
                catch (Exception ex)
                {
                    threadException = ex;
                }
                finally
                {
                    try { dispatcher.InvokeShutdown(); } catch { }
                    try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
                }
            });

            staThread.SetApartmentState(ApartmentState.STA);
            staThread.Start();
            bool joined = staThread.Join(10000);
            AssertTrue(joined, "STA preset edit test timed out.");
            if (threadException != null)
            {
                throw new InvalidOperationException(threadException.Message, threadException);
            }
        }

        private static void TestStaMainWindowRtlSwap()
        {
            Exception threadException = null;
            Thread staThread = new Thread(delegate()
            {
                string tempDir = Path.Combine(Path.GetTempPath(), "BraltiUiTest_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempDir);
                Dispatcher dispatcher = Dispatcher.CurrentDispatcher;

                try
                {
                    UiPrefsStore prefsStore = new UiPrefsStore(Path.Combine(tempDir, "ui_prefs.json"));
                    ServiceConfigStore cfgStore = new ServiceConfigStore(Path.Combine(tempDir, "service_config.json"));
                    // Use isolated HKCU test subkey path; never touch real Run key.
                    StartupRegistryManager startupMgr = new StartupRegistryManager(
                        @"Software\BraltiDNS_TestIsolation_DoNotUse",
                        "TestValue");
                    LocalizationService loc = new LocalizationService(UiPreferences.LanguageEnglish);

                    using (AppStateController controller = new AppStateController(
                        dispatcher,
                        loc,
                        prefsStore,
                        cfgStore,
                        startupMgr,
                        new FakeScmClient(),
                        @"C:\Program Files\BraltiDNS\BraltiDNS.exe",
                        false))
                    {
                        MainWindow window = new MainWindow(controller, false, null);
                        try
                        {
                            AssertTrue(window.FlowDirection == FlowDirection.LeftToRight, "Initial FlowDirection must be LeftToRight.");
                            AssertTrue(window.Background == LightTheme.SurfaceCanvasBrush, "Window background must be LightTheme.SurfaceCanvasBrush.");

                            Stopwatch swToAr = Stopwatch.StartNew();
                            controller.SetLanguage(UiPreferences.LanguageArabic);
                            swToAr.Stop();
                            AssertTrue(window.FlowDirection == FlowDirection.RightToLeft, "FlowDirection did not flip to RightToLeft for Arabic.");
                            AssertTrue(swToAr.ElapsedMilliseconds < 500, string.Format("EN->AR swap took {0} ms (>= 500 ms).", swToAr.ElapsedMilliseconds));

                            window.NavigateToSettings(false);
                            AssertTrue(window.IsSettingsViewActive, "Expected SettingsView to be active.");
                            AssertTrue(window.FlowDirection == FlowDirection.RightToLeft, "SettingsView FlowDirection must remain RightToLeft.");

                            Stopwatch swToEn = Stopwatch.StartNew();
                            controller.SetLanguage(UiPreferences.LanguageEnglish);
                            swToEn.Stop();
                            AssertTrue(window.FlowDirection == FlowDirection.LeftToRight, "FlowDirection did not flip back to LeftToRight for English.");
                            AssertTrue(swToEn.ElapsedMilliseconds < 500, string.Format("AR->EN swap took {0} ms (>= 500 ms).", swToEn.ElapsedMilliseconds));
                        }
                        finally
                        {
                            window.CloseForAppShutdown();
                        }
                    }
                }
                catch (Exception ex)
                {
                    threadException = ex;
                }
                finally
                {
                    try
                    {
                        dispatcher.InvokeShutdown();
                    }
                    catch
                    {
                    }

                    try
                    {
                        if (Directory.Exists(tempDir))
                        {
                            Directory.Delete(tempDir, true);
                        }
                    }
                    catch
                    {
                    }
                }
            });

            staThread.SetApartmentState(ApartmentState.STA);
            staThread.Start();
            bool joined = staThread.Join(10000);
            AssertTrue(joined, "STA MainWindow test thread timed out.");
            if (threadException != null)
            {
                throw new InvalidOperationException("STA MainWindow test failed: " + threadException.Message, threadException);
            }
        }

        private static void TestSettingsRetryPreservesContextAndCleanExit()
        {
            Exception threadException = null;
            Thread staThread = new Thread(delegate()
            {
                string tempDir = Path.Combine(Path.GetTempPath(), "BraltiG4RetryTest_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempDir);
                Dispatcher dispatcher = Dispatcher.CurrentDispatcher;

                try
                {
                    UiPrefsStore prefsStore = new UiPrefsStore(Path.Combine(tempDir, "ui_prefs.json"));
                    ServiceConfigStore cfgStore = new ServiceConfigStore(Path.Combine(tempDir, "service_config.json"));
                    StartupRegistryManager startupMgr = new StartupRegistryManager(
                        @"Software\BraltiDNS_TestIsolation_DoNotUse",
                        "TestValue");
                    LocalizationService loc = new LocalizationService(UiPreferences.LanguageEnglish);
                    FakeScmClient fakeScm = new FakeScmClient();
                    fakeScm.StartServiceReturnCode = 1223;
                    fakeScm.SimulatedStartType = ScmStartType.DemandStart;

                    using (AppStateController controller = new AppStateController(
                        dispatcher,
                        loc,
                        prefsStore,
                        cfgStore,
                        startupMgr,
                        fakeScm,
                        @"C:\Program Files\BraltiDNS\BraltiDNS.exe",
                        false))
                    {
                        controller.SavePresetOrDnsAsync(1, DnsResolverChoice.Quad9).GetAwaiter().GetResult();
                        AppUiState failedState = controller.CurrentState;
                        AssertTrue(failedState.SettingsErrorCode == BraltiErrorCode.ERR_UAC_DENIED,
                            "Expected ERR_UAC_DENIED from StartService return 1223.");
                        AssertTrue(!failedState.PermanentServiceEnabled,
                            "PermanentServiceEnabled must remain false before retry.");

                        // If Retry incorrectly called SetPermanentServiceAsync, verified.IsAutoStart would flip PermanentServiceEnabled to true.
                        fakeScm.SimulatedStartType = ScmStartType.AutoStart;
                        controller.RetryLastSettingsOperationAsync().GetAwaiter().GetResult();
                        AppUiState retriedState = controller.CurrentState;
                        AssertTrue(!retriedState.PermanentServiceEnabled,
                            "Settings Retry must repeat SavePresetOrDnsAsync instead of toggling PermanentServiceEnabled.");

                        controller.DismissSettingsError();
                        AssertTrue(controller.CurrentState.SettingsErrorCode == BraltiErrorCode.None,
                            "DismissSettingsError must clear SettingsErrorCode.");

                        controller.ShutdownForAppExitAsync().GetAwaiter().GetResult();
                    }
                }
                catch (Exception ex)
                {
                    threadException = ex;
                }
                finally
                {
                    try { dispatcher.InvokeShutdown(); } catch { }
                    try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
                }
            });

            staThread.SetApartmentState(ApartmentState.STA);
            staThread.Start();
            bool joined = staThread.Join(10000);
            AssertTrue(joined, "STA Retry/Exit test timed out.");
            if (threadException != null)
            {
                throw new InvalidOperationException("STA Retry/Exit test failed: " + threadException.Message, threadException);
            }
        }

        private static string FindUiSourceDirectory()
        {
            string[] roots = new string[]
            {
                Environment.CurrentDirectory,
                AppDomain.CurrentDomain.BaseDirectory
            };

            for (int r = 0; r < roots.Length; r++)
            {
                string dir = roots[r];
                for (int depth = 0; depth < 6 && !string.IsNullOrEmpty(dir); depth++)
                {
                    string candidate = Path.Combine(Path.Combine(dir, "src_app"), "BraltiDNS.UI");
                    if (Directory.Exists(candidate))
                    {
                        return candidate;
                    }

                    DirectoryInfo parent = Directory.GetParent(dir);
                    dir = parent != null ? parent.FullName : null;
                }
            }

            return null;
        }
    }
}
