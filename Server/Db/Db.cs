using MongoDB.Bson;
using MongoDB.Driver;
using MySqlConnector;
using Newtonsoft.Json;
using StackExchange.Redis;

namespace BattleArenaServer;

public sealed class DbSettings
{
    public string MySql { get; set; } = "";
    public string Redis { get; set; } = "";
    public string Mongo { get; set; } = "";
    public string MongoDatabase { get; set; } = "game_log";
}

public sealed class Db : IDisposable
{
    readonly MySqlDataSource source;
    readonly ConnectionMultiplexer redis;
    public IDatabase Ranking => redis.GetDatabase();
    public IMongoCollection<BsonDocument> Logs { get; }

    Db(MySqlDataSource source, ConnectionMultiplexer redis, IMongoDatabase mongo)
    {
        this.source = source;
        this.redis = redis;
        Logs = mongo.GetCollection<BsonDocument>("logs");
    }

    public ValueTask<MySqlConnection> OpenAsync() => source.OpenConnectionAsync();

    public static async Task<Db> ConnectAsync(string directory)
    {
        string settingsFile = Path.Combine(directory, "dbsettings.json");
        if (!File.Exists(settingsFile)) settingsFile = Path.Combine(directory, "dbsettings.sample.json");
        var config = JsonConvert.DeserializeObject<DbSettings>(File.ReadAllText(settingsFile))!;
        var builder = new MySqlConnectionStringBuilder(config.MySql);
        if (builder.Database != "fish_arena") throw new InvalidDataException("The SQL schema uses database fish_arena.");
        var source = new MySqlDataSourceBuilder(builder.ConnectionString).Build();
        bool needsSetup;
        try
        {
            await using var probe = await source.OpenConnectionAsync();
            await using var check = new MySqlCommand("SELECT p.password_hash, m.round_uid, r.peak_score FROM players p, matches m, match_results r LIMIT 0", probe);
            await check.ExecuteNonQueryAsync();
            needsSetup = false;
        }
        catch (MySqlException ex) when (ex.Number is 1049 or 1146) { needsSetup = true; }
        if (needsSetup)
        {
            builder.Database = "";
            await using var admin = new MySqlConnection(builder.ConnectionString);
            await admin.OpenAsync();
            string schema = await File.ReadAllTextAsync(Path.Combine(directory, "sql", "schema.sql"));
            await using var create = new MySqlCommand(schema, admin);
            await create.ExecuteNonQueryAsync();
        }
        var redis = await ConnectionMultiplexer.ConnectAsync(config.Redis);
        var mongoSettings = MongoClientSettings.FromConnectionString(config.Mongo);
        mongoSettings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
        var mongo = new MongoClient(mongoSettings).GetDatabase(config.MongoDatabase);
        await mongo.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1));
        return new Db(source, redis, mongo);
    }

    public void Dispose() { redis.Dispose(); source.Dispose(); }
}
