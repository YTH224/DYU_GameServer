using System.Net;
using System.Net.Sockets;
using BattleArena;
using BattleArenaServer;
using MongoDB.Bson;
using MongoDB.Driver;
using MySqlConnector;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

if (args.Length<2)
{
    Console.Error.WriteLine("Checks <server settings directory> <playtest evidence directory> [...]");
    return 2;
}
using var db=await Db.ConnectAsync(Path.GetFullPath(args[0]));
await CheckRulesAsync(db);
foreach (string directory in args.Skip(1)) await CheckStoredMatchAsync(db,directory);
return 0;

static void Require(bool valid,string message)
{
    if (!valid) throw new InvalidDataException(message);
}

static async Task CheckStoredMatchAsync(Db db,string evidence)
{
    var results=Directory.GetFiles(evidence,"*-result.json").Select(p=>JObject.Parse(File.ReadAllText(p))).ToArray();
    Require(results.Length==2,"Expected two standalone client results");
    int totalItems = results.Sum(r => r.Value<int>("Items"));
    int totalKills = results.Sum(r => r.Value<int>("Kills"));
    Require(totalKills == results.Sum(r => r.Value<int>("Deaths")), "Kills and deaths across both players");
    foreach (var player in results)
    {
        Require(player.Value<int>("SeenPickups") == totalItems, "Client pickup events versus final totals");
        Require(player.Value<int>("SeenKills") == totalKills, "Client kill events versus final totals");
    }
    int gid=results[0].Value<int>("Gid");
    string room=(string)results[0]["Room"]!;
    var entries=await db.Ranking.SortedSetRangeByRankWithScoresAsync($"game_data:{gid}");
    Require(entries.Length==2,"Redis member count");
    var documents=await db.Logs.Find(new BsonDocument("gid",gid)).ToListAsync();
    Require(documents.All(d=>new[]{"_id","gid","who","when","where","what"}.All(d.Contains)),"MongoDB event fields");
    var events=documents.GroupBy(d=>d["what"].AsString).ToDictionary(g=>g.Key,g=>g.Count());
    Require(events.GetValueOrDefault("start")==1 && events.GetValueOrDefault("end")==1,"MongoDB lifecycle");
    await using var con=await db.OpenAsync();
    await using var cmd=new MySqlCommand("""
        SELECT m.round_uid,m.winner,m.reason,r.nickname,r.place_no,r.score,r.kills,r.deaths,r.items,r.peak_score,p.login_id
        FROM matches m JOIN match_results r ON r.match_id=m.id JOIN players p ON p.id=r.player_id
        WHERE m.id=@gid ORDER BY r.place_no
        """,con);
    cmd.Parameters.AddWithValue("@gid",gid);
    await using var rows=await cmd.ExecuteReaderAsync();
    int count=0;
    while (await rows.ReadAsync())
    {
        count++;
        var proof=results.Single(x=>x.Value<string>("Nickname")==rows.GetString(3));
        Require(proof.Value<int>("Gid")==gid && proof.Value<string>("Room")==room && rows.GetString(0)==room,"Match identity");
        Require(rows.GetString(1)==proof.Value<string>("Winner") && rows.GetString(2)==proof.Value<string>("Reason"),"Winner or reason");
        string[] fields={"Rank","Score","Kills","Deaths","Items","Peak"};
        for (int i=0;i<fields.Length;i++) Require(proof.Value<int>(fields[i])==rows.GetInt32(i+4),fields[i]);
        string login=rows.GetString(10);
        Require(entries.Single(e=>e.Element==login).Score==rows.GetInt32(5),"Redis score");
        foreach (var (eventName,field) in new[]{("pickup","Items"),("kill","Kills"),("death","Deaths")})
            Require(documents.Count(d=>d["what"]==eventName && d["who"]==login)==proof.Value<int>(field),eventName);
        Require(proof.Value<bool>("HistoryRoundTrip") && proof.Value<bool>("InitialHistory"),"History delivery");
        Require(proof.Value<int>("MovedPlayers")==2 && proof.Value<int>("DuplicatePickups")==0,"Movement or duplicate pickup");
    }
    Require(count==2,"MySQL player count");
    Console.WriteLine(JsonConvert.SerializeObject(new {gid,room,sqlPlayers=count,redisKey=$"game_data:{gid}",redisPlayers=entries.Length,
        mongoCollection="game_log.logs",mongoEvents=documents.Count,eventCounts=events,matchedBothClients=true}));
}

static async Task CheckRulesAsync(Db db)
{
    using var udp=new UdpServer(IPAddress.Loopback,0);
    string scratch=Path.Combine(Path.GetTempPath(),"fisharena-rules-"+Guid.NewGuid().ToString("N"));
    var saves=new SaveQueue(scratch,new MatchRepository(db),new MatchLogRepository(db));
    try
    {
        foreach (string scenario in new[]{"countdown","contested-food","equal-score","below-threshold","above-threshold","exact-threshold"})
        {
            var rules=new Rules{BaseRadius=1,MaxRadius=1,GrowthFactor=0,InitialFood=0};
            using var socketA=new Socket(SocketType.Stream,ProtocolType.Tcp);
            using var socketB=new Socket(SocketType.Stream,ProtocolType.Tcp);
            var a=new ClientSession(socketA); var b=new ClientSession(socketB);
            var world=new GameLoop(rules,udp,saves);
            world.Enter(a,new Account(1,"reef_one","One")); world.Enter(b,new Account(2,"reef_two","Two"));
            world.Match(a); world.Match(b);
            var room=a.Room!;
            Require(room==b.Room,"Minimum player matching");
            var first=room.Fish[0]; var second=room.Fish[1];
            room.Playing=scenario!="countdown";
            room.Deadline=Clock.Now+60000;
            room.NextFood=room.NextSnapshot=long.MaxValue;
            first.X=8; first.Y=second.Y=8;
            second.X=scenario switch {"contested-food"=>10.25,"below-threshold"=>9.2,"above-threshold"=>9.1,"exact-threshold"=>9.17,_=>8};
            if (scenario=="contested-food")
                room.Food.Add(new FoodView {Id=23,X=9.125f,Y=8});
            if (scenario.EndsWith("threshold")) { first.Score=first.Peak=11; }
            if (scenario=="exact-threshold")
                rules.EngulfFraction=Collision.CoveredFraction(1,1,Math.Abs(first.X-second.X));
            if (scenario=="countdown")
                world.Input(a.Id,1,1,0,a.Token,new IPEndPoint(IPAddress.Loopback,10001));
            using var stop=new CancellationTokenSource(TimeSpan.FromMilliseconds(180));
            try { await world.RunAsync(stop.Token); } catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            switch(scenario)
            {
                case "countdown": Require(first.X==8 && !room.Playing,"Countdown movement lock"); break;
                case "contested-food":
                    Require(room.Food.Count==0 && first.Items==1 && second.Items==0 && first.Score==11 && second.Score==1,"Single nearest/tied pickup");
                    break;
                case "equal-score": case "below-threshold":
                    Require(first.Kills==0 && second.RespawnAt==0,"Pass-through");
                    break;
                default:
                    Require(first.Kills==1 && first.Score==12 && second.Deaths==1 && second.Score==1 && second.RespawnAt>Clock.Now,"Engulf and reset");
                    break;
            }
        }
        Console.WriteLine("PASS countdown, contested-food, equal-score pass-through, below/above threshold and inclusive threshold");
    }
    finally { if (!Directory.EnumerateFileSystemEntries(scratch).Any()) Directory.Delete(scratch); }
}
