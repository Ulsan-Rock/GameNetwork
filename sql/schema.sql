SET NAMES utf8mb4;

DROP DATABASE IF EXISTS animal_fighter;
CREATE DATABASE animal_fighter CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE animal_fighter;

CREATE TABLE characters (
    id           TINYINT      PRIMARY KEY,
    code         VARCHAR(10)  NOT NULL UNIQUE,
    name         VARCHAR(10)  NOT NULL,
    max_hp       INT          NOT NULL,
    step_ticks   INT          NOT NULL,
    fire_ticks   INT          NOT NULL,
    damage       INT          NOT NULL,
    reduce_pct   INT          NOT NULL DEFAULT 0,
    skill_name   VARCHAR(10)  NOT NULL,
    skill_ticks  INT          NOT NULL,
    CHECK (max_hp > 0),
    CHECK (step_ticks >= 2),
    CHECK (reduce_pct BETWEEN 0 AND 90)
);

INSERT INTO characters (id, code, name, max_hp, step_ticks, fire_ticks, damage, reduce_pct, skill_name, skill_ticks) VALUES
    (1, 'RABBIT', '토끼',  95, 3, 12, 16,  0, '깡총',   152),
    (2, 'BEAR',   '곰',   135, 5, 18, 14,  0, '포효',   212),
    (3, 'FOX',    '여우',  90, 4,  9, 13,  0, '부채꼴', 182),
    (4, 'TURTLE', '거북', 100, 4, 15, 14, 20, '껍질',   303);

CREATE TABLE maps (
    id       TINYINT      PRIMARY KEY,
    code     VARCHAR(10)  NOT NULL UNIQUE,
    name     VARCHAR(10)  NOT NULL,
    gimmick  VARCHAR(60)  NOT NULL
);

INSERT INTO maps (id, code, name, gimmick) VALUES
    (1, 'ZONE',    '자기장',    '15초부터 8초마다 안전 구역이 1칸씩 좁아짐 · 밖에서는 1초마다 10 피해'),
    (2, 'BARRAGE', '총알 난사', '1.5초마다 테두리에서 주인 없는 총알 (30초부터 0.75초마다)'),
    (3, 'CRUMBLE', '땅 붕괴',   '10초부터 2초마다 바닥 3칸이 경고 1초 뒤 구멍으로 · 구멍 위는 낙사');

CREATE TABLE item_types (
    id            TINYINT      PRIMARY KEY,
    code          VARCHAR(10)  NOT NULL UNIQUE,
    name          VARCHAR(10)  NOT NULL,
    effect_value  INT          NOT NULL,
    duration_ms   INT          NOT NULL DEFAULT 0,
    description   VARCHAR(40)  NOT NULL
);

INSERT INTO item_types (id, code, name, effect_value, duration_ms, description) VALUES
    (1, 'HEAL',   '구급상자', 30,    0, 'HP +30 (최대 HP까지)'),
    (2, 'SHOES',  '신발',      1, 5000, '5초간 이동 1틱 빨라짐'),
    (3, 'CHILI',  '고추',      2, 5000, '5초간 피해 2배'),
    (4, 'SHIELD', '방패',      1,    0, '다음 피격 1회 무효');

CREATE TABLE players (
    id             INT          AUTO_INCREMENT PRIMARY KEY,
    nickname       VARCHAR(20)  NOT NULL UNIQUE,
    total_points   INT          NOT NULL DEFAULT 0,
    total_kills    INT          NOT NULL DEFAULT 0,
    wins           INT          NOT NULL DEFAULT 0,
    games_played   INT          NOT NULL DEFAULT 0,
    created_at     DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    last_login_at  DATETIME     NULL,
    INDEX idx_rank (total_points DESC, id)
);

CREATE TABLE matches (
    id            BIGINT    AUTO_INCREMENT PRIMARY KEY,
    map_id        TINYINT   NOT NULL,
    round_no      INT       NOT NULL,
    player_count  TINYINT   NOT NULL,
    started_at    DATETIME  NOT NULL,
    ended_at      DATETIME  NOT NULL,
    FOREIGN KEY (map_id) REFERENCES maps(id)
);

CREATE TABLE match_results (
    match_id           BIGINT   NOT NULL,
    player_id          INT      NOT NULL,
    character_id       TINYINT  NOT NULL,
    ranking            TINYINT  NOT NULL,
    kills              INT      NOT NULL DEFAULT 0,
    damage_dealt       INT      NOT NULL DEFAULT 0,
    remaining_hp       INT      NOT NULL DEFAULT 0,
    elimination_order  TINYINT  NULL,
    items_taken        INT      NOT NULL DEFAULT 0,
    reward_points      INT      NOT NULL DEFAULT 0,
    PRIMARY KEY (match_id, player_id),
    INDEX idx_player (player_id, match_id),
    FOREIGN KEY (match_id)     REFERENCES matches(id),
    FOREIGN KEY (player_id)    REFERENCES players(id),
    FOREIGN KEY (character_id) REFERENCES characters(id)
);

INSERT INTO players (nickname, total_points, total_kills, wins, games_played, created_at, last_login_at) VALUES
    ('곰돌이', 20, 2, 1, 2, '2026-12-01 19:00:00', '2026-12-01 20:00:00'),
    ('토순이', 18, 1, 1, 2, '2026-12-01 19:05:00', '2026-12-01 20:01:00'),
    ('여우비',  3, 0, 0, 1, '2026-12-01 19:10:00', '2026-12-01 20:02:00');

INSERT INTO matches (map_id, round_no, player_count, started_at, ended_at) VALUES
    (1, 1, 3, '2026-12-01 20:05:00', '2026-12-01 20:06:00'),
    (2, 2, 2, '2026-12-01 20:07:00', '2026-12-01 20:07:41');

INSERT INTO match_results (match_id, player_id, character_id, ranking, kills, damage_dealt, remaining_hp, elimination_order, items_taken, reward_points) VALUES
    (1, 1, 2, 1, 2, 120, 70, NULL, 2, 14),
    (1, 2, 1, 2, 0,  40,  0,    2, 1,  6),
    (1, 3, 3, 3, 0,  15,  0,    1, 0,  3),
    (2, 2, 1, 1, 1,  95, 35, NULL, 1, 12),
    (2, 1, 2, 2, 0,  60,  0,    1, 0,  6);

DROP USER IF EXISTS 'af_server'@'localhost';
CREATE USER 'af_server'@'localhost' IDENTIFIED BY 'af-server-2026';
GRANT SELECT, INSERT, UPDATE ON animal_fighter.* TO 'af_server'@'localhost';

SHOW GRANTS FOR 'af_server'@'localhost';
SELECT nickname, total_points, wins, games_played FROM players ORDER BY total_points DESC, id;
