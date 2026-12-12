-- ═══════════════════════════════════════════════════════════
--  애니멀 파이터 — 캐릭터 밸런스 수정 (2026-12)
--
--  schema.sql 을 예전에 이미 돌려서 DB 가 있을 때만 씁니다.
--  (처음 만드는 거라면 schema.sql 에 이미 들어 있으니 필요 없음)
--
--    mysql -u root -p < sql/update_balance.sql
--
--  기록(players · matches)은 그대로 두고 캐릭터 값만 바꿉니다.
--  서버를 다시 켜면 반영됩니다.
-- ═══════════════════════════════════════════════════════════
SET NAMES utf8mb4;
USE animal_fighter;

--                         체력        걸음          발사         피해        감소          스킬 쿨타임
UPDATE characters SET max_hp =  90, step_ticks = 3, fire_ticks = 12, damage = 16, reduce_pct =  0, skill_ticks = 152 WHERE code = 'RABBIT';
UPDATE characters SET max_hp = 135, step_ticks = 5, fire_ticks = 18, damage = 14, reduce_pct =  0, skill_ticks = 212 WHERE code = 'BEAR';
UPDATE characters SET max_hp =  90, step_ticks = 4, fire_ticks =  9, damage = 13, reduce_pct =  0, skill_ticks = 182 WHERE code = 'FOX';
UPDATE characters SET max_hp = 100, step_ticks = 4, fire_ticks = 15, damage = 14, reduce_pct = 20, skill_ticks = 242 WHERE code = 'TURTLE';

SELECT code, name, max_hp, step_ticks, fire_ticks, damage, reduce_pct, skill_name, skill_ticks FROM characters ORDER BY id;
