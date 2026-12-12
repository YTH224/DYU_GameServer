# TIDEBITE

# 20200626 윤태희 · 게임 서버 프로그래밍

GitHub 저장소 : (https://github.com/YTH224/DYU_GameServer/tree/fisharena-project) [기말 과제용으로 브랜치를 만들었습니다.]

## 실행 방법
ZIP의 압축을 푼 뒤 아래 순서로 실행하면 됩니다..

1. MySQL 8을 `localhost:3306`, Redis를 `127.0.0.1:6379`, MongoDB를 `127.0.0.1:27017`에서 실행합니다.
2. `Release/Server/dbsettings.json`을 로컬 DB 접속 정보에 맞춥니다. MySQL DB 이름은 `fish_arena`입니다. MySQL에서 테이블 생성 SQL을 실행합니다. 서버 계정에 DB와 테이블을 생성할 권한이 있으면 서버 첫 실행 때 같은 SQL이 자동 적용됩니다. [sql/schema.sql](sql/schema.sql)
3. `Start Server.cmd`를 한 번 실행합니다. 콘솔에 `[ready] FISH ARENA`가 표시되면 서버가 준비된 상태입니다.
4. `Start Client.cmd`를 두 번 실행합니다. 두 창의 로그인 서버 주소는 `127.0.0.1`입니다. 각 창에서 '새 계정 만들기'를 눌러 서로 다른 아이디로 가입하고, 사용 가능 여부 확인 → 닉네임 확정으로 닉네임을 정합니다.
5. 두 창에서 '빠른 매칭'을 누릅니다. 3초 뒤 경기가 시작되면 조작할 창을 선택해 'W/A/S/D'로 움직입니다. 300점에 도달하거나 3분이 지나 경기가 끝나면 '내 전적 보기'에서 결과를 확인합니다.

## 수업 내용 적용 위치

| 수업 내용 | 게임에 적용한 부분 |
|---|---|
| 비동기 TCP 접속과 길이 헤더 | 로그인과 경기 통지에 UTF-8 JSON을 주고받습니다. (Server/GameServer.cs) · (Server/PacketHelper.cs) |
| UDP 위치 동기화와 보간 | 이동 방향은 UDP로 보내고, 각 창은 서버가 보낸 위치를 보간해 표시합니다. (Server/UdpServer.cs) · (Client/Assets/Scripts/GameManager.cs) |
| 서버 권위와 틱 루프 | 서버가 이동, 먹이 획득, 충돌, 점수와 승패를 판정합니다. [GameLoop.cs](Server/GameLoop.cs) |
| MySQL, 트랜잭션, 저장 큐 | 계정과 경기 결과를 저장합니다. 경기와 참가자 결과는 트랜잭션으로 기록하고 저장 실패 시 큐에서 다시 시도합니다. (Server/Db/PlayerRepository.cs) · (Server/Db/MatchRepository.cs) · (Server/Db/SaveQueue.cs) |
| Redis Sorted Set | 경기별 참가자와 종료 점수를 `game_data:<gid>`에 저장합니다. (Server/Mongo/MatchLogRepository.cs) |
| MongoDB 문서 저장 | `game_log.logs`에 경기 시작·종료, 먹이 획득, 처치 등의 이벤트를 기록합니다. (Server/Mongo/MatchLogRepository.cs) |
