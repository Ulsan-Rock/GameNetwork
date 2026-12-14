SET NAMES utf8mb4;
USE animal_fighter;

UPDATE characters SET max_hp =  95, step_ticks = 3, fire_ticks = 12, damage = 16, reduce_pct =  0, skill_ticks = 152 WHERE code = 'RABBIT';
UPDATE characters SET max_hp = 135, step_ticks = 5, fire_ticks = 18, damage = 14, reduce_pct =  0, skill_ticks = 212 WHERE code = 'BEAR';
UPDATE characters SET max_hp =  90, step_ticks = 4, fire_ticks =  9, damage = 13, reduce_pct =  0, skill_ticks = 182 WHERE code = 'FOX';
UPDATE characters SET max_hp = 100, step_ticks = 4, fire_ticks = 15, damage = 14, reduce_pct = 20, skill_ticks = 303 WHERE code = 'TURTLE';

SELECT code, name, max_hp, step_ticks, fire_ticks, damage, reduce_pct, skill_name, skill_ticks FROM characters ORDER BY id;
