using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Channels;
using BattleArena;
using Newtonsoft.Json;

namespace BattleArenaServer;

public sealed class ClientSession(Socket socket)
{
    readonly Channel<Notice> outgoing = Channel.CreateBounded<Notice>(new BoundedChannelOptions(256) { SingleReader=true });
    public Account Account { get; set; } = null!;
    public string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
    public IPEndPoint? Endpoint { get; set; }
    public int Sequence { get; set; }
    public Room? Room { get; set; }
    public bool Queued { get; set; }
    public int Id => Account.Id;

    public async Task<Request?> ReadAsync()
    {
        string? json = await PacketHelper.ReceiveAsync(socket);
        return json == null ? null : JsonConvert.DeserializeObject<Request>(json);
    }

    public void Send(Notice packet)
    {
        if (packet.ServerTime == 0) packet.ServerTime = Clock.Now;
        if (!outgoing.Writer.TryWrite(packet)) Close();
    }

    public async Task WriteAsync()
    {
        try
        {
            await foreach (var message in outgoing.Reader.ReadAllAsync())
                await PacketHelper.SendAsync(socket,message);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException) { Close(); }
    }

    public void Close()
    {
        outgoing.Writer.TryComplete();
        socket.Dispose();
    }
}
