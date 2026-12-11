using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using BattleArena;
using Newtonsoft.Json;

namespace BattleArenaServer;

public sealed class GameServer
{
    readonly ConcurrentDictionary<string,(Account Account,long Expires)> tickets = new();
    readonly PlayerRepository accounts;
    readonly MatchRepository matches;
    readonly GameLoop world;
    readonly int gamePort, udpPort;

    GameServer(PlayerRepository accounts,MatchRepository matches,GameLoop world,int gamePort,int udpPort)
    {
        this.accounts=accounts; this.matches=matches; this.world=world;
        this.gamePort=gamePort; this.udpPort=udpPort;
    }

    static async Task AcceptAsync(TcpListener listener,Func<Socket,Task> serve,CancellationToken stop)
    {
        listener.Start();
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var socket=await listener.AcceptSocketAsync(stop);
                socket.NoDelay=true;
                _=Task.Run(async () =>
                {
                    using (socket)
                        try { await serve(socket); }
                        catch (Exception ex) when (ex is not OutOfMemoryException)
                        { Console.Error.WriteLine($"[session] {ex.GetType().Name}"); }
                });
            }
        }
        finally { listener.Stop(); }
    }

    async Task LoginServiceAsync(Socket socket)
    {
        while (await PacketHelper.ReceiveAsync(socket) is string json)
        {
            var req=JsonConvert.DeserializeObject<Request>(json);
            if (req==null) return;
            var res=new Notice {ServerTime=Clock.Now};
            switch(req.Type)
            {
                case "C2S_ResisterReq":
                    res.Type="S2C_ResisterRes";
                    res.Code=await accounts.RegisterAsync(req.ID??"",req.Password??"");
                    res.Result=res.Code=="OK";
                    break;
                case "C2S_LoginReq":
                    res.Type="S2C_LoginRes";
                    var user=await accounts.LoginAsync(req.ID??"",req.Password??"");
                    if (user==null) { res.Code="BadLogin"; break; }
                    foreach(var old in tickets.Where(t=>t.Value.Expires<Clock.Now)) tickets.TryRemove(old.Key,out _);
                    res.Ticket=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                    tickets[res.Ticket]=(user,Clock.Now+60000);
                    res.GamePort=gamePort; res.Result=true; res.Code="OK";
                    break;
                default: res.Type="S2C_Error"; res.Code="LoginRequired"; break;
            }
            await PacketHelper.SendAsync(socket,res);
            if (res.Type=="S2C_LoginRes" && res.Result) return;
        }
    }

    async Task GameServiceAsync(Socket socket)
    {
        var s=new ClientSession(socket);
        var first=await s.ReadAsync();
        if (first?.Type!="C2S_EnterGameReq" || !tickets.TryRemove(first.Ticket??"",out var ticket) || ticket.Expires<Clock.Now)
        {
            await PacketHelper.SendAsync(socket,new Notice {Type="S2C_EnterGameRes",Code="InvalidTicket"});
            return;
        }
        if (!world.Enter(s,ticket.Account))
        {
            await PacketHelper.SendAsync(socket,new Notice {Type="S2C_EnterGameRes",Code="AlreadyOnline"});
            return;
        }
        var writer=s.WriteAsync();
        try
        {
            s.Send(new Notice {Type="S2C_EnterGameRes",Result=true,Id=s.Id,Token=s.Token,UdpPort=udpPort,Nickname=s.Account.Nickname});
            s.Send(await matches.HistoryAsync(s.Id,0));
            while (await s.ReadAsync() is Request req)
            {
                switch(req.Type)
                {
                    case "C2S_CheckNicknameReq":
                    case "C2S_ConfirmNicknameReq":
                        bool confirm=req.Type=="C2S_ConfirmNicknameReq";
                        string nick=(req.Nickname??"").Trim();
                        bool ok=world.CanRename(s) && (confirm
                            ? await accounts.ConfirmNicknameAsync(s.Id,nick)
                            : await accounts.CanUseNicknameAsync(s.Id,nick));
                        if (ok && confirm) world.Rename(s,nick);
                        s.Send(new Notice {Type=confirm?"S2C_ConfirmNicknameRes":"S2C_CheckNicknameRes",
                            Result=ok,Code=ok?"OK":"NicknameUnavailable",Nickname=nick});
                        break;
                    case "C2S_MatchMakingReq": world.Match(s); break;
                    case "C2S_DropInReq": world.DropIn(s,(req.PlayerName??"").Trim()); break;
                    case "C2S_CancelMatchReq": world.CancelMatch(s); break;
                    case "C2S_TotalHistoryReq": s.Send(await matches.HistoryAsync(s.Id,req.Page)); break;
                    default: s.Send(new Notice {Type="S2C_Error",Code="UnknownRequest"}); break;
                }
            }
        }
        finally { world.Leave(s); s.Close(); await writer; }
    }

    static string Arg(string[] args,string name,string fallback)
    {
        int i=Array.IndexOf(args,name);
        return i>=0 && i+1<args.Length ? args[i+1] : fallback;
    }

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding=Encoding.UTF8;
        using var cancel=new CancellationTokenSource();
        Console.CancelKeyPress+=(_,e)=>{e.Cancel=true; cancel.Cancel();};
        try
        {
            string dir=AppContext.BaseDirectory;
            var rules=Rules.Load(Arg(args,"--rules",Path.Combine(dir,"rules.json")));
            int loginPort=int.Parse(Arg(args,"--login-port","7776"));
            int gamePort=int.Parse(Arg(args,"--game-port","7777"));
            int udpPort=int.Parse(Arg(args,"--udp-port","7778"));
            var address=IPAddress.Parse(Arg(args,"--listen","127.0.0.1"));
            using var db=await Db.ConnectAsync(dir);
            var matches=new MatchRepository(db);
            var saves=new SaveQueue(Path.Combine(dir,"pending-matches"),matches,new MatchLogRepository(db));
            using var udp=new UdpServer(address,udpPort);
            var world=new GameLoop(rules,udp,saves);
            saves.Saved+=world.InformSaved;
            var server=new GameServer(new PlayerRepository(db),matches,world,gamePort,udpPort);
            var tasks=new[]{ListenLoginLocal(),ListenGamesLocal(),udp.RunAsync(world,cancel.Token),world.RunAsync(cancel.Token),saves.RunAsync(cancel.Token)};
            Console.WriteLine($"[ready] FISH ARENA | {address} login TCP {loginPort}, game TCP {gamePort}, move UDP {udpPort} | MySQL / Redis / MongoDB");
            await await Task.WhenAny(tasks);
            cancel.Cancel();
            await Task.WhenAll(tasks);
            return 0;

            Task ListenLoginLocal() => AcceptAsync(new TcpListener(address,loginPort),server.LoginServiceAsync,cancel.Token);
            Task ListenGamesLocal() => AcceptAsync(new TcpListener(address,gamePort),server.GameServiceAsync,cancel.Token);
        }
        catch (OperationCanceledException) { return 0; }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[시작/실행 오류] {ex.Message}\nREADME의 로컬 DB 실행, dbsettings.json, 포트 설정을 확인하세요.");
            return 1;
        }
    }
}
