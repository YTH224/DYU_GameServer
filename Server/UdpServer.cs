using System.Net;
using System.Net.Sockets;
using System.Text;

namespace BattleArenaServer;

public sealed class UdpServer : IDisposable
{
    readonly Socket socket = new(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
    public UdpServer(IPAddress address,int port)
    {
        socket.Bind(new IPEndPoint(address,port));
        if (OperatingSystem.IsWindows())
            socket.IOControl((IOControlCode)(-1744830452),new byte[4],null);
    }

    public async Task RunAsync(GameLoop world,CancellationToken stop)
    {
        byte[] buffer = new byte[512];
        var any = new IPEndPoint(IPAddress.Any,0);
        while (!stop.IsCancellationRequested)
        {
            var from = await socket.ReceiveFromAsync(buffer.AsMemory(),SocketFlags.None,any,stop);
            string[] fields = Encoding.ASCII.GetString(buffer,0,from.ReceivedBytes).Split('|');
            if (fields.Length == 6 && fields[0] == "MOVE" &&
                int.TryParse(fields[1],out int id) && int.TryParse(fields[2],out int seq) &&
                int.TryParse(fields[3],out int dx) && int.TryParse(fields[4],out int dy) &&
                dx is >= -1 and <= 1 && dy is >= -1 and <= 1)
                world.Input(id,seq,dx,dy,fields[5],(IPEndPoint)from.RemoteEndPoint);
        }
    }

    public void Send(byte[] data, ClientSession? target)
    {
        if (target?.Endpoint == null) return;
        try { socket.SendTo(data,target.Endpoint); }
        catch (SocketException) { }
    }

    public void Dispose() => socket.Dispose();
}
