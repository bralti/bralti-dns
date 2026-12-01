namespace BraltiDNS.Core.Models
{
    public enum BraltiErrorCode
    {
        None = 0,
        ERR_BINARY_MISSING = 1,
        ERR_DRIVER_MISSING = 2,
        ERR_DRIVER_SIGNATURE = 3,
        ERR_DRIVER_INCOMPATIBLE = 4,
        ERR_SERVICE_MARKED_FOR_DELETE = 5,
        ERR_DRIVER_BLOCKED_AV = 6,
        ERR_BFE_DISABLED = 7,
        ERR_INVALID_ARGS = 8,
        ERR_SERVICE_UNREACHABLE = 9,
        ERR_UAC_DENIED = 10,
        ERR_STARTUP_TIMEOUT = 11,
        ERR_STOP_TIMEOUT = 12,
        ERR_RECOVERY_EXHAUSTED = 13,
        ERR_CONFIG_RECOVERED = 14,
        ERR_UNKNOWN = 15
    }

    public enum ErrorPrimaryAction
    {
        TryAgain = 0,
        OpenSettings = 1,
        ViewDiagnostics = 2,
        Dismiss = 3
    }

    public sealed class ErrorDescriptor
    {
        public ErrorDescriptor(
            BraltiErrorCode errorCode,
            string titleKey,
            string bodyKey,
            string tagKey,
            bool useNumericCodeTag,
            ErrorPrimaryAction primaryAction,
            bool isFatalNonRecoverable,
            bool isInfoOnly)
        {
            ErrorCode = errorCode;
            TitleKey = titleKey;
            BodyKey = bodyKey;
            TagKey = tagKey;
            UseNumericCodeTag = useNumericCodeTag;
            PrimaryAction = primaryAction;
            IsFatalNonRecoverable = isFatalNonRecoverable;
            IsInfoOnly = isInfoOnly;
        }

        public BraltiErrorCode ErrorCode { get; private set; }
        public string TitleKey { get; private set; }
        public string BodyKey { get; private set; }
        public string TagKey { get; private set; }
        public bool UseNumericCodeTag { get; private set; }
        public ErrorPrimaryAction PrimaryAction { get; private set; }
        public bool IsFatalNonRecoverable { get; private set; }
        public bool IsInfoOnly { get; private set; }
    }
}
