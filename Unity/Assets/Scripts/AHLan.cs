using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AsciiHero
{
    // One TCP connection per guest. UDP is used exclusively to discover local lobbies.
    sealed class LanTransport : IDisposable
    {
        public const int Port = 38761;
        public const int Protocol = 1;
        const int MaxFrame = 1024 * 1024;
        static readonly byte[] Query = Encoding.ASCII.GetBytes("AsciiHero/LAN/1");
        public readonly ConcurrentQueue<Event> Input = new ConcurrentQueue<Event>();
        readonly ConcurrentDictionary<int, Peer> peers = new ConcurrentDictionary<int, Peer>();
        TcpListener listener;
        UdpClient discovery;
        TcpClient connecting;
        int nextId, disposed, pending;
        volatile bool cancelled;

        [Serializable]
        public sealed class Message
        {
            public int protocol = Protocol;
            public string kind, id, region, text, token, buildLabel, digest;
            public long build, bytes;
            public int port;
            public string[] receipts;
            public float x, y, z, heading, pace, flourish;
            public int number,mount,activity,armour,outfit;
            public bool flag,guard,dash;
        }

        public sealed class Event
        {
            public int peer;
            public Message message;
            public string error, address;
        }

        sealed class Peer : IDisposable
        {
            public TcpClient socket;
            public readonly ConcurrentQueue<byte[]> output = new ConcurrentQueue<byte[]>();
            public readonly SemaphoreSlim ready = new SemaphoreSlim(0);
            public int waiting;
            int closed;
            public void Dispose()
            {
                if (Interlocked.Exchange(ref closed,1) != 0) return;
                socket.Close();
                ready.Release();
            }
            public bool Closed => Volatile.Read(ref closed) != 0;
        }

        public static bool IsLanAddress(IPAddress address)
        {
            if (address.AddressFamily!=AddressFamily.InterNetwork) return false;
            var bytes=address.GetAddressBytes();
            return bytes[0]==10 || bytes[0]==192 && bytes[1]==168 ||
                bytes[0]==172 && bytes[1]>=16 && bytes[1]<=31 || bytes[0]==169 && bytes[1]==254;
        }

        static NetworkInterface[] Interfaces()
        {
            try { return NetworkInterface.GetAllNetworkInterfaces(); }
            catch (NetworkInformationException) { return Array.Empty<NetworkInterface>(); }
            catch (PlatformNotSupportedException) { return Array.Empty<NetworkInterface>(); }
        }

        public static string LocalAddress()
        {
            foreach (var adapter in Interfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var address in adapter.GetIPProperties().UnicastAddresses)
                    if (IsLanAddress(address.Address)) return address.Address.ToString();
            }
            try
            {
                foreach (var address in Dns.GetHostAddresses(Dns.GetHostName()))
                    if (IsLanAddress(address)) return address.ToString();
            }
            catch (SocketException) { }
            return "";
        }

        public void Host(string name)
        {
            listener = new TcpListener(IPAddress.Any, Port);
            listener.Start(10);
            discovery = new UdpClient(Port);
            byte[] answer = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Message { kind="lobby",text=name }));
            var udp = discovery;
            var tcp = listener;
            Task.Run(async () =>
            {
                try
                {
                    while (!cancelled)
                    {
                        var received = await udp.ReceiveAsync();
                        if (received.Buffer.Length != Query.Length) continue;
                        if (Encoding.ASCII.GetString(received.Buffer) != Encoding.ASCII.GetString(Query)) continue;
                        await udp.SendAsync(answer,answer.Length,received.RemoteEndPoint);
                    }
                }
                catch (ObjectDisposedException) { }
                catch (SocketException) { }
            });
            Task.Run(async () =>
            {
                try
                {
                    while (!cancelled)
                    {
                        var socket = await tcp.AcceptTcpClientAsync();
                        if (cancelled || peers.Count >= 12 || !IsLanAddress(((IPEndPoint)socket.Client.RemoteEndPoint).Address)) { socket.Close(); continue; }
                        Attach(Interlocked.Increment(ref nextId),socket);
                    }
                }
                catch (ObjectDisposedException) { }
                catch (SocketException e) { if (!cancelled) Push(new Event { error=e.Message }); }
            });
        }

        public void Join(IPAddress address)
        {
            var socket = connecting = new TcpClient(AddressFamily.InterNetwork);
            Task.Run(async () =>
            {
                try
                {
                    var work = socket.ConnectAsync(address,Port);
                    if (await Task.WhenAny(work,Task.Delay(5000)) != work) throw new IOException("Хост не ответил");
                    await work;
                    if (cancelled) return;
                    Attach(1,socket);
                    Push(new Event { peer=1,message=new Message { kind="connected" } });
                }
                catch (Exception e)
                {
                    socket.Close();
                    if (!cancelled) Push(new Event { error=e.Message });
                }
            });
        }

        public void Search()
        {
            discovery?.Close();
            var socket = discovery = new UdpClient(0) { EnableBroadcast=true };
            Task.Run(async () =>
            {
                try
                {
                    await socket.SendAsync(Query,Query.Length,new IPEndPoint(IPAddress.Broadcast,Port));
                    foreach (var adapter in Interfaces())
                    foreach (var nic in adapter.GetIPProperties().UnicastAddresses)
                    {
                        if (nic.Address.AddressFamily != AddressFamily.InterNetwork || nic.IPv4Mask == null ||
                            IPAddress.IsLoopback(nic.Address)) continue;
                        var address = nic.Address.GetAddressBytes(); var mask = nic.IPv4Mask.GetAddressBytes();
                        for (int i=0;i<4;i++) address[i]=(byte)(address[i] | ~mask[i]);
                        try { await socket.SendAsync(Query,Query.Length,new IPEndPoint(new IPAddress(address),Port)); }
                        catch (SocketException) { }
                    }
                    using (var timeout = new Timer(_ => socket.Close(),null,2400,Timeout.Infinite))
                    {
                        while (!cancelled)
                        {
                            var packet = await socket.ReceiveAsync();
                            if (packet.Buffer.Length > 512) continue;
                            var message = Decode(packet.Buffer);
                            if (message?.kind == "lobby") Push(new Event { message=message,address=packet.RemoteEndPoint.Address.ToString() });
                        }
                    }
                }
                catch (ObjectDisposedException) { }
                catch (SocketException) { }
                finally { socket.Close(); }
            });
        }

        static Message Decode(byte[] bytes)
        {
            try
            {
                var message = JsonUtility.FromJson<Message>(Encoding.UTF8.GetString(bytes));
                return message != null && message.protocol == Protocol ? message : null;
            }
            catch (ArgumentException) { return null; }
        }

        void Push(Event e)
        {
            if (Interlocked.Increment(ref pending) > 1024)
            {
                Interlocked.Decrement(ref pending);
                if (e.peer > 0) Close(e.peer);
                return;
            }
            Input.Enqueue(e);
        }

        public bool Read(out Event e)
        {
            if (!Input.TryDequeue(out e)) return false;
            Interlocked.Decrement(ref pending);
            return true;
        }

        void Attach(int id, TcpClient socket)
        {
            socket.NoDelay = true;
            socket.ReceiveTimeout = 24000;
            socket.SendTimeout = 7000;
            var peer = new Peer { socket=socket };
            peers[id]=peer;
            if (cancelled) { Close(id); return; }
            var stream = socket.GetStream();
            Task.Run(() =>
            {
                try
                {
                    using (var reader = new BinaryReader(stream,Encoding.UTF8,true))
                    {
                        while (!peer.Closed)
                        {
                            int count = reader.ReadInt32();
                            if (count < 2 || count > MaxFrame) break;
                            var bytes=reader.ReadBytes(count);
                            if (bytes.Length != count) break;
                            var packet=Decode(bytes);
                            if (packet == null || string.IsNullOrEmpty(packet.kind) || packet.kind.Length > 32) break;
                            Push(new Event { peer=id,message=packet });
                        }
                    }
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
                finally
                {
                    Close(id);
                    if (!cancelled) Push(new Event { peer=id,message=new Message { kind="disconnected" } });
                }
            });
            Task.Run(async () =>
            {
                try
                {
                    using (var writer = new BinaryWriter(stream,Encoding.UTF8,true))
                    {
                        while (!peer.Closed)
                        {
                            await peer.ready.WaitAsync();
                            if (!peer.output.TryDequeue(out var bytes)) continue;
                            Interlocked.Decrement(ref peer.waiting);
                            if (bytes.Length == 0) break;
                            writer.Write(bytes.Length);
                            writer.Write(bytes);
                            writer.Flush();
                        }
                    }
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
                finally { Close(id); }
            });
        }

        public void Send(int id, Message message)
        {
            if (!peers.TryGetValue(id,out var peer) || peer.Closed) return;
            var bytes=Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
            if (bytes.Length > MaxFrame || Interlocked.Increment(ref peer.waiting)>96) { Close(id); return; }
            peer.output.Enqueue(bytes);
            peer.ready.Release();
        }

        public void CloseAfterSend(int id)
        {
            if (!peers.TryGetValue(id, out var peer) || peer.Closed) return;
            Interlocked.Increment(ref peer.waiting);
            peer.output.Enqueue(Array.Empty<byte>());
            peer.ready.Release();
        }

        public IPAddress RemoteAddress(int id)
        {
            if (!peers.TryGetValue(id, out var peer) || peer.Closed) return null;
            try { return (peer.socket.Client?.RemoteEndPoint as IPEndPoint)?.Address; }
            catch (SocketException) { return null; }
            catch (ObjectDisposedException) { return null; }
        }

        public void Close(int id)
        {
            if (peers.TryRemove(id,out var peer)) peer.Dispose();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed,1)!=0) return;
            cancelled=true;
            listener?.Stop();
            discovery?.Close();
            connecting?.Close();
            foreach (var id in peers.Keys) Close(id);
        }
    }
}
