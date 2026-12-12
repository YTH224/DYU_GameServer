using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace BattleArena
{
    public sealed class UdpNetworkClient
    {
        UdpClient udp;
        int id,seq;
        string token,latest;
        readonly ConcurrentQueue<string> hints=new ConcurrentQueue<string>();
        public void Start(string host,int port,int playerId,string sessionToken)
        {
            id=playerId; token=sessionToken;
            udp=new UdpClient(AddressFamily.InterNetwork);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any,0));
            udp.Connect(host,port);
            try { udp.Client.IOControl((IOControlCode)(-1744830452),new byte[4],null); } catch (SocketException) { }
            _=Task.Run(ReceiveLoopAsync);
        }
        public void SendDirection(int dx,int dy)
        {
            if (udp==null) return;
            byte[] data=Encoding.ASCII.GetBytes($"MOVE|{id}|{++seq}|{dx}|{dy}|{token}");
            try { udp.Send(data,data.Length); } catch (SocketException) { }
        }
        async Task ReceiveLoopAsync()
        {
            var socket=udp;
            try
            {
                while (socket!=null)
                {
                    var packet=await socket.ReceiveAsync();
                    string message=Encoding.ASCII.GetString(packet.Buffer);
                    if (message.StartsWith("STATE|",StringComparison.Ordinal)) Interlocked.Exchange(ref latest,message);
                    else if (message.StartsWith("SETITEM|",StringComparison.Ordinal)) hints.Enqueue(message);
                }
            }
            catch (ObjectDisposedException) { }
            catch (SocketException) { }
        }
        public string Latest() => Interlocked.Exchange(ref latest,null);
        public bool TryHint(out string hint) => hints.TryDequeue(out hint);
        public void Stop() { var socket=udp; udp=null; socket?.Close(); }
    }
}
