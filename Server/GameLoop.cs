using System.Globalization;
using System.Net;
using System.Text;
using BattleArena;

namespace BattleArenaServer;

public sealed class GameLoop(Rules rules, UdpServer udp, SaveQueue saves)
{
    readonly object gate = new();
    readonly Dictionary<int,ClientSession> online = new();
    readonly List<ClientSession> waiting = new();
    readonly List<Room> rooms = new();

    public bool Enter(ClientSession s,Account account)
    {
        lock(gate)
        {
            if (online.ContainsKey(account.Id)) return false;
            s.Account=account;
            online.Add(s.Id,s);
            return true;
        }
    }

    public bool CanRename(ClientSession s) { lock(gate) return s.Room==null && !s.Queued; }
    public void Rename(ClientSession s,string nick) { lock(gate) s.Account=s.Account with { Nickname=nick }; }
    public void InformSaved(MatchRecord match,int gid)
    {
        lock(gate)
            foreach (var p in match.Results)
                if (online.TryGetValue(p.Id,out var s))
                {
                    p.Row.Gid=gid;
                    s.Send(new Notice {Type="S2C_HistoryNoti",Room=match.Uid,Result=true,Rows=new[]{p.Row}});
                }
    }

    public void Match(ClientSession s)
    {
        lock(gate)
        {
            if (s.Room!=null || s.Account.Nickname=="") { Reply(s,"S2C_MatchMakingRes","NotInLobby"); return; }
            if (!s.Queued)
            {
                s.Queued=true;
                waiting.Add(s);
            }
            Reply(s,"S2C_MatchMakingRes","OK");
            FillRooms();
        }
    }

    void FillRooms()
    {
        while (waiting.Count>0)
        {
            var room=rooms.FirstOrDefault(r=>r.Online<rules.MaxPlayers);
            if (room==null)
            {
                if (waiting.Count<rules.MinPlayers) break;
                room=new Room(Clock.Now,rules);
                rooms.Add(room);
            }
            Join(room,waiting[0]);
        }
        foreach (var s in waiting) s.Send(new Notice {Type="S2C_QueueNoti",Count=waiting.Count,MaxPlayers=rules.MinPlayers});
    }

    public void CancelMatch(ClientSession s)
    {
        lock(gate)
        {
            if (waiting.Remove(s)) s.Queued=false;
            Reply(s,"S2C_CancelMatchRes",s.Room==null?"OK":"AlreadyInRoom");
            FillRooms();
        }
    }

    public void DropIn(ClientSession s,string target)
    {
        lock(gate)
        {
            var peer=online.Values.FirstOrDefault(x=>x.Account.Nickname.Equals(target,StringComparison.OrdinalIgnoreCase));
            string code=s.Room!=null || s.Account.Nickname=="" ? "NotInLobby" :
                peer==null ? "Offline" : peer.Room?.Playing!=true ? "NotPlaying" :
                peer.Room.Online>=rules.MaxPlayers ? "RoomFull" : "OK";
            Reply(s,"S2C_DropInRes",code);
            if (code=="OK") Join(peer!.Room!,s);
        }
    }

    void Join(Room room,ClientSession s)
    {
        waiting.Remove(s);
        s.Queued=false;
        s.Room=room;
        var fish=room.Fish.FirstOrDefault(f=>f.Account.Id==s.Id);
        if (fish==null) { fish=new Fish(s,room.NextJoin++,rules.InitialScore); room.Fish.Add(fish); }
        fish.Account=s.Account;
        fish.Session=s;
        fish.Dx=fish.Dy=0;
        if (fish.RespawnAt<=Clock.Now) fish.RespawnAt=0;
        Place(room,fish);
        room.Log("join",fish);
        s.Send(new Notice {Type="S2C_MatchNoti",Room=room.Uid,Result=true});
        room.Send(Snapshot(room));
    }

    static void Reply(ClientSession s,string type,string code)
        => s.Send(new Notice { Type=type, Code=code, Result=code=="OK" });

    Notice Snapshot(Room room) => new() {
        Type="S2C_RoomStateNoti",Room=room.Uid,Phase=room.Playing?"Running":"Countdown",Deadline=room.Deadline,
        Width=(float)rules.WorldWidth,Height=(float)rules.WorldHeight,WinScore=rules.WinScore,MaxPlayers=rules.MaxPlayers,
        TieBreak=rules.TieBreak,FoodRadius=(float)rules.FoodRadius,
        Players=room.Fish.Where(f=>f.Session!=null).Select(f=>f.View(rules)).ToArray(),Food=room.Food.ToArray()
    };

