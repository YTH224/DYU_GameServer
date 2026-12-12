using System;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;


namespace BattleArena
{
    public sealed class NetworkClient
    {
        TcpClient client;
        NetworkStream stream;
        enum LinkState { Opening, Connected, Closed }
        volatile LinkState state;
        readonly ConcurrentQueue<string> receiveQueue=new ConcurrentQueue<string>();
        readonly SemaphoreSlim sendLock=new SemaphoreSlim(1,1);
        public bool IsConnected => state == LinkState.Connected;
        public bool IsClosedAndDrained => state == LinkState.Closed && receiveQueue.IsEmpty;

        public async Task ConnectAsync(string host,int port)
        {
            client=new TcpClient { NoDelay=true };
            try
            {
                Task connect=client.ConnectAsync(host,port);
                if (await Task.WhenAny(connect,Task.Delay(5000))!=connect) throw new TimeoutException("Connection timed out");
                await connect;
                stream=client.GetStream(); state=LinkState.Connected;
                _=Task.Run(ReceiveLoopAsync);
            }
            catch { Disconnect(); throw; }
        }

        public async Task SendAsync(Request request)
        {
            byte[] body=Encoding.UTF8.GetBytes(WireCodec.Encode(request));
            byte[] header=BitConverter.GetBytes(body.Length);
            byte[] full=new byte[header.Length+body.Length];
            Buffer.BlockCopy(header,0,full,0,header.Length);
            Buffer.BlockCopy(body,0,full,header.Length,body.Length);
            await sendLock.WaitAsync();
            try
            {
                if (!IsConnected) throw new InvalidOperationException("Connection closed");
                await stream.WriteAsync(full,0,full.Length);
            }
            finally { sendLock.Release(); }
        }

        async Task ReceiveLoopAsync()
        {
            try
            {
                while (IsConnected)
                {
                    byte[] header=await ReadExactAsync(4);
                    if (header==null) break;
                    int length=BitConverter.ToInt32(header,0);
                    if (length<=0 || length>65535) break;
                    byte[] body=await ReadExactAsync(length);
                    if (body==null) break;
                    receiveQueue.Enqueue(Encoding.UTF8.GetString(body));
                }
            }
            catch (Exception) when (!IsConnected) { }
            catch (System.IO.IOException) { }
            catch (SocketException) { }
            finally { Disconnect(); }
        }

        async Task<byte[]> ReadExactAsync(int count)
        {
            byte[] buffer=new byte[count];
            int received=0;
            while (received<count)
            {
                int n=await stream.ReadAsync(buffer,received,count-received);
                if (n==0) return null;
                received+=n;
            }
            return buffer;
        }
        public bool TryGetMessage(out string json) => receiveQueue.TryDequeue(out json);
        public void Disconnect() { state=LinkState.Closed; client?.Close(); }
    }
}
