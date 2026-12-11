CREATE DATABASE IF NOT EXISTS fish_arena CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;
USE fish_arena;

CREATE TABLE IF NOT EXISTS players (
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    login_id VARCHAR(32) NOT NULL UNIQUE,
    password_salt BINARY(16) NOT NULL,
    password_hash BINARY(32) NOT NULL,
    nickname VARCHAR(24) NULL UNIQUE,
    created_at DATETIME(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS matches (
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    round_uid CHAR(32) NOT NULL UNIQUE,
    started_at DATETIME(3) NOT NULL,
    ended_at DATETIME(3) NOT NULL,
    winner VARCHAR(24) NOT NULL,
    reason VARCHAR(24) NOT NULL
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS match_results (
    match_id INT NOT NULL, player_id INT NOT NULL,
    nickname VARCHAR(24) NOT NULL, place_no INT NOT NULL,
    score INT NOT NULL, kills INT NOT NULL, deaths INT NOT NULL,
    items INT NOT NULL, peak_score INT NOT NULL,
    PRIMARY KEY (match_id, player_id),
    KEY ix_history (player_id, match_id),
    FOREIGN KEY (match_id) REFERENCES matches(id),
    FOREIGN KEY (player_id) REFERENCES players(id)
) ENGINE=InnoDB;
