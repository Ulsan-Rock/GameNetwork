using UnityEngine;

namespace AnimalFighter
{
    /// <summary>
    /// 내 캐릭터 상태 (클라이언트가 예측하는 값)
    ///
    /// ★ X · Y 는 "예측" 입니다. 진짜 위치는 서버 STATE 가 알려줍니다.
    ///   Hp · 버프 · 생존 여부는 예측하지 않고 서버 값을 그대로 씁니다.
    /// </summary>
    public class PlayerState
    {
        public int    PlayerId  { get; set; }
        public string Nickname  { get; set; } = "Player";
        public int    X         { get; set; }
        public int    Y         { get; set; }
        public int    Character { get; set; }
        public int    Hp        { get; set; }
        public int    MaxHp     { get; set; } = 100;
        public int    Flags     { get; set; } = GameConfig.FLAG_ALIVE;
        public int    FacingDx  { get; set; } = 1;
        public int    FacingDy  { get; set; }

        public bool Alive      => (Flags & GameConfig.FLAG_ALIVE) != 0;
        public bool InMatch    => (Flags & GameConfig.FLAG_IN_MATCH) != 0;
        public bool Speed      => (Flags & GameConfig.FLAG_SPEED) != 0;
        public bool Power      => (Flags & GameConfig.FLAG_POWER) != 0;
        public bool Shield     => (Flags & GameConfig.FLAG_SHIELD) != 0;
        public bool Invincible => (Flags & GameConfig.FLAG_INVINCIBLE) != 0;

        public Vector3 WorldPosition => GridToWorld(X, Y);

        public static Vector3 GridToWorld(int x, int y)
        {
            float offsetX = (GameConfig.MAP_WIDTH  - 1) * 0.5f;
            float offsetY = (GameConfig.MAP_HEIGHT - 1) * 0.5f;
            return new Vector3(x - offsetX, y - offsetY, 0f);
        }
    }
}
