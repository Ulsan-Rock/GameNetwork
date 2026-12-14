-- ════════════════════════════════════════════════════════════
--  애니멀 파이터 — MySQL 준비 (7주차 설계 · 8주차 연동)
--
--  MySQL Workbench 에서 root 로 접속한 뒤, 이 파일을 처음부터 끝까지 실행하세요.
--  (Workbench : File → Open SQL Script → 번개 아이콘)
--  몇 번을 다시 실행해도 처음 상태로 돌아갑니다. ★ 판 기록도 지워집니다.
--
--  만드는 것
--    1. 데이터베이스 animal_fighter
--    2. 기준 정보 테이블 3개 : characters · maps · item_types   (기본 데이터 포함)
--    3. 기록 테이블 3개      : players · matches · match_results
--    4. 샘플 플레이어 · 판 (랭킹이 비어 보이지 않게)
--    5. 게임 서버 전용 계정 af_server   ← root 를 쓰지 않습니다 (최소 권한)
--
--  7주차 ERD 에서 바뀐 점
--    · match_players 와 match_results 를 하나로 합침 (참가 = 결과 한 줄)
--    · item_pickups 는 MongoDB 판 로그(events)로 옮김 — 사건마다 칸이 달라서
--    · rooms · room_members 는 쓰지 않음 — 대기실은 서버 메모리에서 관리
-- ════════════════════════════════════════════════════════════

-- 한글이 깨지지 않게 (명령창 mysql 로 실행해도 utf8mb4 로 보냄)
SET NAMES utf8mb4;

DROP DATABASE IF EXISTS animal_fighter;
CREATE DATABASE animal_fighter CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE animal_fighter;


-- ── 1. 캐릭터 (기준 정보) ───────────────────────────────────
--   ★ 원본은 이 테이블입니다. 서버가 시작할 때 읽어 갑니다.
--     값을 바꾸고 서버만 다시 켜면 반영됩니다 (다시 빌드할 필요 없음).
--   틱 = 33ms (초당 30틱).  9틱 = 0.3초 · 12틱 = 0.4초 · 15틱 = 0.5초 · 18틱 = 0.6초
--   밸런스 근거는 README "캐릭터 밸런스" 참고 (이미 DB 를 만들었다면 sql/update_balance.sql)
CREATE TABLE characters (
    id           TINYINT      PRIMARY KEY,
    code         VARCHAR(10)  NOT NULL UNIQUE,
    name         VARCHAR(10)  NOT NULL,
    max_hp       INT          NOT NULL,
    step_ticks   INT          NOT NULL,          -- 한 칸 걷는 데 필요한 틱 (작을수록 빠름)
    fire_ticks   INT          NOT NULL,          -- 발사 쿨타임
    damage       INT          NOT NULL,          -- 총알 피해
    reduce_pct   INT          NOT NULL DEFAULT 0,-- 받는 피해 감소 %
    skill_name   VARCHAR(10)  NOT NULL,
    skill_ticks  INT          NOT NULL,          -- 스킬 쿨타임
    CHECK (max_hp > 0),
    CHECK (step_ticks >= 2),
    CHECK (reduce_pct BETWEEN 0 AND 90)
);

INSERT INTO characters (id, code, name, max_hp, step_ticks, fire_ticks, damage, reduce_pct, skill_name, skill_ticks) VALUES
    (1, 'RABBIT', '토끼',  95, 3, 12, 16,  0, '깡총',   152),
    (2, 'BEAR',   '곰',   135, 5, 18, 14,  0, '포효',   212),
    (3, 'FOX',    '여우',  90, 4,  9, 13,  0, '부채꼴', 182),
    (4, 'TURTLE', '거북', 100, 4, 15, 14, 20, '껍질',   303);


-- ── 2. 맵 (기준 정보) ───────────────────────────────────────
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


