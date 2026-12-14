using UnityEngine;

namespace AnimalFighter
{
    public enum ItemType
    {
        Heal   = 0,
        Shoes  = 1,
        Chili  = 2,
        Shield = 3,
    }

    public static class ItemState
    {
        public static Color ColorOf(int kind) => GameConfig.ItemColors[Mathf.Clamp(kind, 0, 3)];
        public static string LetterOf(int kind) => GameConfig.ItemLetters[Mathf.Clamp(kind, 0, 3)];
        public static string NameOf(int kind) => GameConfig.ItemNames[Mathf.Clamp(kind, 0, 3)];
    }
}
