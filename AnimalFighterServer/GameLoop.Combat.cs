using System;
using System.Linq;

namespace AnimalFighterServer
{
    public partial class GameLoop
    {
        private void ProcessActions()
        {
            foreach (var s in _participants)
            {
                if (!s.Alive) { s.PendingFire = false; s.PendingSkill = false; continue; }

                bool shelled = _tick < s.InvincibleUntil;
                CharacterStat c = GameRules.Character(s.Character);

                if (s.PendingSkill)
                {
                    s.PendingSkill = false;
                    if (!shelled && (DefenseOff || _tick >= s.NextSkillTick))
                    {
                        s.NextSkillTick = _tick + c.SkillTicks;
                        UseSkill(s, c);
                    }
                }

                if (s.PendingFire)
                {
                    if (shelled) { s.PendingFire = false; continue; }

                    if (DefenseOff || _tick >= s.NextFireTick)
                    {
                        s.PendingFire = false;
                        s.NextFireTick = _tick + c.FireTicks;

                        int dx = s.FireDx, dy = s.FireDy;
                        if (dx == 0 && dy == 0) { dx = s.FacingDx; dy = s.FacingDy; }
                        if (dx == 0 && dy == 0) dx = 1;

                        s.FacingDx = dx;
                        s.FacingDy = dy;

                        SpawnBullet(s, dx, dy, Damage(s, c));
                    }
                }
            }
        }

        private int Damage(ClientSession s, CharacterStat c)
            => _tick < s.PowerUntil ? c.Damage * 2 : c.Damage;

        private void SpawnBullet(ClientSession? owner, int dx, int dy, int damage,
                                 int fromX = -1, int fromY = -1, int range = GameRules.BULLET_RANGE, string cause = "bullet")
        {
            if (_bullets.Count >= GameRules.MAX_BULLETS) return;

            int sx = owner != null ? owner.X : fromX;
            int sy = owner != null ? owner.Y : fromY;

            if (owner != null)
            {
                ClientSession? overlap = _participants.FirstOrDefault(p => p != owner && p.Alive && p.X == sx && p.Y == sy);
                if (overlap != null) { Hit(overlap, owner, damage, cause); return; }
            }

            int x = sx + dx, y = sy + dy;
            if (!GameRules.Inside(x, y)) return;

            _bullets.Add(new Bullet
            {
                Id           = ++_nextBulletId,
                OwnerId      = owner?.PlayerId ?? 0,
                X = x, Y = y, PrevX = sx, PrevY = sy,
                Dx = dx, Dy = dy,
                Damage       = damage,
                RangeLeft    = range - 1,
                NextMoveTick = _tick + GameRules.BULLET_STEP_TICKS,
                Cause        = cause,
            });
        }

        private void UseSkill(ClientSession s, CharacterStat c)
        {
            int fdx = s.SkillDx, fdy = s.SkillDy;
            if (fdx == 0 && fdy == 0) { fdx = s.FacingDx; fdy = s.FacingDy; }
            if (fdx == 0 && fdy == 0) fdx = 1;
            s.FacingDx = fdx;
            s.FacingDy = fdy;

            switch (c.Index)
            {
                case 0:
                {
                    int x = s.X, y = s.Y;
                    for (int i = 0; i < GameRules.BLINK_CELLS; i++)
                    {
                        int nx = x + fdx, ny = y + fdy;
                        if (!GameRules.Inside(nx, ny) || IsHole(nx, ny)) break;
                        x = nx; y = ny;
                    }
                    s.X = x; s.Y = y;
                    s.NextStepTick = _tick + GameRules.DEFAULT_STEP_TICKS;
                    break;
                }

                case 1:
                {
                    foreach (var e in _participants)
                    {
                        if (e == s || !e.Alive) continue;
                        if (Math.Abs(e.X - s.X) <= GameRules.ROAR_RANGE && Math.Abs(e.Y - s.Y) <= GameRules.ROAR_RANGE)
                            Hit(e, s, GameRules.ROAR_DAMAGE * (_tick < s.PowerUntil ? 2 : 1), "roar");
                    }
                    break;
                }

                case 2:
                {
                    int dmg = Damage(s, c);
                    SpawnBullet(s, fdx, fdy, dmg);
                    var l = GameRules.Rotate(fdx, fdy, +1);
                    var r = GameRules.Rotate(fdx, fdy, -1);
                    SpawnBullet(s, l.dx, l.dy, dmg);
                    SpawnBullet(s, r.dx, r.dy, dmg);
                    break;
                }

                case 3:
                    s.InvincibleUntil = _tick + GameRules.SHELL_TICKS;
                    break;
            }

            AddEvent(new RoundEvent { T = RoundTime(), Type = "skill", Who = s.Nickname, Item = c.Code, X = s.X, Y = s.Y });

            GameServer.Instance.Broadcast(new SkillPacket
            {
                PlayerId = s.PlayerId, Nickname = s.Nickname, Character = c.Index, X = s.X, Y = s.Y,
            });
        }

