using System;

namespace BattleArena
{
    [Serializable] public class Request
    {
        public string Type = "", ID = "", Password = "", Nickname = "", PlayerName = "", Ticket = "";
        public int ItemId, Page;
    }

    [Serializable] public class FishView
    {
        public int Id, Score, Kills, Deaths, Items, Peak, JoinOrder;
        public string Nickname = "";
        public float X, Y, Radius;
        public bool Alive, Online;
        public long RespawnAt;
    }

    [Serializable] public class FoodView { public int Id; public float X, Y; }

    [Serializable] public class HistoryRow
    {
        public int Gid, Rank, Score, Kills, Deaths, Items, Peak;
        public string Nickname = "", Winner = "", EndUtc = "", Reason = "";
    }

    [Serializable] public class Notice
    {
        public string Type = "", Code = "", Ticket = "", Token = "", Room = "", Nickname = "", Phase = "", Winner = "", Reason = "", TieBreak = "";
        public int Id, OtherId, ItemId, Score, GamePort, UdpPort, WinScore, MaxPlayers, Count, Page;
        public bool Result, More;
        public long Deadline, ServerTime;
        public float X, Y, Radius, Width, Height, FoodRadius;
        public FishView[] Players = Array.Empty<FishView>();
        public FoodView[] Food = Array.Empty<FoodView>();
        public HistoryRow[] Rows = Array.Empty<HistoryRow>();
    }
}