    public void Leave(ClientSession s)
    {
        lock(gate)
        {
            if (s.Account==null || !online.TryGetValue(s.Id,out var owner) || owner!=s) return;
            online.Remove(s.Id);
            waiting.Remove(s);
            var room=s.Room;
            if (room==null) { FillRooms(); return; }
            var fish=room.Fish.First(f=>f.Session==s);
            fish.Session=null;
            s.Room=null;
            room.Log("disconnect",fish);
            if (!room.Playing) room.Fish.Remove(fish);
            if (!room.Playing && room.Online<rules.MinPlayers)
            {
                rooms.Remove(room);
                foreach (var other in room.Fish.Where(f=>f.Session!=null))
                {
                    var peer=other.Session!;
                    peer.Room=null; peer.Queued=true; waiting.Add(peer);
                }
            }
            else if (room.Playing && room.Online==0) EndRound(room,"Empty");
            else room.Send(Snapshot(room));
            FillRooms();
        }
    }

    public void Input(int id,int seq,int dx,int dy,string token,IPEndPoint from)
    {
        lock(gate)
        {
            if (!online.TryGetValue(id,out var s) || s.Token!=token || seq<=s.Sequence) return;
            if (s.Endpoint!=null && !s.Endpoint.Equals(from)) return;
            s.Endpoint=from; s.Sequence=seq;
            if (s.Room?.Playing!=true) return;
            var fish=s.Room.Fish.First(f=>f.Session==s);
            if (!fish.Alive) return;
            fish.Dx=dx; fish.Dy=dy; fish.LastInput=Clock.Now;
        }
    }

