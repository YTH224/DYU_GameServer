using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Numerics;

namespace BattleArena
{
    public sealed partial class GameManager
    {
        readonly IArenaView view;
        readonly Stopwatch elapsed=Stopwatch.StartNew();
        float lastFrame;
        float Now => (float)elapsed.Elapsed.TotalSeconds;
        public GameManager(IArenaView view) { this.view=view; }
        enum ScreenState { Login, Nickname, Lobby, Queue, Sea, Results }
        ScreenState screen=ScreenState.Login;
        NetworkClient net;
        UdpNetworkClient udp;
        string host,connectedHost="",login="",password="",nick="",confirmedNick="",checkedNick="",target="";
        string status="",room="",phase="",flash="",winner="",endReason="";
        int loginPort,id,capacity,goal,queued,page;
        bool busy,register,historyOpen,more,saved;
        const float AuthReplyTimeoutSeconds = 8;
        float authReplyDeadline;
        float nextInput,flashUntil,worldW=32,worldH=18;
        string tieBreak = "kills-items-join";
        float foodRadius = .19f;
        long deadline,clockOffset,lastTick=-1;
        readonly Dictionary<int,FishView> fish=new Dictionary<int,FishView>();
        readonly Dictionary<int,Vector2> smooth=new Dictionary<int,Vector2>();
        readonly Dictionary<int,int> facing=new Dictionary<int,int>();
        readonly Dictionary<int,FoodView> food=new Dictionary<int,FoodView>();
        readonly Dictionary<int,float> ripples=new Dictionary<int,float>();
        HistoryRow[] history=Array.Empty<HistoryRow>(),places=Array.Empty<HistoryRow>();
        HistoryRow ownResult;

        long ServerNow => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+clockOffset;
        FishView Me => fish.TryGetValue(id,out var me) ? me : null;

        public async void StartGameClient()
        {
            host=GameConfig.Argument("--host","127.0.0.1");
            if (!int.TryParse(GameConfig.Argument("--login-port","7776"),out loginPort)) loginPort=7776;
            InitPilot();
            busy=true;
            try { await ConnectLogin(); status="로그인 서버에 연결했습니다."; }
            catch (Exception) { status="서버를 실행한 후 로그인하세요."; }
            finally { busy=false; }
        }

        async Task ConnectLogin()
        {
            if (net!=null && net.IsConnected && connectedHost==host.Trim()) return;
            net?.Disconnect();
            net=new NetworkClient();
            connectedHost=host.Trim();
            await net.ConnectAsync(connectedHost,loginPort);
        }

        async void Authenticate(bool create)
        {
            if (busy) return;
            busy=true; status="계정 확인 중…";
            try
            {
                await ConnectLogin();
                SendAuthRequest(new Request {Type=create?"C2S_ResisterReq":"C2S_LoginReq",ID=login.Trim(),Password=password});
            }
            catch (Exception) { ResetLogin("로그인 서버에 연결할 수 없습니다. 주소와 포트를 확인하세요."); }
        }

        async void EnterGame(Notice n)
        {
            busy=true;
            net?.Disconnect();
            net=new NetworkClient();
            try
            {
                await net.ConnectAsync(connectedHost,n.GamePort);
                SendAuthRequest(new Request {Type="C2S_EnterGameReq",Ticket=n.Ticket});
            }
            catch (Exception) { ResetLogin("게임 서버 연결에 실패했습니다."); }
        }

        void SendAuthRequest(Request request)
        {
            authReplyDeadline = Now + AuthReplyTimeoutSeconds;
            Send(request);
        }

        async void Send(Request request)
        {
            var connection = net;
            try
            {
                if (connection == null) throw new InvalidOperationException();
                await connection.SendAsync(request);
            }
            catch (Exception)
            {
                if (net == connection) ResetLogin("연결이 종료되었습니다. 다시 로그인하세요.");
            }
        }

        void ResetLogin(string message)
        {
            net?.Disconnect(); net=null; udp?.Stop(); udp=null; busy=false; screen=ScreenState.Login;
            room=""; historyOpen=false; status=message; authReplyDeadline=0;
            confirmedNick=nick=checkedNick="";
            history=places=Array.Empty<HistoryRow>();
            ownResult=null; saved=false; page=0; more=false;
            fish.Clear(); smooth.Clear(); facing.Clear(); food.Clear(); ripples.Clear();
        }

