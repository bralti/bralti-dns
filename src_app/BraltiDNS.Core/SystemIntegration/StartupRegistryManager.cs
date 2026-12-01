using System;
using System.IO;
using Microsoft.Win32;

namespace BraltiDNS.Core.SystemIntegration
{
    public sealed class StartupRegistryManager
    {
        public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string DefaultValueName = "BraltiDNS";
        public const string MinimizedArgument = "--minimized";

        private readonly string _subKeyPath;
        private readonly string _valueName;

        public StartupRegistryManager()
            : this(RunKeyPath, DefaultValueName)
        {
        }

        public StartupRegistryManager(string subKeyPath, string valueName)
        {
            if (string.IsNullOrWhiteSpace(subKeyPath))
            {
                throw new ArgumentNullException("subKeyPath");
            }

            if (string.IsNullOrWhiteSpace(valueName))
            {
                throw new ArgumentNullException("valueName");
            }

            _subKeyPath = subKeyPath;
            _valueName = valueName;
        }

        public static string BuildCommandValue(string executablePath)
        {
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                throw new ArgumentNullException("executablePath");
            }

            string fullPath = Path.GetFullPath(executablePath);
            return "\"" + fullPath + "\" " + MinimizedArgument;
        }

        public string GetRegisteredValue()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(_subKeyPath, false))
            {
                if (key == null)
                {
                    return null;
                }

                return key.GetValue(_valueName, null) as string;
            }
        }

        public bool IsEnabledForExecutable(string executablePath)
        {
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                return false;
            }

            string raw = GetRegisteredValue();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            string registeredExe;
            string arguments;
            if (!TrySplitCommandLine(raw.Trim(), out registeredExe, out arguments))
            {
                return false;
            }

            try
            {
                string expectedFull = Path.GetFullPath(executablePath);
                string actualFull = Path.GetFullPath(registeredExe);
                if (!string.Equals(expectedFull, actualFull, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            catch
            {
                return false;
            }

            return HasMinimizedArg(arguments);
        }

        public void SetEnabled(bool enabled, string executablePath)
        {
            if (enabled)
            {
                string cmdValue = BuildCommandValue(executablePath);
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(_subKeyPath))
                {
                    if (key == null)
                    {
                        throw new InvalidOperationException("Failed to open or create HKCU startup registry key.");
                    }

                    key.SetValue(_valueName, cmdValue, RegistryValueKind.String);
                }
            }
            else
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(_subKeyPath, true))
                {
                    if (key != null)
                    {
                        key.DeleteValue(_valueName, false);
                    }
                }
            }
        }

        private static bool TrySplitCommandLine(string commandLine, out string exePath, out string arguments)
        {
            exePath = string.Empty;
            arguments = string.Empty;

            if (string.IsNullOrEmpty(commandLine))
            {
                return false;
            }

            if (commandLine[0] == '"')
            {
                int closingQuote = commandLine.IndexOf('"', 1);
                if (closingQuote <= 1)
                {
                    return false;
                }

                exePath = commandLine.Substring(1, closingQuote - 1).Trim();
                arguments = commandLine.Substring(closingQuote + 1).Trim();
                return exePath.Length > 0;
            }

            int spaceIndex = commandLine.IndexOf(' ');
            if (spaceIndex < 0)
            {
                exePath = commandLine;
                arguments = string.Empty;
                return true;
            }

            exePath = commandLine.Substring(0, spaceIndex).Trim();
            arguments = commandLine.Substring(spaceIndex + 1).Trim();
            return exePath.Length > 0;
        }

        private static bool HasMinimizedArg(string arguments)
        {
            if (string.IsNullOrWhiteSpace(arguments))
            {
                return false;
            }

            string[] tokens = arguments.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                if (string.Equals(tokens[i], MinimizedArgument, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
