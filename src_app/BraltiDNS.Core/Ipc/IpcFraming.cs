using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BraltiDNS.Core.Ipc
{
    public static class IpcFraming
    {
        public const int MaxFrameBytes = 65536;
        public const int HeaderBytes = 4;

        public static byte[] Serialize<T>(T value)
        {
            if (object.ReferenceEquals(value, null))
            {
                throw new ArgumentNullException("value");
            }

            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
            using (MemoryStream ms = new MemoryStream())
            {
                serializer.WriteObject(ms, value);
                byte[] payload = ms.ToArray();
                if (payload.Length > MaxFrameBytes)
                {
                    throw new InvalidDataException("Serialized IPC frame exceeds 65,536-byte limit.");
                }

                return payload;
            }
        }

        public static T Deserialize<T>(byte[] payload)
        {
            if (payload == null)
            {
                throw new ArgumentNullException("payload");
            }

            if (payload.Length == 0 || payload.Length > MaxFrameBytes)
            {
                throw new InvalidDataException("IPC frame size is out of valid range (1..65536 bytes).");
            }

            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
            using (MemoryStream ms = new MemoryStream(payload, false))
            {
                return (T)serializer.ReadObject(ms);
            }
        }

        public static void WriteFrame(Stream stream, byte[] payload)
        {
            if (stream == null)
            {
                throw new ArgumentNullException("stream");
            }

            if (payload == null)
            {
                throw new ArgumentNullException("payload");
            }

            if (payload.Length == 0 || payload.Length > MaxFrameBytes)
            {
                throw new InvalidDataException("IPC frame length must be between 1 and 65,536 bytes.");
            }

            byte[] header = EncodeLength((uint)payload.Length);
            stream.Write(header, 0, HeaderBytes);
            stream.Write(payload, 0, payload.Length);
            stream.Flush();
        }

        public static byte[] ReadFrame(Stream stream)
        {
            if (stream == null)
            {
                throw new ArgumentNullException("stream");
            }

            byte[] header = new byte[HeaderBytes];
            int headerRead = ReadExactOrEof(stream, header, HeaderBytes);
            if (headerRead == 0)
            {
                return null;
            }

            if (headerRead < HeaderBytes)
            {
                throw new EndOfStreamException("Truncated IPC frame header.");
            }

            uint length = DecodeLength(header);
            if (length == 0 || length > MaxFrameBytes)
            {
                throw new InvalidDataException("IPC frame length exceeds 65,536-byte limit or is zero.");
            }

            byte[] payload = new byte[length];
            int payloadRead = ReadExactOrEof(stream, payload, (int)length);
            if (payloadRead < (int)length)
            {
                throw new EndOfStreamException("Truncated IPC frame payload.");
            }

            return payload;
        }

        public static async Task WriteFrameAsync(Stream stream, byte[] payload, CancellationToken cancellationToken)
        {
            if (stream == null)
            {
                throw new ArgumentNullException("stream");
            }

            if (payload == null)
            {
                throw new ArgumentNullException("payload");
            }

            if (payload.Length == 0 || payload.Length > MaxFrameBytes)
            {
                throw new InvalidDataException("IPC frame length must be between 1 and 65,536 bytes.");
            }

            byte[] header = EncodeLength((uint)payload.Length);
            await stream.WriteAsync(header, 0, HeaderBytes, cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(payload, 0, payload.Length, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        public static async Task<byte[]> ReadFrameAsync(Stream stream, CancellationToken cancellationToken)
        {
            if (stream == null)
            {
                throw new ArgumentNullException("stream");
            }

            byte[] header = new byte[HeaderBytes];
            int headerRead = await ReadExactOrEofAsync(stream, header, HeaderBytes, cancellationToken).ConfigureAwait(false);
            if (headerRead == 0)
            {
                return null;
            }

            if (headerRead < HeaderBytes)
            {
                throw new EndOfStreamException("Truncated IPC frame header.");
            }

            uint length = DecodeLength(header);
            if (length == 0 || length > MaxFrameBytes)
            {
                throw new InvalidDataException("IPC frame length exceeds 65,536-byte limit or is zero.");
            }

            byte[] payload = new byte[length];
            int payloadRead = await ReadExactOrEofAsync(stream, payload, (int)length, cancellationToken).ConfigureAwait(false);
            if (payloadRead < (int)length)
            {
                throw new EndOfStreamException("Truncated IPC frame payload.");
            }

            return payload;
        }

        public static void WriteMessage<T>(Stream stream, T message)
        {
            byte[] payload = Serialize<T>(message);
            WriteFrame(stream, payload);
        }

        public static T ReadMessage<T>(Stream stream) where T : class
        {
            byte[] payload = ReadFrame(stream);
            if (payload == null)
            {
                return null;
            }

            return Deserialize<T>(payload);
        }

        public static Task WriteMessageAsync<T>(Stream stream, T message, CancellationToken cancellationToken)
        {
            byte[] payload = Serialize<T>(message);
            return WriteFrameAsync(stream, payload, cancellationToken);
        }

        public static async Task<T> ReadMessageAsync<T>(Stream stream, CancellationToken cancellationToken) where T : class
        {
            byte[] payload = await ReadFrameAsync(stream, cancellationToken).ConfigureAwait(false);
            if (payload == null)
            {
                return null;
            }

            return Deserialize<T>(payload);
        }

        public static async Task<T> ReadMessageWithTimeoutAsync<T>(
            Stream stream,
            int timeoutMs,
            CancellationToken cancellationToken) where T : class
        {
            using (CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                Task<T> readTask = ReadMessageAsync<T>(stream, linkedCts.Token);
                Task delayTask = Task.Delay(timeoutMs, linkedCts.Token);
                Task completed = await Task.WhenAny(readTask, delayTask).ConfigureAwait(false);
                if (completed == readTask)
                {
                    linkedCts.Cancel();
                    return await readTask.ConfigureAwait(false);
                }

                linkedCts.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
                throw new TimeoutException("Timed out waiting for IPC response.");
            }
        }

        public static async Task WriteMessageWithTimeoutAsync<T>(
            Stream stream,
            T message,
            int timeoutMs,
            CancellationToken cancellationToken)
        {
            using (CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                Task writeTask = WriteMessageAsync<T>(stream, message, linkedCts.Token);
                Task delayTask = Task.Delay(timeoutMs, linkedCts.Token);
                Task completed = await Task.WhenAny(writeTask, delayTask).ConfigureAwait(false);
                if (completed == writeTask)
                {
                    linkedCts.Cancel();
                    await writeTask.ConfigureAwait(false);
                    return;
                }

                linkedCts.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
                throw new TimeoutException("Timed out writing IPC request.");
            }
        }

        private static byte[] EncodeLength(uint length)
        {
            byte[] buffer = new byte[HeaderBytes];
            buffer[0] = (byte)(length & 0xFF);
            buffer[1] = (byte)((length >> 8) & 0xFF);
            buffer[2] = (byte)((length >> 16) & 0xFF);
            buffer[3] = (byte)((length >> 24) & 0xFF);
            return buffer;
        }

        private static uint DecodeLength(byte[] header)
        {
            return (uint)header[0]
                | ((uint)header[1] << 8)
                | ((uint)header[2] << 16)
                | ((uint)header[3] << 24);
        }

        private static int ReadExactOrEof(Stream stream, byte[] buffer, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, total, count - total);
                if (read <= 0)
                {
                    return total;
                }

                total += read;
            }

            return total;
        }

        private static async Task<int> ReadExactOrEofAsync(
            Stream stream,
            byte[] buffer,
            int count,
            CancellationToken cancellationToken)
        {
            int total = 0;
            while (total < count)
            {
                int read = await stream.ReadAsync(buffer, total, count - total, cancellationToken).ConfigureAwait(false);
                if (read <= 0)
                {
                    return total;
                }

                total += read;
            }

            return total;
        }
    }
}
