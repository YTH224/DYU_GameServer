using System.Threading.Channels;
using Newtonsoft.Json;

namespace BattleArenaServer;

public sealed class SaveQueue
{
    readonly string directory;
    readonly MatchRepository matches;
    readonly MatchLogRepository logs;
    readonly Channel<string> files = Channel.CreateUnbounded<string>(new() { SingleReader=true });
    public event Action<MatchRecord,int>? Saved;

    public SaveQueue(string directory, MatchRepository matches, MatchLogRepository logs)
    {
        this.directory = directory;
        this.matches = matches;
        this.logs = logs;
        Directory.CreateDirectory(directory);
        foreach (string path in Directory.GetFiles(directory,"*.json").Order()) files.Writer.TryWrite(path);
    }

    public void Enqueue(MatchRecord match)
    {
        string path = Path.Combine(directory,match.Uid+".json");
        string staged = path+".writing";
        using (var stream = new FileStream(staged,FileMode.Create,FileAccess.Write,FileShare.None))
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(match));
            stream.Write(bytes);
            stream.Flush(true);
        }
        File.Move(staged,path,true);
        files.Writer.TryWrite(path);
    }

    public async Task RunAsync(CancellationToken cancel)
    {
        await foreach (string path in files.Reader.ReadAllAsync(cancel))
        {
            try
            {
                var match = JsonConvert.DeserializeObject<MatchRecord>(await File.ReadAllTextAsync(path,cancel))!;
                int gid = await matches.SaveAsync(match);
                await logs.SaveAsync(match,gid);
                File.Delete(path);
                Console.WriteLine($"[saved] gid={gid} round={match.Uid} players={match.Results.Length} events={match.Events.Length}");
                Saved?.Invoke(match,gid);
            }
            catch (Exception ex) when (!cancel.IsCancellationRequested)
            {
                Console.Error.WriteLine($"[save retry] {Path.GetFileName(path)} {ex.GetType().Name}: {ex.Message}");
                await Task.Delay(TimeSpan.FromSeconds(2),cancel);
                files.Writer.TryWrite(path);
            }
        }
    }
}
