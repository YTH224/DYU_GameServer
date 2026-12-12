# TIDEBITE AI 사용 기록

사용한 AI는 ChatGPT(Codex Astra 6.2)입니다. 

### 회원가입과 로그인

> W10 배틀아레나 실습 코드에서 로그인 쪽을 이어서 구현해주세요. TCP 통신은 `PacketHelper.cs`에서처럼 JSON을 UTF-8 바이트로 바꾸고 앞에 본문 길이를 4바이트로 붙이는 방식을 써주세요. 데이터가 나눠서 들어오면 헤더를 먼저 읽고, 그 길이만큼 본문이 다 들어온 뒤 처리해주세요.
>
> `GameServer.cs`에는 아이디와 비밀번호로 가입하고 로그인할 수 있게 해주세요. 로그인에 성공하면 게임 서버에 들어갈 때 한 번만 쓸 수 있는 티켓을 발급해주세요.

Codex가 로그인 서버의 인증과 게임 서버의 티켓 검증을 구현했습니다. MySQL에는 계정 정보와 비밀번호 해시를 저장합니다. 서버 코드는 로그인할 때 입력한 비밀번호를 해시한 뒤 저장된 값과 비교합니다. [GameServer.cs](Server/GameServer.cs) · [PlayerRepository.cs](Server/Db/PlayerRepository.cs)

### UDP 이동과 경기 판정

> 이동은 W10에서처럼 클라이언트가 UDP `MOVE`로 방향과 입력 순번을 보내고, 서버가 `STATE`로 위치를 보내주는 방식으로 해주세요. 물고기 이동과 먹이 획득, 충돌, 점수는 서버에서 처리해주세요. 화면에서는 받은 위치 사이를 보간해서 이동을 보여주세요.

Codex가 경기방별 위치를 틱 단위로 보내고, 클라이언트에서 현재 방의 최신 위치를 반영하도록 구현했습니다. [UdpServer.cs](Server/UdpServer.cs) · [GameLoop.cs](Server/GameLoop.cs) · [GameManager.cs](Client/Assets/Scripts/GameManager.cs)

### DB 연동과 전적 저장

> MySQL에는 계정과 경기 결과, Redis Sorted Set에는 경기별 점수, MongoDB에는 경기 중 일어난 일을 저장해주세요. 경기 종료 뒤 저장이 실패하면 저장 큐에서 다시 처리할 수 있게 해주세요.

Codex가 MySQL 트랜잭션으로 경기와 참가자 결과를 저장하고, 같은 경기 ID를 Redis 점수와 MongoDB 이벤트에도 사용하도록 구현했습니다. [SaveQueue.cs](Server/Db/SaveQueue.cs) · [MatchRepository.cs](Server/Db/MatchRepository.cs) · [MatchLogRepository.cs](Server/Mongo/MatchLogRepository.cs)

### 화면과 게임 규칙

> 제가 전달한 제작 명세에 맞춰 로그인, 닉네임 설정, 빠른 매칭, 경기, 결과 화면을 만들어주세요. 경기 종료 후엔 내 전적을 확인할 수 있으면 좋겠습니다. 미정인 규칙은 합리적인 기본값을 정하고, 나중에 제가 어디를 수정하면 되는지도 정리해주세요.

Codex가 게임 화면을 Windows 클라이언트에 연결하고, 시작 대기 시간과 경기 제한시간, 목표 점수 등을 서버 설정 파일에서 바꿀 수 있게 했습니다. [GameScreens.cs](Client/Assets/Scripts/GameScreens.cs) · [WindowsClient/Program.cs](WindowsClient/Program.cs) · [rules.json](Server/rules.json)

### 검증 내역

> 클라이언트를 두 개 띄워 실제 플레이까지 확인해주세요. 3·4단계는 실제로 수정하고 테스트한 내용으로 새로 커밋해주세요.

Codex가 로그인, 가입 후 자동 로그인, 게임 서버 입장 중에 연결이 끊기는 경우와 로그인 서버가 응답하지 않는 경우를 재현했습니다. 수정 후 네 경우 모두 같은 창에서 다시 로그인할 수 있었습니다.

Windows 클라이언트 두 개를 자동 조작해 목표 300점으로 끝나는 경기와 3분 제한시간으로 끝나는 경기를 각각 진행했습니다. 두 클라이언트의 경기 결과가 MySQL·Redis·MongoDB 기록과 일치하는 것도 확인했습니다. [검증 기록](Verification/RESULTS.md)
