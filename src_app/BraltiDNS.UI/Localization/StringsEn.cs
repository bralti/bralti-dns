using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace BraltiDNS.UI.Localization
{
    public static class StringsEn
    {
        private static readonly ReadOnlyDictionary<string, string> Entries =
            new ReadOnlyDictionary<string, string>(Build());

        public static IDictionary<string, string> All
        {
            get { return Entries; }
        }

        private static Dictionary<string, string> Build()
        {
            Dictionary<string, string> map = new Dictionary<string, string>();

            // App & Navigation
            map["App.BrandName"] = "BraltiDNS";
            map["App.WindowTitle"] = "BraltiDNS";
            map["Nav.Settings"] = "Settings";
            map["Nav.BackTooltip"] = "Back to Home";
            map["Nav.SettingsTooltip"] = "Open Settings";

            // Status Pills
            map["Status.Pill.Disconnected"] = "Disconnected";
            map["Status.Pill.Connecting"] = "Connecting\u2026";
            map["Status.Pill.Disconnecting"] = "Disconnecting\u2026";
            map["Status.Pill.Protected"] = "Protected";
            map["Status.Pill.Reconnecting"] = "Reconnecting\u2026";
            map["Status.Pill.Error"] = "Attention Needed";

            // Home View
            map["Home.Headline.Disconnected"] = "Protection is off";
            map["Home.Headline.Connecting"] = "Connecting\u2026";
            map["Home.Headline.Disconnecting"] = "Disconnecting\u2026";
            map["Home.Headline.Protected"] = "Your connection is protected";
            map["Home.Headline.Reconnecting"] = "Reconnecting\u2026";
            map["Home.Headline.ErrorStart"] = "Couldn't start protection";
            map["Home.Headline.ErrorStopped"] = "Protection stopped";

            map["Home.Subtitle.Disconnected"] = "Turn on the switch to bypass ISP blocks with zero added ping.";
            map["Home.Subtitle.DisconnectedServicePaused"] = "Permanent service is paused. Turn on to resume protection.";
            map["Home.Subtitle.Connecting"] = "Starting local DPI & DNS filter\u2026";
            map["Home.Subtitle.Disconnecting"] = "Releasing network filter safely\u2026";
            map["Home.Subtitle.Protected"] = "Local DPI & DNS bypass is active with zero added ping.";
            map["Home.Subtitle.Reconnecting"] = "Connection interrupted. Retrying automatically ({0} of {1})\u2026";
            map["Home.Subtitle.Error"] = "Protection is off. Review the notice below to resolve the issue.";

            map["Home.Action.StopRetrying"] = "Stop trying";
            map["Home.Badge.ServiceActive"] = "Permanent Service Active";
            map["Home.Badge.ServicePaused"] = "Permanent Service Installed (Paused)";
            map["Home.A11y.ToggleSwitch"] = "Protection switch";
            map["Home.A11y.ToggleHelpOn"] = "Press to disconnect protection";
            map["Home.A11y.ToggleHelpOff"] = "Press to activate protection";

            // Settings General
            map["Settings.Section.General"] = "GENERAL";
            map["Settings.Language.Title"] = "Language";
            map["Settings.Language.English"] = "English";
            map["Settings.Language.Arabic"] = "\u0627\u0644\u0639\u0631\u0628\u064a\u0629";
            map["Settings.Startup.Title"] = "Start with Windows";
            map["Settings.Startup.Subtitle"] = "Launch quietly in the system tray when you sign in.";
            map["Settings.Service.Title"] = "Permanent Background Service";
            map["Settings.Service.SubtitleOff"] = "Starts before Windows login and survives app exit. When off, exiting from the tray stops protection completely.";
            map["Settings.Service.SubtitleOn"] = "Active on Windows boot. Exiting the tray app keeps background protection running.";

            // Settings Advanced & Presets
            map["Settings.Advanced.Title"] = "Advanced";
            map["Settings.Advanced.Subtitle"] = "ISP profile, DNS & diagnostics";
            map["Settings.Preset.Title"] = "ISP Profile";
            map["Settings.Preset.0.Name"] = "Turkey Standard (Recommended)";
            map["Settings.Preset.0.Desc"] = "Best balance of stability and speed for T\u00fcrk Telekom, Vodafone & T\u00fcrksat.";
            map["Settings.Preset.1.Name"] = "Superonline Alt 1";
            map["Settings.Preset.1.Desc"] = "Tuned with lower hop count (TTL 3) for Turkcell Superonline fiber.";
            map["Settings.Preset.2.Name"] = "Superonline Alt 2";
            map["Settings.Preset.2.Desc"] = "Auto-TTL mode for Superonline lines or routers that drop static TTL packets.";
            map["Settings.Preset.3.Name"] = "Turkey Aggressive";
            map["Settings.Preset.3.Desc"] = "Maximum evasion mode blocking QUIC/HTTP3 to force fragmented HTTPS.";
            map["Settings.Preset.4.Name"] = "Compatibility Mode";
            map["Settings.Preset.4.Desc"] = "Conservative passive bypass for networks with lighter filtering.";
            map["Settings.Preset.5.Name"] = "Custom Arguments";
            map["Settings.Preset.5.Desc"] = "Manually specify GoodbyeDPI engine parameters.";

            // DNS Resolver
            map["Settings.Dns.Title"] = "DNS Resolver";
            map["Settings.Dns.Yandex"] = "Yandex (Default)";
            map["Settings.Dns.Quad9"] = "Quad9 (Fast)";
            map["Settings.Dns.Hint"] = "Redirects Port 53 locally (Yandex :1253 / Quad9 :9953) without changing Windows network settings.";

            // Custom Arguments
            map["Settings.CustomArgs.Label"] = "Custom Engine Arguments";
            map["Settings.CustomArgs.Placeholder"] = "-5 --set-ttl 5 --dns-addr 77.88.8.8 --dns-port 1253";
            map["Settings.CustomArgs.Save"] = "Save";
            map["Settings.CustomArgs.SaveAndApply"] = "Save & Apply";
            map["Settings.CustomArgs.Reset"] = "Reset to Default";
            map["Settings.CustomArgs.Saved"] = "Custom arguments saved.";
            map["Settings.CustomArgs.ValEmpty"] = "Enter at least one engine argument before saving.";
            map["Settings.CustomArgs.ValQuotes"] = "Unbalanced quotation marks detected. Close all quotes and try again.";
            map["Settings.CustomArgs.ValUnsafeChars"] = "Shell control characters (&, |, ;, >, <, `, $) are not allowed.";
            map["Settings.CustomArgs.ValRestrictedFlag"] = "File-reading flags such as --blacklist are disabled for security.";
            map["Settings.CustomArgs.ValInvalidArgs"] = "Contains an unknown flag, invalid value, or incompatible option combination.";

            // Diagnostics & Footer
            map["Settings.Diag.Title"] = "Diagnostics & Logs";
            map["Settings.Diag.LineCount"] = "{0} / 1,000 lines";
            map["Settings.Diag.Copy"] = "Copy Logs";
            map["Settings.Diag.Copied"] = "Copied";
            map["Settings.Diag.Clear"] = "Clear";
            map["Settings.Diag.Empty"] = "No diagnostic events recorded yet.";
            map["Settings.Footer.Version"] = "BraltiDNS v{0}";
            map["Settings.Footer.Website"] = "bralti.com";
            map["Settings.Footer.License"] = "Open Source \u2022 Apache 2.0";

            // Tray Tooltips & Menu (all <= 63 chars for Win32 NotifyIcon.Text)
            map["Tray.Tooltip.Disconnected"] = "BraltiDNS \u2014 Disconnected";
            map["Tray.Tooltip.Connecting"] = "BraltiDNS \u2014 Connecting\u2026";
            map["Tray.Tooltip.Disconnecting"] = "BraltiDNS \u2014 Disconnecting\u2026";
            map["Tray.Tooltip.Protected"] = "BraltiDNS \u2014 Protected";
            map["Tray.Tooltip.ProtectedService"] = "BraltiDNS \u2014 Protected (Service)";
            map["Tray.Tooltip.Reconnecting"] = "BraltiDNS \u2014 Reconnecting\u2026";
            map["Tray.Tooltip.Error"] = "BraltiDNS \u2014 Attention needed";

            map["Tray.Menu.Open"] = "Open BraltiDNS";
            map["Tray.Menu.Connect"] = "Connect";
            map["Tray.Menu.Disconnect"] = "Disconnect";
            map["Tray.Menu.Connecting"] = "Connecting\u2026";
            map["Tray.Menu.Disconnecting"] = "Disconnecting\u2026";
            map["Tray.Menu.ServiceActive"] = "Permanent Service: Active";
            map["Tray.Menu.ServicePaused"] = "Permanent Service: Paused";
            map["Tray.Menu.ServiceOff"] = "Permanent Service: Off";
            map["Tray.Menu.Settings"] = "Settings";
            map["Tray.Menu.ExitStop"] = "Exit BraltiDNS";
            map["Tray.Menu.ExitKeepService"] = "Exit Tray App (Keep Service Running)";
            map["Tray.Notice.MinimizedTitle"] = "BraltiDNS is running in the background";
            map["Tray.Notice.MinimizedBody"] = "Click the shield icon in the system tray anytime to reopen.";

            // Error Actions & Codes
            map["Error.Action.TryAgain"] = "Try Again";
            map["Error.Action.OpenSettings"] = "Open Settings";
            map["Error.Action.ViewDiagnostics"] = "View Diagnostics";
            map["Error.Action.Dismiss"] = "Dismiss";
            map["Error.Code.Numeric"] = "Code {0}";

            map["Error.BinaryMissing.Tag"] = "Engine Missing";
            map["Error.BinaryMissing.Title"] = "Protection engine not found";
            map["Error.BinaryMissing.Body"] = "Required application files are missing or were removed by antivirus. Reinstall BraltiDNS to restore them.";

            map["Error.DriverMissing.Title"] = "Network driver file missing";
            map["Error.DriverMissing.Body"] = "WinDivert64.sys could not be found. Check your antivirus quarantine or reinstall BraltiDNS.";

            map["Error.DriverSignature.Title"] = "Driver signature blocked";
            map["Error.DriverSignature.Body"] = "Windows rejected the WinDivert driver signature (often due to Secure Boot or Memory Integrity policies).";

            map["Error.DriverIncompatible.Title"] = "Conflicting network driver active";
            map["Error.DriverIncompatible.Body"] = "Another app is using an incompatible WinDivert driver. Close other DPI/VPN tools or restart your PC.";

            map["Error.ServiceDeletePending.Title"] = "Windows service is still closing";
            map["Error.ServiceDeletePending.Body"] = "Windows is finalizing removal of a previous service instance. Close Services (services.msc) or restart your PC, then try again.";

            map["Error.DriverBlockedAv.Title"] = "Driver blocked by Windows security";
            map["Error.DriverBlockedAv.Body"] = "Antivirus or Windows Memory Integrity (Core Isolation) blocked WinDivert. Allow BraltiDNS in security settings and retry.";

            map["Error.BfeDisabled.Title"] = "Windows Firewall engine is stopped";
            map["Error.BfeDisabled.Body"] = "The Base Filtering Engine (BFE) service is not running. Enable Windows Firewall / BFE in Services, then retry.";

            map["Error.InvalidArgs.Tag"] = "Invalid Settings";
            map["Error.InvalidArgs.Title"] = "Invalid custom arguments";
            map["Error.InvalidArgs.Body"] = "One or more custom parameters are unsupported or unsafe. Open Settings \u2192 Advanced to fix or reset to default.";

            map["Error.ServiceUnreachable.Tag"] = "Service Offline";
            map["Error.ServiceUnreachable.Title"] = "Background service unavailable";
            map["Error.ServiceUnreachable.Body"] = "Could not communicate with the BraltiDNS service. Retry or repair the installation via the BraltiDNS installer.";

            map["Error.UacDenied.Tag"] = "Permission Required";
            map["Error.UacDenied.Title"] = "Administrator approval required";
            map["Error.UacDenied.Body"] = "The permission prompt was cancelled, so your previous settings were kept unchanged.";

            map["Error.StartupTimeout.Tag"] = "Startup Timeout";
            map["Error.StartupTimeout.Title"] = "Protection took too long to start";
            map["Error.StartupTimeout.Body"] = "The local filter did not confirm activation in time. Try again or switch ISP profile in Settings \u2192 Advanced.";

            map["Error.StopTimeout.Tag"] = "Stop Timeout";
            map["Error.StopTimeout.Title"] = "Protection did not stop cleanly";
            map["Error.StopTimeout.Body"] = "The background engine took longer than expected to close. Try disconnecting again or check Diagnostics.";

            map["Error.RecoveryExhausted.Title"] = "Protection stopped unexpectedly";
            map["Error.RecoveryExhausted.Body"] = "Automatic reconnection failed after 3 attempts. Check your network adapter or try another ISP profile.";

            map["Error.ConfigRecovered.Tag"] = "Settings Reset";
            map["Error.ConfigRecovered.Title"] = "Corrupted settings were reset";
            map["Error.ConfigRecovered.Body"] = "Your previous settings file could not be read, so safe Turkey Standard defaults were restored.";

            map["Error.Unknown.Title"] = "Unexpected error occurred";
            map["Error.Unknown.Body"] = "Protection could not be updated (error code {0}). Try again or copy diagnostics for troubleshooting.";

            return map;
        }
    }
}
