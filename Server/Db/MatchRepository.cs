using BattleArena;
using MySqlConnector;

namespace BattleArenaServer;

public sealed record Placing(int Id, string Login, HistoryRow Row);
public sealed record GameEvent(string Who, DateTime When, double X, double Y, string What, string Detail);
public sealed record MatchRecord(string Uid, DateTime Started, DateTime Ended, string Winner, string Reason, Placing[] Results, GameEvent[] Events);

public sealed class MatchRepository(Db db)
{
    public async Task<int> SaveAsync(MatchRecord match)
    {
        await using var con = await db.OpenAsync();
        await using var tx = await con.BeginTransactionAsync();
        await using var game = new MySqlCommand("""
            INSERT INTO matches(round_uid,started_at,ended_at,winner,reason)
            VALUES(@uid,@start,@end,@winner,@reason) ON DUPLICATE KEY UPDATE id=LAST_INSERT_ID(id)
            """, con,tx);
        game.Parameters.AddWithValue("@uid",match.Uid);
        game.Parameters.AddWithValue("@start",match.Started);
        game.Parameters.AddWithValue("@end",match.Ended);
        game.Parameters.AddWithValue("@winner",match.Winner);
        game.Parameters.AddWithValue("@reason",match.Reason);
        await game.ExecuteNonQueryAsync();
        await using var find = new MySqlCommand("SELECT id FROM matches WHERE round_uid=@uid",con,tx);
        find.Parameters.AddWithValue("@uid",match.Uid);
        int gid = Convert.ToInt32(await find.ExecuteScalarAsync());
        foreach (var player in match.Results)
        {
            var r = player.Row;
            await using var result = new MySqlCommand("""
                INSERT INTO match_results(match_id,player_id,nickname,place_no,score,kills,deaths,items,peak_score)
                VALUES(@g,@id,@n,@p,@s,@k,@d,@i,@b) ON DUPLICATE KEY UPDATE player_id=match_results.player_id
                """,con,tx);
            result.Parameters.AddWithValue("@g",gid);
            result.Parameters.AddWithValue("@id",player.Id);
            result.Parameters.AddWithValue("@n",r.Nickname);
            result.Parameters.AddWithValue("@p",r.Rank);
            result.Parameters.AddWithValue("@s",r.Score);
            result.Parameters.AddWithValue("@k",r.Kills);
            result.Parameters.AddWithValue("@d",r.Deaths);
            result.Parameters.AddWithValue("@i",r.Items);
            result.Parameters.AddWithValue("@b",r.Peak);
            await result.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
        return gid;
    }

    public async Task<Notice> HistoryAsync(int playerId, int page)
    {
        const int size = 6;
        page = Math.Clamp(page,0,1000000);
        await using var con = await db.OpenAsync();
        await using var cmd = new MySqlCommand("""
            SELECT m.id,m.ended_at,m.winner,m.reason,r.nickname,r.place_no,r.score,r.kills,r.deaths,r.items,r.peak_score
            FROM match_results r JOIN matches m ON m.id=r.match_id
            WHERE r.player_id=@id ORDER BY m.ended_at DESC,m.id DESC LIMIT 7 OFFSET @skip
            """,con);
        cmd.Parameters.AddWithValue("@id",playerId);
        cmd.Parameters.AddWithValue("@skip",page*size);
        var rows = new List<HistoryRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(new HistoryRow { Gid=reader.GetInt32(0), EndUtc=DateTime.SpecifyKind(reader.GetDateTime(1),DateTimeKind.Utc).ToString("O"),
                Winner=reader.GetString(2), Reason=reader.GetString(3), Nickname=reader.GetString(4), Rank=reader.GetInt32(5),
                Score=reader.GetInt32(6), Kills=reader.GetInt32(7), Deaths=reader.GetInt32(8), Items=reader.GetInt32(9), Peak=reader.GetInt32(10) });
        return new Notice { Type="S2C_TotalHistoryRes", Result=true, Page=page, More=rows.Count>size, Rows=rows.Take(size).ToArray() };
    }
}