        private void MoveBullets()
        {
            for (int i = _bullets.Count - 1; i >= 0; i--)
            {
                Bullet b = _bullets[i];
                if (_tick < b.NextMoveTick) continue;

                b.PrevX = b.X; b.PrevY = b.Y;
                b.X += b.Dx;   b.Y += b.Dy;
                b.RangeLeft--;
                b.NextMoveTick = _tick + GameRules.BULLET_STEP_TICKS;

                if (!GameRules.Inside(b.X, b.Y) || b.RangeLeft < 0)
                    _bullets.RemoveAt(i);
            }

            for (int i = _bullets.Count - 1; i >= 0; i--)
            {
                Bullet b = _bullets[i];

                ClientSession? target = null;
                foreach (var p in _participants)
                {
                    if (!p.Alive || p.PlayerId == b.OwnerId) continue;

                    bool same    = p.X == b.X && p.Y == b.Y;
                    bool crossed = p.PrevX == b.X && p.PrevY == b.Y && p.X == b.PrevX && p.Y == b.PrevY;
                    if (same || crossed) { target = p; break; }
                }

                if (target == null) continue;

                _bullets.RemoveAt(i);
                ClientSession? owner = b.OwnerId == 0 ? null : _participants.FirstOrDefault(p => p.PlayerId == b.OwnerId);
                Hit(target, owner, b.Damage, b.Cause);
            }
        }

        private void Hit(ClientSession victim, ClientSession? attacker, int baseDamage, string cause)
        {
            if (!victim.Alive) return;

            string blocked = "";
            int dmg = 0;

            if (_tick < victim.InvincibleUntil)
            {
                blocked = "껍질";
            }
            else if (victim.HasShield)
            {
                victim.HasShield = false;
                blocked = "방패";
            }
            else
            {
                CharacterStat vc = GameRules.Character(victim.Character);
                dmg = GameRules.ReduceDamage(baseDamage, vc.ReducePct);
                victim.Hp -= dmg;
                if (attacker != null && attacker != victim) attacker.DamageDealt += dmg;
            }

            string attackerName = attacker?.Nickname ?? MapCauseName(cause);

            AddEvent(new RoundEvent
            {
                T = RoundTime(), Type = blocked.Length > 0 ? "block" : "hit",
                Who = attackerName, Target = victim.Nickname,
                Damage = dmg, Hp = Math.Max(0, victim.Hp), Cause = blocked.Length > 0 ? blocked : cause,
            });

            GameServer.Instance.Broadcast(new HitPacket
            {
                AttackerId = attacker?.PlayerId ?? 0,
                Attacker   = attackerName,
                VictimId   = victim.PlayerId,
                Victim     = victim.Nickname,
                Damage     = dmg,
                Hp         = Math.Max(0, victim.Hp),
                Cause      = cause,
                Blocked    = blocked,
            });

            _scoreDirty = true;

            if (victim.Hp <= 0)
                Eliminate(victim, attacker, cause);
        }

        private static string MapCauseName(string cause) => cause switch
        {
            "zone"    => "자기장",
            "barrage" => "난사 총알",
            "fall"    => "낭떠러지",
            _         => "맵",
        };

        private void Eliminate(ClientSession victim, ClientSession? killer, string cause)
        {
            if (!victim.Alive) return;

            victim.Alive = false;
            victim.Hp = Math.Min(victim.Hp, 0);
            victim.EliminationOrder = ++_eliminated;
            victim.PendingFire = false;
            victim.PendingSkill = false;

            if (killer != null && killer != victim) killer.Kills++;

            int alive = _participants.Count(p => p.Alive);
            string killerName = killer?.Nickname ?? (cause == "leave" ? "" : MapCauseName(cause));

            Console.WriteLine($"[전투] {victim.Nickname} 탈락 ({victim.EliminationOrder}번째) ← " +
                              (killer != null ? $"{killer.Nickname}" : cause) + $" · 남은 {alive}명");

            AddEvent(new RoundEvent
            {
                T = RoundTime(), Type = "kill", Who = killerName, Target = victim.Nickname,
                Cause = cause, X = victim.X, Y = victim.Y,
            });

            GameServer.Instance.Broadcast(new KillPacket
            {
                KillerId = killer?.PlayerId ?? 0,
                Killer   = killerName,
                VictimId = victim.PlayerId,
                Victim   = victim.Nickname,
                Cause    = cause,
                Order    = victim.EliminationOrder,
                Alive    = alive,
            });

            _scoreDirty = true;
        }
    }
}