        public void TickGame()
        {
            while (net!=null && net.TryGetMessage(out var json))
            {
                var n=WireCodec.Decode<Notice>(json);
                if (n!=null) Handle(n);
            }
            bool waitingForAuth = authReplyDeadline > 0;
            if (net != null && net.IsClosedAndDrained && (waitingForAuth || (!busy && screen != ScreenState.Login)))
                ResetLogin("서버 연결이 종료되었습니다. 다시 로그인하세요.");
            else if (waitingForAuth && Now >= authReplyDeadline)
                ResetLogin("서버 응답 시간이 초과되었습니다. 다시 로그인하세요.");
            ReadUdp();
            PilotUpdate();
            if (udp!=null && Now>=nextInput)
            {
                nextInput=Now+1f/20f;
                MoveInput dir=new MoveInput(0,0);
                if (screen==ScreenState.Sea && phase=="Running" && Me!=null && Me.Alive)
                {
                    if (pilot!="") dir=PilotDirection();
                    else dir=view.Keys();
                }
                udp.SendDirection(dir.X,dir.Y);
            }
            float now=Now;
            float blend=1-(float)Math.Exp(-17*(now-lastFrame)); lastFrame=now;
            foreach (var pair in fish)
            {
                var pos=new Vector2(pair.Value.X,pair.Value.Y);
                smooth[pair.Key]=smooth.TryGetValue(pair.Key,out var last)?Vector2.Lerp(last,pos,blend):pos;
            }
        }

        void Handle(Notice n)
        {
            if (n.ServerTime!=0) clockOffset=n.ServerTime-DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (!string.IsNullOrEmpty(n.Room) && n.Room!=room && n.Type!="S2C_MatchNoti" && n.Type!="S2C_HistoryNoti") return;
            switch (n.Type)
            {
                case "S2C_ResisterRes":
                    authReplyDeadline=0;
                    if (!n.Result) { busy=false; status=Message(n.Code); break; }
                    register=false;
                    SendAuthRequest(new Request {Type="C2S_LoginReq",ID=login.Trim(),Password=password});
                    break;
                case "S2C_LoginRes":
                    authReplyDeadline=0;
                    if (n.Result) EnterGame(n); else { busy=false; status=Message(n.Code); }
                    break;
                case "S2C_EnterGameRes":
                    authReplyDeadline=0;
                    busy=false;
                    if (!n.Result) { ResetLogin(Message(n.Code)); break; }
                    password=""; id=n.Id; confirmedNick=nick=n.Nickname??""; checkedNick="";
                    udp=new UdpNetworkClient(); udp.Start(connectedHost,n.UdpPort,id,n.Token);
                    screen=nick==""?ScreenState.Nickname:ScreenState.Lobby; status="";
                    break;
                case "S2C_CheckNicknameRes":
                    checkedNick=n.Result?n.Nickname:""; status=n.Result?"사용할 수 있는 닉네임입니다.":Message(n.Code); break;
                case "S2C_ConfirmNicknameRes":
                    if (n.Result) { confirmedNick=nick=n.Nickname; screen=ScreenState.Lobby; status=""; }
                    else status=Message(n.Code);
                    break;
                case "S2C_MatchMakingRes":
                    if (n.Result) { screen=ScreenState.Queue; status=""; } else status=Message(n.Code);
                    break;
                case "S2C_CancelMatchRes":
                    if (n.Result) { screen=ScreenState.Lobby; status=""; }
                    break;
                case "S2C_QueueNoti": room=""; screen=ScreenState.Queue; queued=n.Count; capacity=n.MaxPlayers; break;
                case "S2C_DropInRes": status=n.Result?"입장 중…":Message(n.Code); break;
                case "S2C_MatchNoti":
                    room=n.Room; lastTick=-1; fish.Clear(); food.Clear(); facing.Clear(); smooth.Clear(); ripples.Clear();
                    ownResult=null; saved=false; places=Array.Empty<HistoryRow>(); historyOpen=false; flash=""; screen=ScreenState.Sea; break;
                case "S2C_RoomStateNoti":
                    screen=ScreenState.Sea; phase=n.Phase; deadline=n.Deadline; capacity=n.MaxPlayers; goal=n.WinScore;
                    worldW=n.Width; worldH=n.Height;
                    tieBreak = n.TieBreak == "join" ? "join" : "kills-items-join";
                    if (n.FoodRadius > 0) foodRadius = n.FoodRadius;
                    fish.Clear(); foreach (var player in n.Players) fish[player.Id]=player;
                    food.Clear(); foreach (var item in n.Food) food[item.Id]=item;
                    break;
                case "S2C_GameStartNoti": phase="Running"; deadline=n.Deadline; Notify("경기 시작"); break;
                case "S2C_SetItemNoti": food[n.ItemId]=new FoodView {Id=n.ItemId,X=n.X,Y=n.Y}; break;
                case "S2C_GetItemNoti":
                    food.Remove(n.ItemId); ripples.Remove(n.ItemId);
                    if (id==n.Id) Notify("먹이 획득"); break;
                case "S2C_ScoreUpdateNoti":
                    if (n.Players.Length>0) fish[n.Id]=n.Players[0]; break;
                case "S2C_KillPlayerNoti":
                    if (n.Id==id) Notify(NameOf(n.OtherId)+" 흡수");
                    else if (n.OtherId==id) Notify(NameOf(n.Id)+"에게 흡수됨");
                    break;
                case "S2C_RespawnPlayerNoti":
                    if (n.Players.Length>0) { fish[n.Id]=n.Players[0]; smooth[n.Id]=new Vector2(n.Players[0].X,n.Players[0].Y); }
                    if (n.Id==id) Notify("다시 헤엄치세요"); break;
                case "S2C_GameEndNoti":
                    screen=ScreenState.Results; historyOpen=false; winner=n.Winner; endReason=n.Reason; places=n.Rows; break;
                case "S2C_HistoryNoti":
                    if (n.Room==room && n.Rows.Length>0) { ownResult=n.Rows[0]; saved=true; }
                    QueryHistory(0); break;
                case "S2C_TotalHistoryRes": history=n.Rows??Array.Empty<HistoryRow>(); more=n.More; page=n.Page; break;
                case "S2C_Error": status=Message(n.Code); break;
            }
            PilotEvent(n);
        }

