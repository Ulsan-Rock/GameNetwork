using System;
using System.Collections.Generic;
using System.Linq;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace AnimalFighterServer
{
    /// <summary>
    /// ═══════════════════════════════════════════════
    ///  [10주차] 판 로그 문서 — MongoDB 에 이 모양 그대로 들어갑니다
    ///
    ///  {
    ///    "_id"       : ObjectId("…"),             ← MongoDB 가 자동으로 붙이는 번호
    ///    "match_id"  : 7,                          ← MySQL matches.id (두 DB 를 잇는 고리)
    ///    "round_no"  : 3,  "map": 1,  "map_name": "총알 난사",
    ///    "started_at": ISODate("…"), "ended_at": ISODate("…"),
    ///    "players"   : [ { "db_id": 1, "nickname": "곰돌이", "character": "BEAR", "ranking": 1,
    ///                      "kills": 2, "damage": 85, "hp": 40, "points": 14, "survived": true }, … ],
    ///    "events"    : [ { "t": 3.2,  "type": "hit",    "who": "곰돌이", "target": "토순이", "damage": 20, "hp": 60, "cause": "bullet" },
    ///                    { "t": 7.0,  "type": "pickup", "who": "토순이", "item": "SHIELD", "x": 4, "y": 9 },
    ///                    { "t": 15.0, "type": "zone",   "who": "", "x": 1, "y": 1, "count": 2 },
    ///                    { "t": 21.4, "type": "kill",   "who": "곰돌이", "target": "토순이", "cause": "bullet" }, … ]
    ///  }
    ///
    ///  ★ 사건마다 칸이 다릅니다 (피격은 피해량, 아이템은 종류, 자기장은 구역 …).
    ///    MySQL 표라면 칸 대부분이 NULL 이 됩니다. MongoDB 는 [BsonIgnoreIfNull] 로 있는 칸만 넣습니다.
    ///
    ///  ★ 7주차 정규화라면 players · events 를 테이블로 쪼갰을 겁니다.
    ///    판 로그는 판 단위로 통째로 쓰고 통째로 읽으니 문서 하나에 "품습니다"(임베드).
    /// ═══════════════════════════════════════════════
    /// </summary>
    [BsonIgnoreExtraElements]
    public class MatchLog
    {
        [BsonId]                     public ObjectId        Id        { get; set; }
        [BsonElement("match_id")]    public long            MatchId   { get; set; }
        [BsonElement("round_no")]    public int             RoundNo   { get; set; }
        [BsonElement("map")]         public int             Map       { get; set; }
        [BsonElement("map_name")]    public string          MapName   { get; set; } = "";
        [BsonElement("started_at")]  public DateTime        StartedAt { get; set; }
        [BsonElement("ended_at")]    public DateTime        EndedAt   { get; set; }
        [BsonElement("players")]     public List<LogPlayer> Players   { get; set; } = new List<LogPlayer>();
        [BsonElement("events")]      public List<LogEvent>  Events    { get; set; } = new List<LogEvent>();

        /// <summary>
        /// 판 기록(MatchRecord) → 판 로그 문서
        ///
        /// ★ 시간은 UTC 로 바꿔서 넣습니다. MongoDB 는 UTC 로 저장합니다 (ISODate(…Z)).
        ///   화면에 보일 때 ToLocalTime() — 안 하면 9시간 차이가 납니다.
        /// </summary>
        public static MatchLog From(MatchRecord m, long matchId) => new MatchLog
        {
            MatchId   = matchId,
            RoundNo   = m.RoundNo,
            Map       = m.Map,
            MapName   = GameRules.MapNames[Math.Clamp(m.Map, 0, GameRules.MapNames.Length - 1)],
            StartedAt = m.StartedAt.ToUniversalTime(),
            EndedAt   = m.EndedAt.ToUniversalTime(),
            Players   = m.Entries.Select(e => new LogPlayer
            {
                DbId      = e.PlayerId,
                Nickname  = e.Nickname,
                Character = GameRules.Character(e.Character).Code,
                Ranking   = e.Ranking,
                Kills     = e.Kills,
                Damage    = e.DamageDealt,
                Hp        = e.RemainingHp,
                Points    = e.Points,
                Survived  = e.Survived,
            }).ToList(),
            Events    = m.Events.Select(e => new LogEvent
            {
                T = e.T, Type = e.Type, Who = e.Who, Target = e.Target, Damage = e.Damage, Hp = e.Hp,
                Cause = e.Cause, Item = e.Item, X = e.X, Y = e.Y, Count = e.Count,
            }).ToList(),
        };
    }

    [BsonIgnoreExtraElements]
    public class LogPlayer
    {
        [BsonElement("db_id")]     public int    DbId      { get; set; }
        [BsonElement("nickname")]  public string Nickname  { get; set; } = "";
        [BsonElement("character")] public string Character { get; set; } = "";
        [BsonElement("ranking")]   public int    Ranking   { get; set; }
        [BsonElement("kills")]     public int    Kills     { get; set; }
        [BsonElement("damage")]    public int    Damage    { get; set; }
        [BsonElement("hp")]        public int    Hp        { get; set; }
        [BsonElement("points")]    public int    Points    { get; set; }
        [BsonElement("survived")]  public bool   Survived  { get; set; }
    }

    [BsonIgnoreExtraElements]
    public class LogEvent
    {
        [BsonElement("t")]      public double  T      { get; set; }
        [BsonElement("type")]   public string  Type   { get; set; } = "";
        [BsonElement("who")]    public string  Who    { get; set; } = "";
        [BsonElement("target"), BsonIgnoreIfNull] public string? Target { get; set; }
        [BsonElement("damage"), BsonIgnoreIfNull] public int?    Damage { get; set; }
        [BsonElement("hp"),     BsonIgnoreIfNull] public int?    Hp     { get; set; }
        [BsonElement("cause"),  BsonIgnoreIfNull] public string? Cause  { get; set; }
        [BsonElement("item"),   BsonIgnoreIfNull] public string? Item   { get; set; }
        [BsonElement("x"),      BsonIgnoreIfNull] public int?    X      { get; set; }
        [BsonElement("y"),      BsonIgnoreIfNull] public int?    Y      { get; set; }
        [BsonElement("count"),  BsonIgnoreIfNull] public int?    Count  { get; set; }
    }
}
