using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BraltiDNS.Core.Models;

namespace BraltiDNS.Core.Logging
{
    public sealed class BoundedLogBuffer
    {
        public const int DefaultMaxLines = 1000;
        public const int DefaultMaxBytes = 1048576;

        private sealed class StoredEntry
        {
            public LogEntry Entry;
            public int ByteLength;
        }

        private readonly object _sync = new object();
        private readonly LinkedList<StoredEntry> _entries = new LinkedList<StoredEntry>();
        private readonly int _maxLines;
        private readonly int _maxBytes;
        private int _totalBytes;
        private long _sequence;

        public BoundedLogBuffer()
            : this(DefaultMaxLines, DefaultMaxBytes)
        {
        }

        public BoundedLogBuffer(int maxLines, int maxBytes)
        {
            if (maxLines <= 0)
            {
                throw new ArgumentOutOfRangeException("maxLines");
            }

            if (maxBytes <= 0)
            {
                throw new ArgumentOutOfRangeException("maxBytes");
            }

            _maxLines = maxLines;
            _maxBytes = maxBytes;
        }

        public int MaxLines
        {
            get { return _maxLines; }
        }

        public int MaxBytes
        {
            get { return _maxBytes; }
        }

        public int Count
        {
            get
            {
                lock (_sync)
                {
                    return _entries.Count;
                }
            }
        }

        public int TotalBytes
        {
            get
            {
                lock (_sync)
                {
                    return _totalBytes;
                }
            }
        }

        public long LatestSequence
        {
            get
            {
                lock (_sync)
                {
                    return _sequence;
                }
            }
        }

        public long Append(string message)
        {
            if (message == null)
            {
                return LatestSequence;
            }

            string normalized = message.Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = normalized.Split('\n');
            long lastSeq = 0;

            lock (_sync)
            {
                string timestamp = DateTime.UtcNow.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);

                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (lines.Length > 1 && line.Length == 0 && i == lines.Length - 1)
                    {
                        continue;
                    }

                    string boundedLine = TruncateToMaxUtf8Bytes(line, _maxBytes);
                    int byteCount = Encoding.UTF8.GetByteCount(boundedLine);

                    _sequence++;
                    lastSeq = _sequence;

                    LogEntry entry = new LogEntry();
                    entry.Sequence = _sequence;
                    entry.TimestampUtc = timestamp;
                    entry.Text = boundedLine;

                    StoredEntry stored = new StoredEntry();
                    stored.Entry = entry;
                    stored.ByteLength = byteCount;

                    _entries.AddLast(stored);
                    _totalBytes += byteCount;

                    while (_entries.Count > _maxLines || (_totalBytes > _maxBytes && _entries.Count > 1))
                    {
                        StoredEntry oldest = _entries.First.Value;
                        _entries.RemoveFirst();
                        _totalBytes -= oldest.ByteLength;
                        if (_totalBytes < 0)
                        {
                            _totalBytes = 0;
                        }
                    }
                }

                return lastSeq == 0 ? _sequence : lastSeq;
            }
        }

        public LogBatch GetSince(long sinceSequence)
        {
            lock (_sync)
            {
                LogBatch batch = new LogBatch();
                batch.TotalLines = _entries.Count;
                batch.MaxLines = _maxLines;
                batch.LatestSequence = _sequence;

                LinkedListNode<StoredEntry> node = _entries.First;
                while (node != null)
                {
                    LogEntry e = node.Value.Entry;
                    if (e.Sequence > sinceSequence)
                    {
                        LogEntry copy = new LogEntry();
                        copy.Sequence = e.Sequence;
                        copy.TimestampUtc = e.TimestampUtc;
                        copy.Text = e.Text;
                        batch.Entries.Add(copy);
                    }

                    node = node.Next;
                }

                return batch;
            }
        }

        public LogBatch GetAll()
        {
            return GetSince(0);
        }

        public void Clear()
        {
            lock (_sync)
            {
                _entries.Clear();
                _totalBytes = 0;
            }
        }

        private static string TruncateToMaxUtf8Bytes(string text, int maxBytes)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            if (Encoding.UTF8.GetByteCount(text) <= maxBytes)
            {
                return text;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(text);
            int length = maxBytes;
            while (length > 0 && (bytes[length] & 0xC0) == 0x80)
            {
                length--;
            }

            return Encoding.UTF8.GetString(bytes, 0, length);
        }
    }
}