        void ReadUdp()
        {
            if (udp==null) return;
            while (udp.TryHint(out var hint))
            {
                var h=hint.Split('|');
                if (h.Length==3 && h[1]==room && int.TryParse(h[2].Split(',')[0],out int itemId))
                    ripples[itemId]=Now+1;
            }
            string msg=udp.Latest();
            if (msg==null || screen!=ScreenState.Sea) return;
            string[] parts=msg.Split('|');
            if (parts.Length<3 || parts[1]!=room || !long.TryParse(parts[2],out long tick) || tick<=lastTick) return;
            lastTick=tick; pilotSnapshots++;
            for(int i=3;i<parts.Length;i++)
            {
                var p=parts[i].Split(',');
                if (p.Length!=5 || !int.TryParse(p[0],out int playerId) || !fish.TryGetValue(playerId,out var f)) continue;
                if (float.TryParse(p[1],NumberStyles.Float,CultureInfo.InvariantCulture,out float x) &&
                    float.TryParse(p[2],NumberStyles.Float,CultureInfo.InvariantCulture,out float y))
                {
                    if (pilot!="" && (Math.Abs(f.X-x)>.01f || Math.Abs(f.Y-y)>.01f)) pilotMoved.Add(playerId);
                    f.X=x; f.Y=y; facing[playerId]=p[3]=="-1"?-1:1;
                }
            }
        }

        string NameOf(int player) => fish.TryGetValue(player,out var f) ? f.Nickname : "물고기";
        void Notify(string text) { flash=text; flashUntil=Now+1.65f; }
        void QueryHistory(int p) => Send(new Request {Type="C2S_TotalHistoryReq",Page=p});
        public void CloseGame() { net?.Disconnect(); udp?.Stop(); }
        static string Message(string code)
        {
            switch (code)
            {
                case "BadLogin": return "아이디 또는 비밀번호를 확인하세요.";
                case "IdTaken": return "이미 등록된 아이디입니다.";
                case "InvalidCredentialsFormat": return "아이디는 영문·숫자·밑줄 3~24자, 비밀번호는 8~96자입니다.";
                case "AlreadyOnline": return "이 계정이 이미 접속 중입니다.";
                case "NicknameUnavailable": return "다른 닉네임을 입력하세요. 한글·영문·숫자·밑줄·하이픈 2~12자입니다.";
                case "Offline": return "해당 닉네임의 플레이어가 오프라인입니다.";
                case "NotPlaying": return "대상 플레이어가 아직 경기 중이 아닙니다.";
                case "RoomFull": return "해당 방의 정원이 찼습니다.";
                case "InvalidTicket": return "로그인 시간이 만료되었습니다. 다시 로그인하세요.";
                default: return "요청을 처리할 수 없습니다 ("+code+").";
            }
        }
    }
}
