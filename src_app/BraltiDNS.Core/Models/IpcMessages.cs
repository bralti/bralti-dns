using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace BraltiDNS.Core.Models
{
    public static class IpcCommand
    {
        public const string GetStatus = "GetStatus";
        public const string Connect = "Connect";
        public const string Disconnect = "Disconnect";
        public const string CancelRecovery = "CancelRecovery";
        public const string UpdateConfig = "UpdateConfig";
        public const string SetPermanentMode = "SetPermanentMode";
        public const string GetLogs = "GetLogs";
        public const string ClearLogs = "ClearLogs";
        public const string ReleaseIdle = "ReleaseIdle";
        public const string Subscribe = "Subscribe";
    }

    [DataContract]
    public sealed class IpcRequest
    {
        public IpcRequest()
        {
            Command = string.Empty;
            CorrelationId = string.Empty;
            DnsResolver = ServiceConfig.DnsYandexName;
            CustomArgs = string.Empty;
        }

        [DataMember(Name = "command", Order = 1)]
        public string Command { get; set; }

        [DataMember(Name = "correlationId", Order = 2)]
        public string CorrelationId { get; set; }

        [DataMember(Name = "presetIndex", Order = 3)]
        public int PresetIndex { get; set; }

        [DataMember(Name = "dnsResolver", Order = 4)]
        public string DnsResolver { get; set; }

        [DataMember(Name = "customArgs", Order = 5)]
        public string CustomArgs { get; set; }

        [DataMember(Name = "applyIfRunning", Order = 6)]
        public bool ApplyIfRunning { get; set; }

        [DataMember(Name = "permanentEnabled", Order = 7)]
        public bool PermanentEnabled { get; set; }

        [DataMember(Name = "sinceSequence", Order = 8)]
        public long SinceSequence { get; set; }

        public static IpcRequest Create(string command)
        {
            IpcRequest req = new IpcRequest();
            req.Command = command ?? string.Empty;
            req.CorrelationId = Guid.NewGuid().ToString("N");
            return req;
        }
    }

    [DataContract]
    public sealed class StatusSnapshot
    {
        public StatusSnapshot()
        {
            State = ProtectionState.Disconnected.ToString();
            PermanentEnabled = false;
            ActivePresetIndex = 0;
            DnsResolver = ServiceConfig.DnsYandexName;
            CustomArgs = string.Empty;
            ErrorKey = string.Empty;
            NativeErrorCode = 0;
            RetryAttempt = 0;
            RetryMax = 3;
            ConfigRecovered = false;
            EnginePid = 0;
            Version = BraltiConstants.AppVersion;
            StoppedMidSession = false;
        }

        [DataMember(Name = "state", Order = 1)]
        public string State { get; set; }

        [DataMember(Name = "permanentEnabled", Order = 2)]
        public bool PermanentEnabled { get; set; }

        [DataMember(Name = "activePresetIndex", Order = 3)]
        public int ActivePresetIndex { get; set; }

        [DataMember(Name = "dnsResolver", Order = 4)]
        public string DnsResolver { get; set; }

        [DataMember(Name = "customArgs", Order = 5)]
        public string CustomArgs { get; set; }

        [DataMember(Name = "errorKey", Order = 6)]
        public string ErrorKey { get; set; }

        [DataMember(Name = "nativeErrorCode", Order = 7)]
        public int NativeErrorCode { get; set; }

        [DataMember(Name = "retryAttempt", Order = 8)]
        public int RetryAttempt { get; set; }

        [DataMember(Name = "retryMax", Order = 9)]
        public int RetryMax { get; set; }

        [DataMember(Name = "configRecovered", Order = 10)]
        public bool ConfigRecovered { get; set; }

        [DataMember(Name = "enginePid", Order = 11)]
        public int EnginePid { get; set; }

        [DataMember(Name = "version", Order = 12)]
        public string Version { get; set; }

        [DataMember(Name = "stoppedMidSession", Order = 13)]
        public bool StoppedMidSession { get; set; }

        public ProtectionState GetProtectionState()
        {
            ProtectionState parsed;
            if (!string.IsNullOrEmpty(State) && Enum.TryParse<ProtectionState>(State, true, out parsed))
            {
                return parsed;
            }

            return ProtectionState.Disconnected;
        }

        public void SetProtectionState(ProtectionState state)
        {
            State = state.ToString();
        }

        public BraltiErrorCode GetErrorCode()
        {
            BraltiErrorCode parsed;
            if (!string.IsNullOrEmpty(ErrorKey) && Enum.TryParse<BraltiErrorCode>(ErrorKey, true, out parsed))
            {
                return parsed;
            }

            return BraltiErrorCode.None;
        }

        public void SetErrorCode(BraltiErrorCode code)
        {
            ErrorKey = code == BraltiErrorCode.None ? string.Empty : code.ToString();
        }

        public StatusSnapshot Clone()
        {
            StatusSnapshot copy = new StatusSnapshot();
            copy.State = State ?? ProtectionState.Disconnected.ToString();
            copy.PermanentEnabled = PermanentEnabled;
            copy.ActivePresetIndex = ActivePresetIndex;
            copy.DnsResolver = DnsResolver ?? ServiceConfig.DnsYandexName;
            copy.CustomArgs = CustomArgs ?? string.Empty;
            copy.ErrorKey = ErrorKey ?? string.Empty;
            copy.NativeErrorCode = NativeErrorCode;
            copy.RetryAttempt = RetryAttempt;
            copy.RetryMax = RetryMax;
            copy.ConfigRecovered = ConfigRecovered;
            copy.EnginePid = EnginePid;
            copy.Version = Version ?? BraltiConstants.AppVersion;
            copy.StoppedMidSession = StoppedMidSession;
            return copy;
        }
    }

    [DataContract]
    public sealed class LogEntry
    {
        public LogEntry()
        {
            TimestampUtc = string.Empty;
            Text = string.Empty;
        }

        [DataMember(Name = "sequence", Order = 1)]
        public long Sequence { get; set; }

        [DataMember(Name = "timestampUtc", Order = 2)]
        public string TimestampUtc { get; set; }

        [DataMember(Name = "text", Order = 3)]
        public string Text { get; set; }
    }

    [DataContract]
    public sealed class LogBatch
    {
        public LogBatch()
        {
            Entries = new List<LogEntry>();
            MaxLines = 1000;
        }

        [DataMember(Name = "entries", Order = 1)]
        public List<LogEntry> Entries { get; set; }

        [DataMember(Name = "totalLines", Order = 2)]
        public int TotalLines { get; set; }

        [DataMember(Name = "maxLines", Order = 3)]
        public int MaxLines { get; set; }

        [DataMember(Name = "latestSequence", Order = 4)]
        public long LatestSequence { get; set; }
    }

    [DataContract]
    public sealed class IpcResponse
    {
        public IpcResponse()
        {
            CorrelationId = string.Empty;
            ErrorKey = string.Empty;
            ValidationKey = string.Empty;
        }

        [DataMember(Name = "success", Order = 1)]
        public bool Success { get; set; }

        [DataMember(Name = "correlationId", Order = 2)]
        public string CorrelationId { get; set; }

        [DataMember(Name = "errorKey", Order = 3)]
        public string ErrorKey { get; set; }

        [DataMember(Name = "validationKey", Order = 4)]
        public string ValidationKey { get; set; }

        [DataMember(Name = "nativeErrorCode", Order = 5)]
        public int NativeErrorCode { get; set; }

        [DataMember(Name = "status", Order = 6)]
        public StatusSnapshot Status { get; set; }

        [DataMember(Name = "logs", Order = 7)]
        public LogBatch Logs { get; set; }

        public BraltiErrorCode GetErrorCode()
        {
            BraltiErrorCode parsed;
            if (!string.IsNullOrEmpty(ErrorKey) && Enum.TryParse<BraltiErrorCode>(ErrorKey, true, out parsed))
            {
                return parsed;
            }

            return BraltiErrorCode.None;
        }

        public static IpcResponse Ok(string correlationId, StatusSnapshot status)
        {
            IpcResponse resp = new IpcResponse();
            resp.Success = true;
            resp.CorrelationId = correlationId ?? string.Empty;
            resp.Status = status;
            return resp;
        }

        public static IpcResponse OkLogs(string correlationId, LogBatch logs)
        {
            IpcResponse resp = new IpcResponse();
            resp.Success = true;
            resp.CorrelationId = correlationId ?? string.Empty;
            resp.Logs = logs;
            return resp;
        }

        public static IpcResponse Fail(
            string correlationId,
            BraltiErrorCode errorCode,
            int nativeErrorCode,
            string validationKey,
            StatusSnapshot status)
        {
            IpcResponse resp = new IpcResponse();
            resp.Success = false;
            resp.CorrelationId = correlationId ?? string.Empty;
            resp.ErrorKey = errorCode == BraltiErrorCode.None ? string.Empty : errorCode.ToString();
            resp.NativeErrorCode = nativeErrorCode;
            resp.ValidationKey = validationKey ?? string.Empty;
            resp.Status = status;
            return resp;
        }
    }
}
