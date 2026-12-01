using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using BraltiDNS.Core.Models;

namespace BraltiDNS.Core.SystemIntegration
{
    public static class ErrorCodeMapper
    {
        private static readonly Regex FilterErrorRegex = new Regex(
            @"Error opening filter:\s*(\d+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<BraltiErrorCode, ErrorDescriptor> Descriptors =
            CreateDescriptorMap();

        public static BraltiErrorCode FromWin32Error(int win32ErrorCode)
        {
            switch (win32ErrorCode)
            {
                case 2:
                    return BraltiErrorCode.ERR_DRIVER_MISSING;
                case 577:
                    return BraltiErrorCode.ERR_DRIVER_SIGNATURE;
                case 654:
                    return BraltiErrorCode.ERR_DRIVER_INCOMPATIBLE;
                case 1072:
                    return BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE;
                case 1223:
                    return BraltiErrorCode.ERR_UAC_DENIED;
                case 1275:
                    return BraltiErrorCode.ERR_DRIVER_BLOCKED_AV;
                case 1753:
                    return BraltiErrorCode.ERR_BFE_DISABLED;
                default:
                    return BraltiErrorCode.ERR_UNKNOWN;
            }
        }

        public static bool IsFilterActivatedLine(string line)
        {
            if (string.IsNullOrEmpty(line))
            {
                return false;
            }

            return line.IndexOf("Filter activated", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool TryParseEngineErrorLine(string line, out BraltiErrorCode errorCode, out int nativeErrorCode)
        {
            errorCode = BraltiErrorCode.None;
            nativeErrorCode = 0;

            if (string.IsNullOrWhiteSpace(line))
            {
                return false;
            }

            Match filterMatch = FilterErrorRegex.Match(line);
            if (filterMatch.Success)
            {
                int parsedCode;
                if (int.TryParse(filterMatch.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedCode))
                {
                    nativeErrorCode = parsedCode;
                    errorCode = FromWin32Error(parsedCode);
                    return true;
                }
            }

            if (line.IndexOf("ERROR:", StringComparison.Ordinal) >= 0 ||
                line.IndexOf("parameter error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                line.IndexOf("Usage: goodbyedpi.exe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                line.IndexOf("should be used with", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                errorCode = BraltiErrorCode.ERR_INVALID_ARGS;
                nativeErrorCode = 0;
                return true;
            }

            return false;
        }

        public static bool IsFatalNonRecoverable(BraltiErrorCode code)
        {
            ErrorDescriptor desc = GetDescriptor(code);
            return desc.IsFatalNonRecoverable;
        }

        public static BraltiErrorCode ParseErrorKey(string errorKey)
        {
            if (string.IsNullOrWhiteSpace(errorKey))
            {
                return BraltiErrorCode.None;
            }

            BraltiErrorCode parsed;
            if (Enum.TryParse<BraltiErrorCode>(errorKey.Trim(), true, out parsed))
            {
                return parsed;
            }

            return BraltiErrorCode.ERR_UNKNOWN;
        }

        public static ErrorDescriptor GetDescriptor(BraltiErrorCode code)
        {
            ErrorDescriptor descriptor;
            if (Descriptors.TryGetValue(code, out descriptor))
            {
                return descriptor;
            }

            return Descriptors[BraltiErrorCode.ERR_UNKNOWN];
        }

        private static Dictionary<BraltiErrorCode, ErrorDescriptor> CreateDescriptorMap()
        {
            Dictionary<BraltiErrorCode, ErrorDescriptor> map = new Dictionary<BraltiErrorCode, ErrorDescriptor>();

            map[BraltiErrorCode.ERR_BINARY_MISSING] = new ErrorDescriptor(
                BraltiErrorCode.ERR_BINARY_MISSING,
                "Error.BinaryMissing.Title",
                "Error.BinaryMissing.Body",
                "Error.BinaryMissing.Tag",
                false,
                ErrorPrimaryAction.ViewDiagnostics,
                true,
                false);

            map[BraltiErrorCode.ERR_DRIVER_MISSING] = new ErrorDescriptor(
                BraltiErrorCode.ERR_DRIVER_MISSING,
                "Error.DriverMissing.Title",
                "Error.DriverMissing.Body",
                "Error.Code.Numeric",
                true,
                ErrorPrimaryAction.TryAgain,
                true,
                false);

            map[BraltiErrorCode.ERR_DRIVER_SIGNATURE] = new ErrorDescriptor(
                BraltiErrorCode.ERR_DRIVER_SIGNATURE,
                "Error.DriverSignature.Title",
                "Error.DriverSignature.Body",
                "Error.Code.Numeric",
                true,
                ErrorPrimaryAction.ViewDiagnostics,
                true,
                false);

            map[BraltiErrorCode.ERR_DRIVER_INCOMPATIBLE] = new ErrorDescriptor(
                BraltiErrorCode.ERR_DRIVER_INCOMPATIBLE,
                "Error.DriverIncompatible.Title",
                "Error.DriverIncompatible.Body",
                "Error.Code.Numeric",
                true,
                ErrorPrimaryAction.TryAgain,
                true,
                false);

            map[BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE] = new ErrorDescriptor(
                BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE,
                "Error.ServiceDeletePending.Title",
                "Error.ServiceDeletePending.Body",
                "Error.Code.Numeric",
                true,
                ErrorPrimaryAction.TryAgain,
                true,
                false);

            map[BraltiErrorCode.ERR_DRIVER_BLOCKED_AV] = new ErrorDescriptor(
                BraltiErrorCode.ERR_DRIVER_BLOCKED_AV,
                "Error.DriverBlockedAv.Title",
                "Error.DriverBlockedAv.Body",
                "Error.Code.Numeric",
                true,
                ErrorPrimaryAction.ViewDiagnostics,
                true,
                false);

            map[BraltiErrorCode.ERR_BFE_DISABLED] = new ErrorDescriptor(
                BraltiErrorCode.ERR_BFE_DISABLED,
                "Error.BfeDisabled.Title",
                "Error.BfeDisabled.Body",
                "Error.Code.Numeric",
                true,
                ErrorPrimaryAction.TryAgain,
                true,
                false);

            map[BraltiErrorCode.ERR_INVALID_ARGS] = new ErrorDescriptor(
                BraltiErrorCode.ERR_INVALID_ARGS,
                "Error.InvalidArgs.Title",
                "Error.InvalidArgs.Body",
                "Error.InvalidArgs.Tag",
                false,
                ErrorPrimaryAction.OpenSettings,
                true,
                false);

            map[BraltiErrorCode.ERR_SERVICE_UNREACHABLE] = new ErrorDescriptor(
                BraltiErrorCode.ERR_SERVICE_UNREACHABLE,
                "Error.ServiceUnreachable.Title",
                "Error.ServiceUnreachable.Body",
                "Error.ServiceUnreachable.Tag",
                false,
                ErrorPrimaryAction.TryAgain,
                false,
                false);

            map[BraltiErrorCode.ERR_UAC_DENIED] = new ErrorDescriptor(
                BraltiErrorCode.ERR_UAC_DENIED,
                "Error.UacDenied.Title",
                "Error.UacDenied.Body",
                "Error.UacDenied.Tag",
                false,
                ErrorPrimaryAction.TryAgain,
                false,
                false);

            map[BraltiErrorCode.ERR_STARTUP_TIMEOUT] = new ErrorDescriptor(
                BraltiErrorCode.ERR_STARTUP_TIMEOUT,
                "Error.StartupTimeout.Title",
                "Error.StartupTimeout.Body",
                "Error.StartupTimeout.Tag",
                false,
                ErrorPrimaryAction.TryAgain,
                false,
                false);

            map[BraltiErrorCode.ERR_STOP_TIMEOUT] = new ErrorDescriptor(
                BraltiErrorCode.ERR_STOP_TIMEOUT,
                "Error.StopTimeout.Title",
                "Error.StopTimeout.Body",
                "Error.StopTimeout.Tag",
                false,
                ErrorPrimaryAction.TryAgain,
                false,
                false);

            map[BraltiErrorCode.ERR_RECOVERY_EXHAUSTED] = new ErrorDescriptor(
                BraltiErrorCode.ERR_RECOVERY_EXHAUSTED,
                "Error.RecoveryExhausted.Title",
                "Error.RecoveryExhausted.Body",
                "Error.Code.Numeric",
                true,
                ErrorPrimaryAction.TryAgain,
                false,
                false);

            map[BraltiErrorCode.ERR_CONFIG_RECOVERED] = new ErrorDescriptor(
                BraltiErrorCode.ERR_CONFIG_RECOVERED,
                "Error.ConfigRecovered.Title",
                "Error.ConfigRecovered.Body",
                "Error.ConfigRecovered.Tag",
                false,
                ErrorPrimaryAction.Dismiss,
                false,
                true);

            map[BraltiErrorCode.ERR_UNKNOWN] = new ErrorDescriptor(
                BraltiErrorCode.ERR_UNKNOWN,
                "Error.Unknown.Title",
                "Error.Unknown.Body",
                "Error.Code.Numeric",
                true,
                ErrorPrimaryAction.ViewDiagnostics,
                false,
                false);

            return map;
        }
    }
}
