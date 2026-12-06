using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AsciiHero
{
    internal static class LanApkTransfer
    {
        internal const long MaxBytes = 2L * 1024 * 1024 * 1024;
        const int BufferSize = 128 * 1024;
        const int TransferTimeoutMs = 10 * 60 * 1000;

        internal sealed class Offer : IDisposable
        {
            readonly TcpListener listener = new TcpListener(IPAddress.Any, 0);
            readonly IPAddress remote;
            readonly string path;
            TcpClient client;
            int stopped;
            internal readonly string Token = Guid.NewGuid().ToString("N");
            internal int Port { get; }
            internal long Bytes { get; }
            internal string Hash { get; }

            internal Offer(string path, IPAddress remote)
            {
                this.path = path;
                this.remote = remote;
                using (var file = File.OpenRead(path))
                {
                    Bytes = file.Length;
                    if (Bytes <= 0 || Bytes > MaxBytes) throw new IOException("Недопустимый размер APK");
                    Hash = Digest(file);
                }
                listener.Start(2);
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            }

            internal void Serve(CancellationToken cancellation)
            {
                using (cancellation.Register(Dispose))
                using (var timeout = new Timer(_ => Dispose(), null, 180000, Timeout.Infinite))
                {
                    while (Volatile.Read(ref stopped) == 0)
                    {
                        using (var socket = listener.AcceptTcpClient())
                        {
                            if (!remote.Equals(((IPEndPoint)socket.Client.RemoteEndPoint).Address)) continue;
                            Interlocked.Exchange(ref client, socket);
                            if (Volatile.Read(ref stopped) != 0) return;
                            socket.ReceiveTimeout = 4000;
                            socket.SendTimeout = 12000;
                            var stream = socket.GetStream();
                            var ticket = new byte[32];
                            try { ReadExactly(stream, ticket); }
                            catch (IOException) { continue; }
                            if (Encoding.ASCII.GetString(ticket) != Token) continue;
                            timeout.Change(TransferTimeoutMs, Timeout.Infinite);
                            using (var file = File.OpenRead(path)) file.CopyTo(stream, BufferSize);
                            return;
                        }
                    }
                }
            }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref stopped,1) != 0) return;
                listener.Stop();
                Interlocked.Exchange(ref client,null)?.Close();
            }
        }

        internal static string Download(IPAddress address, int port, string token, long size, string expectedHash,
            string directory, Action<long> progress, CancellationToken cancellation)
        {
            if (!LanTransport.IsLanAddress(address) || port < 1 || port > 65535 ||
                !Guid.TryParseExact(token, "N", out _) || size <= 0 || size > MaxBytes ||
                !IsDigest(expectedHash)) throw new IOException("Некорректное предложение обновления");
            Directory.CreateDirectory(directory);
            // Each attempt owns its own file so cancellation cannot delete a later download.
            string path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".apk");
            try
            {
                using (var socket = new TcpClient(AddressFamily.InterNetwork))
                using (cancellation.Register(socket.Close))
                using (var timeout = new Timer(_ => socket.Close(), null, TransferTimeoutMs, Timeout.Infinite))
                {
                    var connect = socket.ConnectAsync(address, port);
                    if (!connect.Wait(7000)) throw new IOException("Устройство не отвечает");
                    socket.ReceiveTimeout = 12000;
                    socket.SendTimeout = 7000;
                    var stream = socket.GetStream();
                    var ticket = Encoding.ASCII.GetBytes(token);
                    stream.Write(ticket, 0, ticket.Length);
                    using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                    {
                        var buffer = new byte[BufferSize];
                        long received = 0;
                        while (received < size)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            int count = stream.Read(buffer,0,(int)Math.Min(buffer.Length,size-received));
                            if (count == 0) throw new EndOfStreamException("Передача APK прервалась");
                            output.Write(buffer,0,count);
                            received += count;
                            progress(received);
                        }
                        output.Position = 0;
                        if (!StringComparer.OrdinalIgnoreCase.Equals(Digest(output),expectedHash))
                            throw new IOException("Контрольная сумма APK не совпала");
                    }
                }
                cancellation.ThrowIfCancellationRequested();
                return path;
            }
            catch
            {
                Delete(path);
                throw;
            }
        }

        internal static void Delete(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        internal static bool IsDigest(string value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (char c in value) if (!Uri.IsHexDigit(c)) return false;
            return true;
        }

        static string Digest(Stream file)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
        }

        static void ReadExactly(Stream stream, byte[] buffer)
        {
            int read = 0;
            while (read < buffer.Length)
            {
                int count = stream.Read(buffer, read, buffer.Length - read);
                if (count == 0) throw new EndOfStreamException();
                read += count;
            }
        }
    }
}
