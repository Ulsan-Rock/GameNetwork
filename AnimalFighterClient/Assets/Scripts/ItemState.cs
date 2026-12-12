using UnityEngine;

namespace AnimalFighter
{
    /// <summary>아이템 종류 — 서버 ItemKind 와 같은 번호</summary>
    public enum ItemType
    {
        Heal   = 0,   // 구급상자 : HP +30
        Shoes  = 1,   // 신발     : 5초간 빨라짐
        Chili  = 2,   // 고추     : 5초간 피해 2배
        Shield = 3,   // 방패     : 피격 1회 무효
    }

    /// <summary>
    /// 아이템 그리기 도우미
    ///
    /// ★ 아이템이 어디 생기는지, 누가 먹었는지, 효과가 뭔지는 전부 서버가 정합니다.
    ///   클라이언트는 ITEMS(UDP) 를 받아 그리고, TAKEN(TCP) 을 받아 알림만 띄웁니다.
    /// </summary>
    public static class ItemState
    {
        public static Color ColorOf(int kind) => GameConfig.ItemColors[Mathf.Clamp(kind, 0, 3)];
        public static string LetterOf(int kind) => GameConfig.ItemLetters[Mathf.Clamp(kind, 0, 3)];
        public static string NameOf(int kind) => GameConfig.ItemNames[Mathf.Clamp(kind, 0, 3)];
    }
}
