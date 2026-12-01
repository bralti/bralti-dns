using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace BraltiDNS.Core.Validation
{
    public sealed class ArgumentValidationResult
    {
        private ArgumentValidationResult(
            bool isValid,
            string validationKey,
            string normalizedArguments,
            IList<string> tokens,
            string detail)
        {
            IsValid = isValid;
            ValidationKey = validationKey ?? string.Empty;
            NormalizedArguments = normalizedArguments ?? string.Empty;
            Tokens = tokens ?? new ReadOnlyCollection<string>(new string[0]);
            Detail = detail ?? string.Empty;
        }

        public bool IsValid { get; private set; }
        public string ValidationKey { get; private set; }
        public string NormalizedArguments { get; private set; }
        public IList<string> Tokens { get; private set; }
        public string Detail { get; private set; }

        public static ArgumentValidationResult Ok(string normalizedArguments, IList<string> tokens)
        {
            return new ArgumentValidationResult(
                true,
                string.Empty,
                normalizedArguments,
                new ReadOnlyCollection<string>(tokens),
                string.Empty);
        }

        public static ArgumentValidationResult Fail(string validationKey, string detail)
        {
            return new ArgumentValidationResult(false, validationKey, string.Empty, null, detail);
        }
    }

    public static class ArgumentValidator
    {
        public const int MaxTotalLength = 512;
        public const int MaxTokenCount = 32;
        public const int MaxFakeSlots = 30;
        public const int MaxFakeHexLength = 460;
        public const int MaxSniLength = 253;

        public const string ValEmpty = "Settings.CustomArgs.ValEmpty";
        public const string ValQuotes = "Settings.CustomArgs.ValQuotes";
        public const string ValUnsafeChars = "Settings.CustomArgs.ValUnsafeChars";
        public const string ValRestrictedFlag = "Settings.CustomArgs.ValRestrictedFlag";
        public const string ValInvalidArgs = "Settings.CustomArgs.ValInvalidArgs";

        private static readonly HashSet<string> BareShortFlags = new HashSet<string>(StringComparer.Ordinal)
        {
            "-1", "-2", "-3", "-4", "-5", "-6", "-7", "-8", "-9",
            "-p", "-q", "-r", "-s", "-a", "-m", "-w", "-n"
        };

        private static readonly HashSet<string> ValueShortFlags = new HashSet<string>(StringComparer.Ordinal)
        {
            "-f", "-e", "-k"
        };

        private static readonly HashSet<string> BareLongFlags = new HashSet<string>(StringComparer.Ordinal)
        {
            "--dns-verb",
            "--allow-no-sni",
            "--frag-by-sni",
            "--wrong-chksum",
            "--wrong-seq",
            "--native-frag",
            "--reverse-frag"
        };

        private static readonly HashSet<string> RequiredValueLongFlags = new HashSet<string>(StringComparer.Ordinal)
        {
            "--port",
            "--ip-id",
            "--dns-addr",
            "--dns-port",
            "--dnsv6-addr",
            "--dnsv6-port",
            "--set-ttl",
            "--min-ttl",
            "--fake-from-hex",
            "--fake-with-sni",
            "--fake-gen",
            "--fake-resend"
        };

        private static readonly HashSet<string> OptionalValueLongFlags = new HashSet<string>(StringComparer.Ordinal)
        {
            "--auto-ttl",
            "--max-payload"
        };

        private static readonly HashSet<string> FragmentSettingFlags = new HashSet<string>(StringComparer.Ordinal)
        {
            "-1", "-2", "-3", "-5", "-6", "-7", "-8", "-9", "-f", "-e"
        };

        private static readonly HashSet<string> NativeFragRequiringFlags = new HashSet<string>(StringComparer.Ordinal)
        {
            "--native-frag", "--reverse-frag", "-k", "-n"
        };

        public static ArgumentValidationResult Validate(string rawArguments)
        {
            if (string.IsNullOrWhiteSpace(rawArguments))
            {
                return ArgumentValidationResult.Fail(ValEmpty, "Arguments are empty.");
            }

            // 1. Reject control characters (< 0x20, 0x7F) and shell metacharacters.
            for (int i = 0; i < rawArguments.Length; i++)
            {
                char ch = rawArguments[i];
                if (ch < 0x20 || ch == 0x7F || IsShellMetaChar(ch))
                {
                    return ArgumentValidationResult.Fail(
                        ValUnsafeChars,
                        "Contains control character or prohibited shell metacharacter.");
                }
            }

            string trimmed = rawArguments.Trim();
            if (trimmed.Length == 0)
            {
                return ArgumentValidationResult.Fail(ValEmpty, "Arguments are empty.");
            }

            // 2. Tokenize and detect unbalanced quotation marks.
            List<string> rawTokens;
            string quoteError;
            if (!TryTokenize(trimmed, out rawTokens, out quoteError))
            {
                return ArgumentValidationResult.Fail(ValQuotes, quoteError);
            }

            // 3. Enforce hard character and token caps.
            if (trimmed.Length > MaxTotalLength)
            {
                return ArgumentValidationResult.Fail(
                    ValInvalidArgs,
                    "Total argument length exceeds 512 characters.");
            }

            if (rawTokens.Count == 0)
            {
                return ArgumentValidationResult.Fail(ValEmpty, "No tokens found.");
            }

            if (rawTokens.Count > MaxTokenCount)
            {
                return ArgumentValidationResult.Fail(
                    ValInvalidArgs,
                    "Token count exceeds 32 tokens.");
            }

            // 4. Exact-token allowlist and semantic validation.
            List<string> normalizedTokens = new List<string>(rawTokens.Count);
            bool hasDnsV4 = false;
            bool hasDnsV6 = false;
            bool hasFragmentSize = false;
            bool requiresFragmentSize = false;
            int cumulativeFakeSlots = 0;

            int index = 0;
            while (index < rawTokens.Count)
            {
                string token = rawTokens[index];
                if (string.IsNullOrEmpty(token))
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Empty token is not allowed.");
                }

                // Split --flag=value only to inspect restricted prefixes or exact allowed long value flags.
                string flagPart = token;
                string inlineValue = null;
                bool hasInlineEquals = false;
                int eqPos = token.IndexOf('=');
                if (token.StartsWith("--", StringComparison.Ordinal) && eqPos > 0)
                {
                    flagPart = token.Substring(0, eqPos);
                    inlineValue = token.Substring(eqPos + 1);
                    hasInlineEquals = true;
                }

                // Check restricted file-reading flags / prefixes (--blacklist, --black, --bl, --b, -b).
                if (IsRestrictedBlacklistFlag(flagPart))
                {
                    return ArgumentValidationResult.Fail(
                        ValRestrictedFlag,
                        "File-reading flag is disabled for security: " + flagPart);
                }

                // Any flag token itself must never contain path separators or colons.
                if (ContainsAnyPathSeparator(flagPart, true))
                {
                    return ArgumentValidationResult.Fail(
                        ValRestrictedFlag,
                        "Path separator is not permitted in token: " + flagPart);
                }

                // Bare short flags
                if (!hasInlineEquals && BareShortFlags.Contains(flagPart))
                {
                    if (FragmentSettingFlags.Contains(flagPart))
                    {
                        hasFragmentSize = true;
                    }

                    if (NativeFragRequiringFlags.Contains(flagPart))
                    {
                        requiresFragmentSize = true;
                    }

                    normalizedTokens.Add(flagPart);
                    index++;
                    continue;
                }

                // Value short flags (-f, -e, -k)
                if (!hasInlineEquals && ValueShortFlags.Contains(flagPart))
                {
                    if (index + 1 >= rawTokens.Count)
                    {
                        return ArgumentValidationResult.Fail(
                            ValInvalidArgs,
                            "Missing value for flag: " + flagPart);
                    }

                    string valueToken = rawTokens[index + 1];
                    if (ContainsAnyPathSeparator(valueToken, true))
                    {
                        return ArgumentValidationResult.Fail(
                            ValRestrictedFlag,
                            "Path separator is not permitted in value for " + flagPart);
                    }

                    int parsedVal;
                    if (!TryParseStrictInt(valueToken, 0, 65535, out parsedVal))
                    {
                        return ArgumentValidationResult.Fail(
                            ValInvalidArgs,
                            "Invalid range for " + flagPart + ": " + valueToken);
                    }

                    if (FragmentSettingFlags.Contains(flagPart))
                    {
                        hasFragmentSize = true;
                    }

                    if (NativeFragRequiringFlags.Contains(flagPart))
                    {
                        requiresFragmentSize = true;
                    }

                    normalizedTokens.Add(flagPart);
                    normalizedTokens.Add(parsedVal.ToString(CultureInfo.InvariantCulture));
                    index += 2;
                    continue;
                }

                // Bare long flags
                if (!hasInlineEquals && BareLongFlags.Contains(flagPart))
                {
                    if (NativeFragRequiringFlags.Contains(flagPart))
                    {
                        requiresFragmentSize = true;
                    }

                    normalizedTokens.Add(flagPart);
                    index++;
                    continue;
                }

                // Optional-value long flags (--auto-ttl, --max-payload)
                if (OptionalValueLongFlags.Contains(flagPart))
                {
                    string optVal = null;
                    bool consumedNext = false;

                    if (hasInlineEquals)
                    {
                        if (string.IsNullOrEmpty(inlineValue))
                        {
                            return ArgumentValidationResult.Fail(
                                ValInvalidArgs,
                                "Empty inline value for " + flagPart);
                        }

                        optVal = inlineValue;
                    }
                    else if (index + 1 < rawTokens.Count && !rawTokens[index + 1].StartsWith("-", StringComparison.Ordinal))
                    {
                        optVal = rawTokens[index + 1];
                        consumedNext = true;
                    }

                    if (optVal != null)
                    {
                        if (ContainsAnyPathSeparator(optVal, true))
                        {
                            return ArgumentValidationResult.Fail(
                                ValRestrictedFlag,
                                "Path separator is not permitted in value for " + flagPart);
                        }

                        string normalizedOpt;
                        if (string.Equals(flagPart, "--auto-ttl", StringComparison.Ordinal))
                        {
                            if (!TryValidateAutoTtl(optVal, out normalizedOpt))
                            {
                                return ArgumentValidationResult.Fail(
                                    ValInvalidArgs,
                                    "Invalid --auto-ttl value: " + optVal);
                            }
                        }
                        else
                        {
                            int maxPayload;
                            if (!TryParseStrictInt(optVal, 0, 65535, out maxPayload))
                            {
                                return ArgumentValidationResult.Fail(
                                    ValInvalidArgs,
                                    "Invalid --max-payload value: " + optVal);
                            }

                            normalizedOpt = maxPayload.ToString(CultureInfo.InvariantCulture);
                        }

                        normalizedTokens.Add(flagPart);
                        normalizedTokens.Add(normalizedOpt);
                        index += consumedNext ? 2 : 1;
                    }
                    else
                    {
                        normalizedTokens.Add(flagPart);
                        index++;
                    }

                    continue;
                }

                // Required-value long flags
                if (RequiredValueLongFlags.Contains(flagPart))
                {
                    string reqVal;
                    bool consumedNext = false;

                    if (hasInlineEquals)
                    {
                        if (string.IsNullOrEmpty(inlineValue))
                        {
                            return ArgumentValidationResult.Fail(
                                ValInvalidArgs,
                                "Missing value for " + flagPart);
                        }

                        reqVal = inlineValue;
                    }
                    else
                    {
                        if (index + 1 >= rawTokens.Count)
                        {
                            return ArgumentValidationResult.Fail(
                                ValInvalidArgs,
                                "Missing value for " + flagPart);
                        }

                        reqVal = rawTokens[index + 1];
                        consumedNext = true;
                    }

                    bool allowColon = string.Equals(flagPart, "--dnsv6-addr", StringComparison.Ordinal);
                    if (ContainsAnyPathSeparator(reqVal, !allowColon))
                    {
                        return ArgumentValidationResult.Fail(
                            ValRestrictedFlag,
                            "Path separator is not permitted in value for " + flagPart);
                    }

                    ArgumentValidationResult valueCheck = ValidateLongFlagValue(
                        flagPart,
                        reqVal,
                        ref hasDnsV4,
                        ref hasDnsV6,
                        ref cumulativeFakeSlots,
                        normalizedTokens);

                    if (valueCheck != null)
                    {
                        return valueCheck;
                    }

                    if (cumulativeFakeSlots > MaxFakeSlots)
                    {
                        return ArgumentValidationResult.Fail(
                            ValInvalidArgs,
                            "Cumulative fake-packet slot count exceeds 30.");
                    }

                    index += consumedNext ? 2 : 1;
                    continue;
                }

                // Check inline value of unrecognized flag for path separators as well.
                if (hasInlineEquals && ContainsAnyPathSeparator(inlineValue, true))
                {
                    return ArgumentValidationResult.Fail(
                        ValRestrictedFlag,
                        "Path separator is not permitted in argument.");
                }

                // Unknown flag, --debug-exit, prefix abbreviation, or positional argument.
                return ArgumentValidationResult.Fail(
                    ValInvalidArgs,
                    "Unsupported or unknown argument: " + token);
            }

            if (normalizedTokens.Count > MaxTokenCount)
            {
                return ArgumentValidationResult.Fail(
                    ValInvalidArgs,
                    "Normalized token count exceeds 32 tokens.");
            }

            // Semantic fragment-size prerequisite matching src/goodbyedpi.c:1136
            if (requiresFragmentSize && !hasFragmentSize)
            {
                return ArgumentValidationResult.Fail(
                    ValInvalidArgs,
                    "Native/reverse/keep-alive fragmentation requires a fragment size flag (-1..-3, -5..-9, -f, or -e).");
            }

            string normalized = string.Join(" ", normalizedTokens.ToArray());
            if (normalized.Length > MaxTotalLength)
            {
                return ArgumentValidationResult.Fail(
                    ValInvalidArgs,
                    "Normalized argument length exceeds 512 characters.");
            }

            return ArgumentValidationResult.Ok(normalized, normalizedTokens);
        }

        private static ArgumentValidationResult ValidateLongFlagValue(
            string flag,
            string value,
            ref bool hasDnsV4,
            ref bool hasDnsV6,
            ref int cumulativeFakeSlots,
            List<string> normalizedTokens)
        {
            if (string.Equals(flag, "--port", StringComparison.Ordinal))
            {
                int port;
                if (!TryParseStrictInt(value, 1, 65535, out port))
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Invalid --port value.");
                }

                normalizedTokens.Add(flag);
                normalizedTokens.Add(port.ToString(CultureInfo.InvariantCulture));
                return null;
            }

            if (string.Equals(flag, "--ip-id", StringComparison.Ordinal))
            {
                int ipId;
                if (!TryParseStrictInt(value, 0, 65535, out ipId))
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Invalid --ip-id value.");
                }

                normalizedTokens.Add(flag);
                normalizedTokens.Add(ipId.ToString(CultureInfo.InvariantCulture));
                return null;
            }

            if (string.Equals(flag, "--dns-addr", StringComparison.Ordinal))
            {
                if (hasDnsV4)
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Duplicate --dns-addr is not allowed.");
                }

                if (!IsStrictIpv4(value))
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Invalid IPv4 address for --dns-addr.");
                }

                hasDnsV4 = true;
                normalizedTokens.Add(flag);
                normalizedTokens.Add(value);
                return null;
            }

            if (string.Equals(flag, "--dns-port", StringComparison.Ordinal))
            {
                if (!hasDnsV4)
                {
                    return ArgumentValidationResult.Fail(
                        ValInvalidArgs,
                        "--dns-port requires a preceding --dns-addr.");
                }

                int dnsPort;
                if (!TryParseStrictInt(value, 1, 65535, out dnsPort))
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Invalid --dns-port value.");
                }

                normalizedTokens.Add(flag);
                normalizedTokens.Add(dnsPort.ToString(CultureInfo.InvariantCulture));
                return null;
            }

            if (string.Equals(flag, "--dnsv6-addr", StringComparison.Ordinal))
            {
                if (hasDnsV6)
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Duplicate --dnsv6-addr is not allowed.");
                }

                if (!IsStrictIpv6(value))
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Invalid IPv6 address for --dnsv6-addr.");
                }

                hasDnsV6 = true;
                normalizedTokens.Add(flag);
                normalizedTokens.Add(value);
                return null;
            }

            if (string.Equals(flag, "--dnsv6-port", StringComparison.Ordinal))
            {
                if (!hasDnsV6)
                {
                    return ArgumentValidationResult.Fail(
                        ValInvalidArgs,
                        "--dnsv6-port requires a preceding --dnsv6-addr.");
                }

                int dnsV6Port;
                if (!TryParseStrictInt(value, 1, 65535, out dnsV6Port))
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Invalid --dnsv6-port value.");
                }

                normalizedTokens.Add(flag);
                normalizedTokens.Add(dnsV6Port.ToString(CultureInfo.InvariantCulture));
                return null;
            }

            if (string.Equals(flag, "--set-ttl", StringComparison.Ordinal) ||
                string.Equals(flag, "--min-ttl", StringComparison.Ordinal))
            {
                int ttl;
                if (!TryParseStrictInt(value, 1, 255, out ttl))
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Invalid TTL value for " + flag);
                }

                normalizedTokens.Add(flag);
                normalizedTokens.Add(ttl.ToString(CultureInfo.InvariantCulture));
                return null;
            }

            if (string.Equals(flag, "--fake-from-hex", StringComparison.Ordinal))
            {
                if (!IsValidFakeHex(value))
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Invalid --fake-from-hex value.");
                }

                cumulativeFakeSlots += 1;
                normalizedTokens.Add(flag);
                normalizedTokens.Add(value);
                return null;
            }

            if (string.Equals(flag, "--fake-with-sni", StringComparison.Ordinal))
            {
                if (!IsValidRfc1035Hostname(value))
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Invalid --fake-with-sni hostname.");
                }

                cumulativeFakeSlots += 1;
                normalizedTokens.Add(flag);
                normalizedTokens.Add(value);
                return null;
            }

            if (string.Equals(flag, "--fake-gen", StringComparison.Ordinal))
            {
                int genCount;
                if (!TryParseStrictInt(value, 1, MaxFakeSlots, out genCount))
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Invalid --fake-gen count (must be 1..30).");
                }

                cumulativeFakeSlots += genCount;
                normalizedTokens.Add(flag);
                normalizedTokens.Add(genCount.ToString(CultureInfo.InvariantCulture));
                return null;
            }

            if (string.Equals(flag, "--fake-resend", StringComparison.Ordinal))
            {
                int resendCount;
                if (!TryParseStrictInt(value, 0, 100, out resendCount))
                {
                    return ArgumentValidationResult.Fail(ValInvalidArgs, "Invalid --fake-resend value (must be 0..100).");
                }

                normalizedTokens.Add(flag);
                normalizedTokens.Add(resendCount.ToString(CultureInfo.InvariantCulture));
                return null;
            }

            return ArgumentValidationResult.Fail(ValInvalidArgs, "Unhandled flag: " + flag);
        }

        private static bool IsShellMetaChar(char ch)
        {
            switch (ch)
            {
                case '&':
                case '|':
                case ';':
                case '>':
                case '<':
                case '`':
                case '$':
                case '%':
                case '^':
                case '!':
                case '(':
                case ')':
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsRestrictedBlacklistFlag(string flagPart)
        {
            if (string.IsNullOrEmpty(flagPart))
            {
                return false;
            }

            if (string.Equals(flagPart, "-b", StringComparison.OrdinalIgnoreCase) ||
                flagPart.StartsWith("-b", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (flagPart.StartsWith("--", StringComparison.Ordinal) &&
                flagPart.Length >= 3 &&
                "--blacklist".StartsWith(flagPart, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        private static bool ContainsAnyPathSeparator(string token, bool rejectColon)
        {
            if (string.IsNullOrEmpty(token))
            {
                return false;
            }

            for (int i = 0; i < token.Length; i++)
            {
                char ch = token[i];
                if (ch == '\\' || ch == '/')
                {
                    return true;
                }

                if (rejectColon && ch == ':')
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryTokenize(string input, out List<string> tokens, out string error)
        {
            tokens = new List<string>();
            error = null;

            StringBuilder current = new StringBuilder();
            bool inToken = false;
            char activeQuote = '\0';

            for (int i = 0; i < input.Length; i++)
            {
                char ch = input[i];

                if (activeQuote != '\0')
                {
                    if (ch == activeQuote)
                    {
                        activeQuote = '\0';
                    }
                    else
                    {
                        current.Append(ch);
                    }
                }
                else if (ch == '"' || ch == '\'')
                {
                    activeQuote = ch;
                    inToken = true;
                }
                else if (ch == ' ')
                {
                    if (inToken)
                    {
                        tokens.Add(current.ToString());
                        current.Length = 0;
                        inToken = false;
                    }
                }
                else
                {
                    current.Append(ch);
                    inToken = true;
                }
            }

            if (activeQuote != '\0')
            {
                error = "Unbalanced quotation marks detected.";
                return false;
            }

            if (inToken)
            {
                tokens.Add(current.ToString());
            }

            return true;
        }

        private static bool TryParseStrictInt(string text, int min, int max, out int value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch < '0' || ch > '9')
                {
                    return false;
                }
            }

            int parsed;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out parsed))
            {
                return false;
            }

            if (parsed < min || parsed > max)
            {
                return false;
            }

            value = parsed;
            return true;
        }

        private static bool TryValidateAutoTtl(string text, out string normalized)
        {
            normalized = null;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            if (text.IndexOf('-') >= 0)
            {
                string[] parts = text.Split('-');
                if (parts.Length != 3)
                {
                    return false;
                }

                int a1;
                int a2;
                int max;
                if (!TryParseStrictInt(parts[0], 1, 255, out a1) ||
                    !TryParseStrictInt(parts[1], 1, 255, out a2) ||
                    !TryParseStrictInt(parts[2], 1, 255, out max))
                {
                    return false;
                }

                normalized = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}-{1}-{2}",
                    a1,
                    a2,
                    max);
                return true;
            }

            int single;
            if (!TryParseStrictInt(text, 1, 255, out single))
            {
                return false;
            }

            normalized = single.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        private static bool IsStrictIpv4(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            string[] octets = text.Split('.');
            if (octets.Length != 4)
            {
                return false;
            }

            for (int i = 0; i < 4; i++)
            {
                string part = octets[i];
                if (part.Length == 0 || part.Length > 3)
                {
                    return false;
                }

                if (part.Length > 1 && part[0] == '0')
                {
                    return false;
                }

                int octetVal;
                if (!TryParseStrictInt(part, 0, 255, out octetVal))
                {
                    return false;
                }
            }

            IPAddress addr;
            return IPAddress.TryParse(text, out addr) && addr.AddressFamily == AddressFamily.InterNetwork;
        }

        private static bool IsStrictIpv6(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            if (text.IndexOf(':') < 0 || text.IndexOf('[') >= 0 || text.IndexOf(']') >= 0)
            {
                return false;
            }

            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                bool ok = (ch >= '0' && ch <= '9') ||
                          (ch >= 'a' && ch <= 'f') ||
                          (ch >= 'A' && ch <= 'F') ||
                          ch == ':' ||
                          ch == '.';
                if (!ok)
                {
                    return false;
                }
            }

            IPAddress addr;
            return IPAddress.TryParse(text, out addr) && addr.AddressFamily == AddressFamily.InterNetworkV6;
        }

        private static bool IsValidFakeHex(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            if (text.Length < 2 || text.Length > MaxFakeHexLength || (text.Length % 2) != 0)
            {
                return false;
            }

            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                bool isHex = (ch >= '0' && ch <= '9') ||
                             (ch >= 'a' && ch <= 'f') ||
                             (ch >= 'A' && ch <= 'F');
                if (!isHex)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsValidRfc1035Hostname(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > MaxSniLength)
            {
                return false;
            }

            if (text[0] == '.' || text[text.Length - 1] == '.')
            {
                return false;
            }

            string[] labels = text.Split('.');
            if (labels.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < labels.Length; i++)
            {
                string label = labels[i];
                if (label.Length == 0 || label.Length > 63)
                {
                    return false;
                }

                if (label[0] == '-' || label[label.Length - 1] == '-')
                {
                    return false;
                }

                for (int j = 0; j < label.Length; j++)
                {
                    char ch = label[j];
                    bool ok = (ch >= 'a' && ch <= 'z') ||
                              (ch >= 'A' && ch <= 'Z') ||
                              (ch >= '0' && ch <= '9') ||
                              ch == '-';
                    if (!ok)
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }
}
