using System.Diagnostics;
using BattleArena;

namespace BattleArenaServer;

public static class Clock
{
    static readonly long epoch = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    static readonly Stopwatch elapsed = Stopwatch.StartNew();
    public static long Now => epoch + elapsed.ElapsedMilliseconds;
}

public sealed class Fish(ClientSession session,int join,int initialScore)
{
    public Account Account = session.Account;
    public readonly int Join = join;
    public ClientSession? Session = session;
    public double X, Y;
    public int Dx, Dy, Facing = 1;
    public long LastInput, RespawnAt;
    public int Score = initialScore, Peak = initialScore, Kills, Deaths, Items;
    public bool Alive => Session != null && RespawnAt == 0;
    public FishView View(Rules r) => new() { Id=Account.Id, Nickname=Account.Nickname, JoinOrder=Join, Score=Score, Peak=Peak, Kills=Kills,
        Deaths=Deaths, Items=Items, Alive=Alive, Online=Session!=null, X=(float)X, Y=(float)Y, Radius=(float)r.Radius(Score), RespawnAt=RespawnAt };
    public void Gain(int points) { Score+=points; Peak=Math.Max(Peak,Score); }
}

public sealed class Room(long now, Rules rules)
{
    public readonly string Uid = Guid.NewGuid().ToString("N");
    public readonly List<Fish> Fish = new();
    public readonly List<FoodView> Food = new();
    public readonly List<GameEvent> Events = new();
    public bool Playing;
    public DateTime Started;
    public long Deadline = now + (long)(rules.CountdownSeconds*1000);
    public long NextFood, NextSnapshot, Tick;
    public int FoodSerial, NextJoin;
    public int Online => Fish.Count(p=>p.Session!=null);

    public void Send(Notice notice)
    {
        foreach (var fish in Fish) fish.Session?.Send(notice);
    }
    public void Log(string what,Fish? fish=null,string detail="")
        => Events.Add(new GameEvent(fish?.Account.Login ?? "server",DateTime.UtcNow,fish?.X??0,fish?.Y??0,what,detail));

    public IEnumerable<Fish> Standings(string tieBreak)
    {
        var order=Fish.OrderByDescending(f=>f.Session!=null).ThenByDescending(f=>f.Score);
        if (tieBreak=="kills-items-join") order=order.ThenByDescending(f=>f.Kills).ThenByDescending(f=>f.Items);
        return order.ThenBy(f=>f.Join);
    }
}

public static class Collision
{
    public static double CoveredFraction(double small,double large,double distance)
    {
        if (distance >= small+large) return 0;
        if (distance <= Math.Abs(large-small)) return Math.Min(1,large*large/(small*small));
        double d2=distance*distance, a2=small*small, b2=large*large;
        double a=Math.Acos(Math.Clamp((d2+a2-b2)/(2*distance*small),-1,1));
        double b=Math.Acos(Math.Clamp((d2+b2-a2)/(2*distance*large),-1,1));
        double lens=a2*a+b2*b-.5*Math.Sqrt(Math.Max(0,(-distance+small+large)*(distance+small-large)*(distance-small+large)*(distance+small+large)));
        return Math.Clamp(lens/(Math.PI*a2),0,1);
    }
}