    public async Task RunAsync(CancellationToken stop)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(1d/rules.TickHz));
        long previous=Clock.Now;
        while (await timer.WaitForNextTickAsync(stop))
        {
            long now=Clock.Now;
            double dt=Math.Min(.15,(now-previous)/1000d);
            previous=now;
            lock(gate)
                foreach (var room in rooms.ToArray()) Step(room,now,dt);
        }
    }

    void Step(Room room,long now,double dt)
    {
        if (!room.Playing)
        {
            if (now<room.Deadline) return;
            room.Playing=true; room.Started=DateTime.UtcNow;
            room.Deadline=now+(long)(rules.RoundSeconds*1000); room.NextFood=now+(long)(rules.SpawnSeconds*1000);
            for (int i=0;i<rules.InitialFood;i++) SpawnItem(room,false);
            room.Log("start");
            room.Send(new Notice {Type="S2C_GameStartNoti",Room=room.Uid,Deadline=room.Deadline});
            room.Send(Snapshot(room));
            Console.WriteLine($"[start] {room.Uid} players={room.Online}");
        }
        if (now>=room.Deadline) { EndRound(room,"Time"); return; }
        foreach (var f in room.Fish.Where(f=>f.Session!=null))
        {
            if (!f.Alive)
            {
                if (now<f.RespawnAt) continue;
                f.RespawnAt=0; f.Dx=f.Dy=0; Place(room,f);
                room.Log("respawn",f);
                room.Send(new Notice {Type="S2C_RespawnPlayerNoti",Room=room.Uid,Id=f.Account.Id,Players=new[]{f.View(rules)}});
            }
            if (now-f.LastInput>350) f.Dx=f.Dy=0;
            double step=dt*rules.Speed*(f.Dx!=0 && f.Dy!=0 ? Math.Sqrt(.5) : 1);
            double radius=rules.Radius(f.Score);
            f.X=Math.Clamp(f.X+f.Dx*step,radius,rules.WorldWidth-radius);
            f.Y=Math.Clamp(f.Y+f.Dy*step,radius,rules.WorldHeight-radius);
            if (f.Dx!=0) f.Facing=f.Dx;
        }
        if (now>=room.NextFood)
        {
            if (room.Food.Count<rules.MaxFood) SpawnItem(room,true);
            room.NextFood=now+(long)(rules.SpawnSeconds*1000);
        }
        if (Pickups(room) || Combat(room,now)) { EndRound(room,"Score"); return; }
        if (now<room.NextSnapshot) return;
        room.NextSnapshot=now+1000/rules.SnapshotHz;
        room.Tick++;
        var state=new StringBuilder($"STATE|{room.Uid}|{room.Tick}");
        foreach (var f in room.Fish.Where(f=>f.Session!=null))
            state.Append(CultureInfo.InvariantCulture,$"|{f.Account.Id},{f.X:0.000},{f.Y:0.000},{f.Facing},{(f.Alive?1:0)}");
        byte[] bytes=Encoding.ASCII.GetBytes(state.ToString());
        foreach (var f in room.Fish) udp.Send(bytes,f.Session);
    }

    void Place(Room room,Fish fish)
    {
        double best=-1;
        double radius=rules.Radius(fish.Score);
        for (int n=0;n<16;n++)
        {
            double x=radius+Random.Shared.NextDouble()*(rules.WorldWidth-2*radius);
            double y=radius+Random.Shared.NextDouble()*(rules.WorldHeight-2*radius);
            double clearance=room.Fish.Where(f=>f!=fish && f.Alive)
                .Select(f=>Math.Sqrt(Distance2(x,y,f.X,f.Y))-rules.Radius(f.Score)).DefaultIfEmpty(1000).Min();
            if (clearance<=best) continue;
            best=clearance; fish.X=x; fish.Y=y;
        }
    }

    static double Distance2(double x,double y,double bx,double by) => (x-bx)*(x-bx)+(y-by)*(y-by);

    void SpawnItem(Room room,bool announce)
    {
        float x=(float)(.5+Random.Shared.NextDouble()*(rules.WorldWidth-1));
        float y=(float)(.5+Random.Shared.NextDouble()*(rules.WorldHeight-1));
        var item=new FoodView {Id=++room.FoodSerial,X=x,Y=y};
        room.Food.Add(item);
        if (!announce) return;
        room.Send(new Notice {Type="S2C_SetItemNoti",Room=room.Uid,ItemId=item.Id,X=x,Y=y});
        byte[] hint=Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture,$"SETITEM|{room.Uid}|{item.Id},{x:0.000},{y:0.000}"));
        foreach (var f in room.Fish) udp.Send(hint,f.Session);
    }

    bool Pickups(Room room)
    {
        foreach (var food in room.Food.ToArray())
        {
            Fish? winner=null;
            double nearest=double.MaxValue;
            foreach (var f in room.Fish.Where(f=>f.Alive))
            {
                double d=Distance2(f.X,f.Y,food.X,food.Y);
                double reach=rules.Radius(f.Score)+rules.FoodRadius;
                if (d>reach*reach || d>=nearest) continue;
                winner=f; nearest=d;
            }
            if (winner==null) continue;
            room.Food.Remove(food);
            winner.Items++; winner.Gain(rules.FoodPoints);
            room.Log("pickup",winner,food.Id.ToString());
            room.Send(new Notice {Type="S2C_GetItemNoti",Room=room.Uid,ItemId=food.Id,Id=winner.Account.Id,X=food.X,Y=food.Y});
            Changed(room,winner);
            if (winner.Score>=rules.WinScore) return true;
        }
        return false;
    }

    bool Combat(Room room,long now)
    {
        for (int i=0;i<room.Fish.Count;i++)
            for (int j=i+1;j<room.Fish.Count;j++)
            {
                var a=room.Fish[i]; var b=room.Fish[j];
                if (!a.Alive || !b.Alive || a.Score==b.Score) continue;
                var high=a.Score>b.Score?a:b;
                var low=high==a?b:a;
                double distance=Math.Sqrt(Distance2(a.X,a.Y,b.X,b.Y));
                if (Collision.CoveredFraction(rules.Radius(low.Score),rules.Radius(high.Score),distance)<rules.EngulfFraction) continue;
                high.Kills++; high.Gain(low.Score);
                low.Deaths++; low.Score=rules.InitialScore; low.Dx=low.Dy=0; low.RespawnAt=now+(long)(rules.RespawnSeconds*1000);
                room.Log("kill",high,low.Account.Login);
                room.Log("death",low,high.Account.Login);
                room.Send(new Notice {Type="S2C_KillPlayerNoti",Room=room.Uid,Id=high.Account.Id,OtherId=low.Account.Id,Deadline=low.RespawnAt});
                Changed(room,high); Changed(room,low);
                if (high.Score>=rules.WinScore) return true;
            }
        return false;
    }

    void Changed(Room room,Fish f)
    {
        room.Send(new Notice {Type="S2C_ScoreUpdateNoti",Room=room.Uid,Id=f.Account.Id,Score=f.Score,Radius=(float)rules.Radius(f.Score),Players=new[]{f.View(rules)}});
    }

    void EndRound(Room room,string reason)
    {
        var standings=room.Standings(rules.TieBreak).ToArray();
        string winner=standings[0].Account.Nickname;
        var end=DateTime.UtcNow;
        var places=standings.Select((f,i)=>new Placing(f.Account.Id,f.Account.Login,new HistoryRow {
            Rank=i+1,Nickname=f.Account.Nickname,Score=f.Score,Kills=f.Kills,Deaths=f.Deaths,Items=f.Items,Peak=f.Peak,
            Winner=winner,Reason=reason,EndUtc=end.ToString("O")
        })).ToArray();
        room.Log("end",standings[0],reason);
        saves.Enqueue(new MatchRecord(room.Uid,room.Started,end,winner,reason,places,room.Events.ToArray()));
        room.Send(new Notice {Type="S2C_GameEndNoti",Room=room.Uid,Winner=winner,Score=places[0].Row.Score,Reason=reason,Rows=places.Take(5).Select(p=>p.Row).ToArray()});
        foreach (var f in room.Fish) if (f.Session!=null) f.Session.Room=null;
        rooms.Remove(room);
        Console.WriteLine($"[end] {room.Uid} winner={winner} score={places[0].Row.Score} reason={reason}");
    }
}
