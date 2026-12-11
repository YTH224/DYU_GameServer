using MongoDB.Bson;
using MongoDB.Driver;
using StackExchange.Redis;

namespace BattleArenaServer;

public sealed class MatchLogRepository(Db db)
{
    public async Task SaveAsync(MatchRecord match, int gid)
    {
        var points = match.Results.Select(x => new SortedSetEntry(x.Login,x.Row.Score)).ToArray();
        if (points.Length > 0) await db.Ranking.SortedSetAddAsync($"game_data:{gid}",points);
        var writes = new List<WriteModel<BsonDocument>>();
        for (int i=0; i<match.Events.Length; i++)
        {
            var e = match.Events[i];
            string key = $"{match.Uid}:{i}";
            var document = new BsonDocument {
                {"_id",key},{"gid",gid},{"who",e.Who},{"when",e.When.ToUniversalTime()},
                {"where",new BsonDocument {{"x",e.X},{"y",e.Y}}},{"what",e.What},{"detail",e.Detail}
            };
            writes.Add(new ReplaceOneModel<BsonDocument>(new BsonDocument("_id",key),document) { IsUpsert=true });
        }
        if (writes.Count>0) await db.Logs.BulkWriteAsync(writes);
    }
}
