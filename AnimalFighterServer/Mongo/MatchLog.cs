using System;
using System.Collections.Generic;
using System.Linq;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace AnimalFighterServer
{
    [BsonIgnoreExtraElements]
    public class MatchLog
    {
        [BsonId]                     public ObjectId        Id        { get; set; }
        [BsonElement("match_id")]    public long            MatchId   { get; set; }
        [BsonElement("room")]        public string          Room      { get; set; } = "";
        [BsonElement("round_no")]    public int             RoundNo   { get; set; }
        [BsonElement("map")]         public int             Map       { get; set; }
        [BsonElement("map_name")]    public string          MapName   { get; set; } = "";
        [BsonElement("started_at")]  public DateTime        StartedAt { get; set; }
        [BsonElement("ended_at")]    public DateTime        EndedAt   { get; set; }
        [BsonElement("players")]     public List<LogPlayer> Players   { get; set; } = new List<LogPlayer>();
        [BsonElement("events")]      public List<LogEvent>  Events    { get; set; } = new List<LogEvent>();

        public static MatchLog From(MatchRecord m, long matchId) => new MatchLog
        {
            MatchId   = matchId,
            Room      = m.RoomCode,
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
