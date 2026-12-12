using UnityEngine;

namespace BattleArena
{
    public static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (Object.FindFirstObjectByType<UnityArena>()==null) new GameObject("Fish Arena").AddComponent<UnityArena>();
        }
    }
}
