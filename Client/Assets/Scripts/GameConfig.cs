using System;

namespace BattleArena
{
    public static class GameConfig
    {
        public static string Argument(string name,string fallback="")
        {
            string[] args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,name);
            return i>=0 && i+1<args.Length ? args[i+1] : fallback;
        }
    }
}
