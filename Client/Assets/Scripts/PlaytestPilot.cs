using System;

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace BattleArena
{
    public sealed partial class GameManager
    {
        string pilot="",proofDir="",pilotName="";
        int pilotStage,pilotSnapshots,pilotPickups,pilotKills,pilotRespawns;
        float pilotBegin,pilotGame,pilotEnd;
        bool gotFirstHistory,gameCapture,resultCapture,proofWritten;
        readonly HashSet<int> pilotMoved=new HashSet<int>();
        readonly HashSet<int> seenFoodIds=new HashSet<int>();
        readonly Dictionary<int,long> lastDeathAt=new Dictionary<int,long>();
        long firstCountdownAt,matchStartedAt,observedCountdown,observedRound,observedRespawn;
        int duplicatePickups;

        [Serializable] class Proof
        {
            public string Role,Nickname,Room,Reason,Winner;
            public int Gid,Rank,Score,Peak,Kills,Deaths,Items,MovedPlayers,Snapshots,SeenPickups,SeenKills,SeenRespawns;
            public int DuplicatePickups;
            public long CountdownMs,RoundMs,RespawnMs;
            public bool InitialHistory,HistoryRoundTrip;
        }

        void InitPilot()
        {
            pilot=GameConfig.Argument("--pilot");
            if (pilot=="") return;
            proofDir=GameConfig.Argument("--proof");
            if (proofDir=="") { pilot=""; return; }
            Directory.CreateDirectory(proofDir);
            login=GameConfig.Argument("--test-id");
            password=Guid.NewGuid().ToString("N");
            pilotName=GameConfig.Argument("--test-name");
            pilotBegin=Now;
        }

        void PilotUpdate()
        {
            if (pilot=="" || proofWritten) return;
            if (Now-pilotBegin>310)
            {
                view.Log("[playtest] timeout screen="+screen+" status="+status);
                view.Quit(4); proofWritten=true; return;
            }
            if (screen==ScreenState.Login && !busy && pilotStage==0)
            { pilotStage=1; Authenticate(true); }
            else if (screen==ScreenState.Nickname && pilotStage==1)
            {
                pilotStage=2; nick=pilotName;
                Send(new Request{Type="C2S_CheckNicknameReq",Nickname=nick});
            }
            else if (screen==ScreenState.Nickname && checkedNick==pilotName && pilotStage==2)
            {
                pilotStage=3; Send(new Request{Type="C2S_ConfirmNicknameReq",Nickname=nick});
            }
            else if (screen==ScreenState.Lobby && gotFirstHistory && pilotStage<4)
            {
                pilotStage=4;
                string friend=GameConfig.Argument("--join-target");
                Send(friend==""?new Request{Type="C2S_MatchMakingReq"}:new Request{Type="C2S_DropInReq",PlayerName=friend});
            }
            if (screen==ScreenState.Sea && phase=="Running" && !gameCapture && Now-pilotGame>4)
            { gameCapture=true; view.Capture(Path.Combine(proofDir,pilot+"-game.png")); }
            if (screen!=ScreenState.Results || !saved || ownResult==null) return;
            if (!resultCapture) { resultCapture=true; view.Capture(Path.Combine(proofDir,pilot+"-result.png")); }
            if (Now-pilotEnd<2.5f || !history.Any(h=>h.Gid==ownResult.Gid)) return;
            var p=new Proof {Role=pilot,Nickname=confirmedNick,Room=room,Reason=endReason,Winner=winner,Gid=ownResult.Gid,
                Rank=ownResult.Rank,Score=ownResult.Score,Peak=ownResult.Peak,Kills=ownResult.Kills,Deaths=ownResult.Deaths,
                Items=ownResult.Items,MovedPlayers=pilotMoved.Count,Snapshots=pilotSnapshots,SeenPickups=pilotPickups,SeenKills=pilotKills,
                SeenRespawns=pilotRespawns,InitialHistory=gotFirstHistory,HistoryRoundTrip=true,
                DuplicatePickups=duplicatePickups,CountdownMs=observedCountdown,RoundMs=observedRound,RespawnMs=observedRespawn};
            File.WriteAllText(Path.Combine(proofDir,pilot+"-result.json"),WireCodec.Encode(p,true));
            proofWritten=true;
            view.Log("[playtest] completed "+pilot+" gid="+p.Gid+" room="+room);
            view.Quit(0);
        }

        void PilotEvent(Notice n)
        {
            if (pilot=="") return;
            if (n.Type=="S2C_TotalHistoryRes" && pilotStage<4) gotFirstHistory=true;
            if (n.Type=="S2C_RoomStateNoti" && n.Phase=="Countdown" && firstCountdownAt==0) firstCountdownAt=n.ServerTime;
            if (n.Type=="S2C_GameStartNoti")
            {
                pilotGame=Now; matchStartedAt=n.ServerTime;
                if (firstCountdownAt>0) observedCountdown=n.ServerTime-firstCountdownAt;
            }
            if (n.Type=="S2C_GameEndNoti") { pilotEnd=Now; observedRound=n.ServerTime-matchStartedAt; }
            if (n.Type=="S2C_GetItemNoti") { pilotPickups++; if (!seenFoodIds.Add(n.ItemId)) duplicatePickups++; }
            if (n.Type=="S2C_KillPlayerNoti") { pilotKills++; lastDeathAt[n.OtherId]=n.ServerTime; }
            if (n.Type=="S2C_RespawnPlayerNoti")
            {
                pilotRespawns++;
                if (lastDeathAt.TryGetValue(n.Id,out long deadAt)) observedRespawn=n.ServerTime-deadAt;
            }
        }

        MoveInput PilotDirection()
        {
            var me=Me;
            if (me==null) return new MoveInput(0,0);
            if (pilot.StartsWith("timer",StringComparison.Ordinal))
                return Now-pilotGame<2f ? new MoveInput(me.X<worldW/2?1:-1,me.Y<worldH/2?1:-1) : new MoveInput(0,0);
            var rival=fish.Values.FirstOrDefault(x=>x.Id!=id && x.Alive);
            Vector2 destination;
            if (pilot=="hunter" && rival!=null && me.Score>rival.Score && pilotKills==0)
                destination=new Vector2(rival.X,rival.Y);
            else if (pilot=="scout" && me.Items>=1)
            {
                if (me.Deaths>0 || rival==null || rival.Score<=me.Score) return new MoveInput(0,0);
                destination=new Vector2(rival.X,rival.Y);
            }
            else
            {
                var nearest=food.Values.OrderBy(f=>(f.X-me.X)*(f.X-me.X)+(f.Y-me.Y)*(f.Y-me.Y)).FirstOrDefault();
                if (nearest==null) return new MoveInput(0,0);
                destination=new Vector2(nearest.X,nearest.Y);
            }
            var d=destination-new Vector2(me.X,me.Y);
            return new MoveInput(Math.Abs(d.X)<.12f?0:(d.X>0?1:-1),Math.Abs(d.Y)<.12f?0:(d.Y>0?1:-1));
        }

    }
}