-- ── 3. 아이템 종류 (기준 정보) ──────────────────────────────
--   획득 기록은 MySQL 이 아니라 MongoDB 판 로그(events, type = pickup)에 남깁니다.
CREATE TABLE item_types (
    id            TINYINT      PRIMARY KEY,
    code          VARCHAR(10)  NOT NULL UNIQUE,
    name          VARCHAR(10)  NOT NULL,
    effect_value  INT          NOT NULL,
    duration_ms   INT          NOT NULL DEFAULT 0,   -- 0 = 즉시 · 1회
    description   VARCHAR(40)  NOT NULL
);

INSERT INTO item_types (id, code, name, effect_value, duration_ms, description) VALUES
    (1, 'HEAL',   '구급상자', 30,    0, 'HP +30 (최대 HP까지)'),
    (2, 'SHOES',  '신발',      1, 5000, '5초간 이동 1틱 빨라짐'),
    (3, 'CHILI',  '고추',      2, 5000, '5초간 피해 2배'),
    (4, 'SHIELD', '방패',      1,    0, '다음 피격 1회 무효');


-- ── 4. 플레이어 ─────────────────────────────────────────────
--   total_points · total_kills · wins · games_played 는 랭킹 · 인사말용 누적값입니다.
--   판 결과를 저장할 때 같은 트랜잭션에서 함께 고칩니다.
CREATE TABLE players (
    id             INT          AUTO_INCREMENT PRIMARY KEY,
    nickname       VARCHAR(20)  NOT NULL UNIQUE,
    total_points   INT          NOT NULL DEFAULT 0,
    total_kills    INT          NOT NULL DEFAULT 0,
    wins           INT          NOT NULL DEFAULT 0,
    games_played   INT          NOT NULL DEFAULT 0,
    created_at     DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    last_login_at  DATETIME     NULL,
    -- 랭킹 쿼리 ORDER BY total_points DESC, id 전용 인덱스 (9주차 정정 : 정렬 방향을 맞춤)
    INDEX idx_rank (total_points DESC, id)
);


-- ── 5. 판 ───────────────────────────────────────────────────
CREATE TABLE matches (
    id            BIGINT    AUTO_INCREMENT PRIMARY KEY,
    map_id        TINYINT   NOT NULL,
    round_no      INT       NOT NULL,
    player_count  TINYINT   NOT NULL,
    started_at    DATETIME  NOT NULL,
    ended_at      DATETIME  NOT NULL,
    FOREIGN KEY (map_id) REFERENCES maps(id)
);


-- ── 6. 판 결과 (players ↔ matches 의 N:M 연결) ──────────────
--   elimination_order 가 NULL = 끝까지 살아남음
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


-- ── 7. 샘플 데이터 ─────────────────────────────────────────
--   누적값(players)과 판 결과(match_results)가 서로 맞게 넣었습니다.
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
--   포인트 = 순위(1위 10 · 2위 6 · 3위 3 · 4위 1) + 킬 × 2
--   곰돌이 14 + 6 = 20 · 토순이 6 + 12 = 18 · 여우비 3


-- ── 8. 게임 서버 전용 계정 ─────────────────────────────────
--   게임 서버는 root 로 접속하지 않습니다. 필요한 권한만 줍니다 : SELECT · INSERT · UPDATE
--   DELETE · DROP 은 주지 않습니다 → 서버 코드가 뚫려도 데이터를 지울 수 없습니다.
--   ★ 서버 코드의 기본 연결 문자열(Db.cs)과 dbsettings.json 이 이 계정을 씁니다.
DROP USER IF EXISTS 'af_server'@'localhost';
CREATE USER 'af_server'@'localhost' IDENTIFIED BY 'af-server-2026';
GRANT SELECT, INSERT, UPDATE ON animal_fighter.* TO 'af_server'@'localhost';

-- 확인
SHOW GRANTS FOR 'af_server'@'localhost';
SELECT nickname, total_points, wins, games_played FROM players ORDER BY total_points DESC, id;
