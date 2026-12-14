using UnityEngine;

namespace AnimalFighter
{
    public static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStart()
        {
            GameManager existing = Object.FindFirstObjectByType<GameManager>();
            if (existing != null) return;

            GameObject go = new GameObject("GameManager");
            go.AddComponent<GameManager>();

            Debug.Log("[AnimalFighter] 게임을 시작합니다.");
        }
    }
}
