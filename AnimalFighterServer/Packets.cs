namespace AnimalFighterServer
{
    public static class PacketType
    {
        public const int LOGIN  = 1;
        public const int CHAT   = 2;
        public const int SELECT = 3;
        public const int READY  = 4;
        public const int ROOM   = 5;

        public const int WELCOME    = 11;
        public const int CHAT_ECHO  = 12;
        public const int PLAYER_IN  = 20;
        public const int PLAYER_OUT = 21;
        public const int LOBBY      = 22;

        public const int TAKEN = 30;
        public const int SCORE = 31;
        public const int HIT   = 32;
        public const int KILL  = 33;
        public const int SKILL = 35;
        public const int MAP_EVENT = 36;

        public const int ROUND_START = 40;
        public const int ROUND_END   = 41;
        public const int RANKING     = 42;
    }

    public static class RoomAction
    {
        public const int QUICK  = 1;
        public const int CREATE = 2;
        public const int JOIN   = 3;
        public const int OPEN   = 4;
    }

    public static class UdpPacket
    {
        public const string HELLO   = "HELLO";
        public const string MOVE    = "MOVE";
        public const string FIRE    = "FIRE";
        public const string SKILL   = "SKILL";
        public const string STATE   = "STATE";
        public const string BULLETS = "BULLETS";
        public const string ITEMS   = "ITEMS";
    }

    public static class StateFlag
    {
        public const int ALIVE      = 1;
        public const int SHIELD     = 2;
        public const int SPEED      = 4;
        public const int POWER      = 8;
        public const int INVINCIBLE = 16;
        public const int IN_MATCH   = 32;
        public const int READY      = 64;
    }

    public class LoginPacket
    {
        public int    Type      { get; set; } = PacketType.LOGIN;
        public string Nickname  { get; set; } = "";
        public int    Character { get; set; }
        public string Room      { get; set; } = "";
    }

    public class RoomPacket
    {
        public int    Type   { get; set; } = PacketType.ROOM;
        public int    Action { get; set; }
        public string Code   { get; set; } = "";
    }

    public class ChatPacket
    {
        public int    Type    { get; set; } = PacketType.CHAT;
        public string Message { get; set; } = "";
    }

    public class SelectPacket
    {
        public int Type      { get; set; } = PacketType.SELECT;
        public int Character { get; set; }
    }

    public class ReadyPacket
    {
        public int Type  { get; set; } = PacketType.READY;
        public int Ready { get; set; }
    }

    public class WelcomePacket
    {
        public int    Type      { get; set; } = PacketType.WELCOME;
        public int    PlayerId  { get; set; }
        public string Message   { get; set; } = "";
        public string Nickname  { get; set; } = "";
        public int    UdpToken  { get; set; }
        public int    Character { get; set; }
        public int    TotalPoints { get; set; }
        public string Stats     { get; set; } = "";
    }

    public class ChatEchoPacket
    {
        public int    Type     { get; set; } = PacketType.CHAT_ECHO;
        public string Nickname { get; set; } = "";
        public string Message  { get; set; } = "";
    }

    public class NoticePacket
    {
        public int    Type    { get; set; }
        public string Message { get; set; } = "";
    }

    public class LobbyPacket
    {
        public int    Type      { get; set; } = PacketType.LOBBY;
        public string Board     { get; set; } = "";
        public int    Countdown { get; set; }
        public int    AutoStart { get; set; }
        public int    Map       { get; set; }
        public string MapName   { get; set; } = "";
        public int    Need      { get; set; }
        public string Message   { get; set; } = "";
        public string Room      { get; set; } = "";
        public int    Open      { get; set; }
        public int    Host      { get; set; }
        public int    Max       { get; set; }
        public int    Rooms     { get; set; }
    }

    public class TakenPacket
    {
        public int    Type     { get; set; } = PacketType.TAKEN;
        public int    ItemId   { get; set; }
        public int    PlayerId { get; set; }
        public string Nickname { get; set; } = "";
        public int    ItemType { get; set; }
        public int    Seconds  { get; set; }
    }

    public class ScorePacket
    {
        public int    Type  { get; set; } = PacketType.SCORE;
        public string Board { get; set; } = "";
    }

    public class HitPacket
    {
        public int    Type       { get; set; } = PacketType.HIT;
        public int    AttackerId { get; set; }
        public string Attacker   { get; set; } = "";
        public int    VictimId   { get; set; }
        public string Victim     { get; set; } = "";
        public int    Damage     { get; set; }
        public int    Hp         { get; set; }
        public string Cause      { get; set; } = "";
        public string Blocked    { get; set; } = "";
    }

    public class KillPacket
    {
        public int    Type     { get; set; } = PacketType.KILL;
        public int    KillerId { get; set; }
        public string Killer   { get; set; } = "";
        public int    VictimId { get; set; }
        public string Victim   { get; set; } = "";
        public string Cause    { get; set; } = "";
        public int    Order    { get; set; }
        public int    Alive    { get; set; }
    }

    public class SkillPacket
    {
        public int    Type      { get; set; } = PacketType.SKILL;
        public int    PlayerId  { get; set; }
        public string Nickname  { get; set; } = "";
        public int    Character { get; set; }
        public int    X         { get; set; }
        public int    Y         { get; set; }
    }

    public class MapEventPacket
    {
        public int    Type  { get; set; } = PacketType.MAP_EVENT;
        public string Kind  { get; set; } = "";
        public int    X1    { get; set; }
        public int    Y1    { get; set; }
        public int    X2    { get; set; }
        public int    Y2    { get; set; }
        public string Cells { get; set; } = "";
        public string Warn  { get; set; } = "";
    }

    public class RoundStartPacket
    {
        public int    Type    { get; set; } = PacketType.ROUND_START;
        public int    RoundNo { get; set; }
        public int    Seconds { get; set; }
        public int    Map     { get; set; }
        public string MapName { get; set; } = "";
        public string Players { get; set; } = "";
    }

    public class RoundEndPacket
    {
        public int    Type      { get; set; } = PacketType.ROUND_END;
        public int    RoundNo   { get; set; }
        public string Board     { get; set; } = "";
        public int    NextInSec { get; set; }
    }

    public class RankingPacket
    {
        public int    Type     { get; set; } = PacketType.RANKING;
        public string Top      { get; set; } = "";
        public int    MyRank   { get; set; }
        public int    MyPoints { get; set; }
        public int    Gained   { get; set; }
        public int    Total    { get; set; }
    }
}
