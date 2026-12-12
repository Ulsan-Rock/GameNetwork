using System;
using System.Linq;

namespace AnimalFighterServer
{
    /// <summary>
    /// ═══════════════════════════════════════════════
    ///  [애니멀 파이터] 전투 — 발사 · 스킬 · 총알 · 피격 · 탈락
    ///
    ///  ★ 전부 서버 판정입니다 (6주차 서버 권위)
    ///
    ///    클라이언트가 보내는 것    FIRE|id|seq|dx|dy   "이쪽으로 쏠래"
    ///    서버가 정하는 것          쏠 수 있나(쿨타임) · 총알 위치 · 맞았나 · 피해 · 탈락
    ///
    ///  클라이언트가 "맞았다" 를 보내는 구조라면
    ///  패킷 한 줄로 맵 반대편의 적을 쓰러뜨릴 수 있습니다.
    /// ═══════════════════════════════════════════════
    /// </summary>
    public partial class GameLoop
    {
        // ═══════════════════════════════════════
        // 3-1. 쏠래 · 스킬 쓸래 꺼내 쓰기
        // ═══════════════════════════════════════
        private void ProcessActions()
        {
            foreach (var s in _participants)
            {
                if (!s.Alive) { s.PendingFire = false; s.PendingSkill = false; continue; }

                bool shelled = _tick < s.InvincibleUntil;
                CharacterStat c = GameRules.Character(s.Character);

                // ── 스킬 ──
                if (s.PendingSkill)
                {
                    s.PendingSkill = false;
                    if (!shelled && (DefenseOff || _tick >= s.NextSkillTick))
                    {
                        s.NextSkillTick = _tick + c.SkillTicks;
                        UseSkill(s, c);
                    }
                }

                // ── 발사 ──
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

                        // 쏜 쪽을 바라보게 (다른 사람 화면에서도 그쪽을 보고 쏘는 모습)
                        s.FacingDx = dx;
                        s.FacingDy = dy;

                        SpawnBullet(s, dx, dy, Damage(s, c));
                    }
                    // 쿨타임이 조금 남았으면 다음 틱에 쏘도록 그대로 둡니다 (FIRE_GRACE_TICKS)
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

            // 같은 칸에 겹쳐 선 적 — 총알이 앞 칸에서 시작하므로 그냥 두면 절대 안 맞습니다 (바로 명중)
            if (owner != null)
            {
                ClientSession? overlap = _participants.FirstOrDefault(p => p != owner && p.Alive && p.X == sx && p.Y == sy);
                if (overlap != null) { Hit(overlap, owner, damage, cause); return; }
            }

            // 쏜 사람 바로 앞 칸에서 시작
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

        // ═══════════════════════════════════════
        // 3-2. 스킬
        // ═══════════════════════════════════════
        private void UseSkill(ClientSession s, CharacterStat c)
        {
            // 방향 : SKILL 패킷에 실려 온 방향 (클라이언트가 지금 보고 있는 쪽) → 없으면 마지막으로 걸은 쪽
            //   걸음은 쿨타임 때문에 한두 틱 늦게 반영되므로,
            //   "왼쪽 누르고 바로 Shift" 를 해도 서버 기준으로는 아직 오른쪽을 보고 있을 수 있습니다.
            int fdx = s.SkillDx, fdy = s.SkillDy;
            if (fdx == 0 && fdy == 0) { fdx = s.FacingDx; fdy = s.FacingDy; }
            if (fdx == 0 && fdy == 0) fdx = 1;
            s.FacingDx = fdx;
            s.FacingDy = fdy;

            switch (c.Index)
            {
                case 0: // 토끼 — 깡총 : 바라보는 방향으로 최대 3칸 (구멍 · 맵 끝 앞에서 멈춤)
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

                case 1: // 곰 — 포효 : 2칸 안(5x5)의 적 모두에게 피해
                {
                    foreach (var e in _participants)
                    {
                        if (e == s || !e.Alive) continue;
                        if (Math.Abs(e.X - s.X) <= GameRules.ROAR_RANGE && Math.Abs(e.Y - s.Y) <= GameRules.ROAR_RANGE)
                            Hit(e, s, GameRules.ROAR_DAMAGE * (_tick < s.PowerUntil ? 2 : 1), "roar");
                    }
                    break;
                }

                case 2: // 여우 — 부채꼴 : 3방향 동시 발사
                {
                    int dmg = Damage(s, c);
                    SpawnBullet(s, fdx, fdy, dmg);
                    var l = GameRules.Rotate(fdx, fdy, +1);
                    var r = GameRules.Rotate(fdx, fdy, -1);
                    SpawnBullet(s, l.dx, l.dy, dmg);
                    SpawnBullet(s, r.dx, r.dy, dmg);
                    break;
                }

                case 3: // 거북 — 껍질 : 2초 무적, 그동안 이동 · 발사 불가
                    s.InvincibleUntil = _tick + GameRules.SHELL_TICKS;
                    break;
            }

            AddEvent(new RoundEvent { T = RoundTime(), Type = "skill", Who = s.Nickname, Item = c.Code, X = s.X, Y = s.Y });

            GameServer.Instance.Broadcast(new SkillPacket
            {
                PlayerId = s.PlayerId, Nickname = s.Nickname, Character = c.Index, X = s.X, Y = s.Y,
            });
        }

        // ═══════════════════════════════════════
        // 3-3. 총알 이동 + 충돌
        //
        //   ① 차례가 된 총알을 한 칸씩 옮김 (2틱에 한 칸)
        //   ② 총알이 있는 칸에 적이 있으면 명중
        //   ③ 서로 엇갈려 지나간 경우도 명중
        //        총알 A→B, 사람 B→A 가 같은 틱에 일어나면 둘 다 "같은 칸" 에 있던 적이 없습니다.
        //        이전 칸을 기억해 두었다가 잡습니다.
        // ═══════════════════════════════════════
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

        // ═══════════════════════════════════════
        // 3-4. 피격
        //
        //   막는 순서 : 껍질(무적) → 방패(1회) → 피해 감소(거북 20%, 반올림)
        // ═══════════════════════════════════════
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

        // ═══════════════════════════════════════
        // 3-5. 탈락
        // ═══════════════════════════════════════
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
