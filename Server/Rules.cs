using Newtonsoft.Json;

namespace BattleArenaServer;

public sealed class Rules
{
    public int MinPlayers { get; set; } = 2;
    public int MaxPlayers { get; set; } = 10;
    public double CountdownSeconds { get; set; } = 3;
    public double RoundSeconds { get; set; } = 180;
    public int WinScore { get; set; } = 300;
    public int InitialScore { get; set; } = 1;
    public double RespawnSeconds { get; set; } = 5;
    public double EngulfFraction { get; set; } = .30;
    public string TieBreak { get; set; } = "kills-items-join";
    public double WorldWidth { get; set; } = 32;
    public double WorldHeight { get; set; } = 18;
    public double Speed { get; set; } = 6;
    public double BaseRadius { get; set; } = .48;
    public double GrowthFactor { get; set; } = .065;
    public double MaxRadius { get; set; } = 1.65;
    public int InitialFood { get; set; } = 22;
    public int MaxFood { get; set; } = 28;
    public double SpawnSeconds { get; set; } = .85;
    public int FoodPoints { get; set; } = 10;
    public double FoodRadius { get; set; } = .19;
    public int TickHz { get; set; } = 30;
    public int SnapshotHz { get; set; } = 12;

    public static Rules Load(string path)
    {
        var r = JsonConvert.DeserializeObject<Rules>(File.ReadAllText(path),
            new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error })
            ?? throw new InvalidDataException("rules.json is empty.");
        static void Range(string field, double value, double min, double max)
        {
            if (!double.IsFinite(value) || value < min || value > max)
                throw new InvalidDataException($"{field} must be in [{min}, {max}].");
        }
        Range(nameof(MinPlayers), r.MinPlayers, 2, 10);
        Range(nameof(MaxPlayers), r.MaxPlayers, r.MinPlayers, 10);
        Range(nameof(CountdownSeconds), r.CountdownSeconds, .1, 30);
        Range(nameof(RoundSeconds), r.RoundSeconds, 2, 1800);
        Range(nameof(WinScore), r.WinScore, 2, 100000);
        Range(nameof(InitialScore), r.InitialScore, 1, r.WinScore - 1);
        Range(nameof(RespawnSeconds), r.RespawnSeconds, .1, 60);
        Range(nameof(EngulfFraction), r.EngulfFraction, .01, 1);
        if (r.TieBreak is not ("kills-items-join" or "join"))
            throw new InvalidDataException("TieBreak must be kills-items-join or join.");
        Range(nameof(WorldWidth), r.WorldWidth, 8, 100);
        Range(nameof(WorldHeight), r.WorldHeight, 6, 100);
        Range(nameof(Speed), r.Speed, .1, 20);
        Range(nameof(BaseRadius), r.BaseRadius, .1, 1);
        Range(nameof(GrowthFactor), r.GrowthFactor, 0, 1);
        Range(nameof(MaxRadius), r.MaxRadius, r.BaseRadius, Math.Min(r.WorldWidth, r.WorldHeight) / 4);
        Range(nameof(MaxFood), r.MaxFood, 1, 80);
        Range(nameof(InitialFood), r.InitialFood, 0, r.MaxFood);
        Range(nameof(SpawnSeconds), r.SpawnSeconds, .1, 60);
        Range(nameof(FoodPoints), r.FoodPoints, 1, r.WinScore);
        Range(nameof(FoodRadius), r.FoodRadius, .05, .75);
        Range(nameof(TickHz), r.TickHz, 10, 60);
        Range(nameof(SnapshotHz), r.SnapshotHz, 1, r.TickHz);
        return r;
    }

    public double Radius(int score) => Math.Min(MaxRadius, BaseRadius + GrowthFactor * Math.Sqrt(Math.Max(0, score - InitialScore)));
}
