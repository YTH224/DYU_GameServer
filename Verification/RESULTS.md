# 12월 12일 물고기 게임 검증

2026년 12월 12일 오전(한국 시각), 서버와 Windows 클라이언트를 Release로 빌드해 검사했다. 12월 11일에 만든 클라이언트를 바탕으로 이번 변경에서 로그인 응답 중단과 재시도를 수정했다. 점수 경기와 시간제한 경기는 각자 새 계정을 쓰는 Windows 클라이언트 두 개로 실행했다. 조작은 테스트 모드가 각 클라이언트의 이동 방향을 입력했다. 로그인·게임 서버와 DB 세 개는 모두 로컬에서 실제로 실행했다.

## 같은 창에서 로그인 재시도

실제 Windows 로그인 창에 아이디와 비밀번호를 입력하고 버튼을 눌렀다. 테스트용 TCP 서버가 아래 상황을 만들면 같은 창에서 다시 로그인을 눌렀다. 재전송된 요청에서 입력값도 확인했다. 네 경우 모두 정상적인 로그인 거절 응답 후 한 번 더 시도할 수 있었다.

| 상황 | 수정 전 실행본 | 수정 후 재시도까지 |
|---|---|---|
| 로그인 요청 직후 연결 종료 | 재시도 실패 | 32ms |
| 게임 서버 입장 요청 직후 연결 종료 | 재시도 실패 | 47ms |
| 가입 확인 후 자동 로그인 응답 전에 종료 | 재시도 실패 | 203ms |
| 로그인 요청을 받은 서버가 아무 응답 없이 연결 유지 | 재시도 실패 | 8.172초 |

시간은 연결을 끊거나 응답을 보류한 시점에서 재시도 요청이 도착할 때까지의 관측값이다. 무응답 대기 설정은 8초다. [수정 전 기록](Evidence/login-before.json) · [수정 후 기록](Evidence/login-after.json)

## 두 클라이언트 경기

| 종료 조건 | 경기 ID | 경기 시간 | 최종 점수(1위 / 2위) | DB에 저장된 경기 이벤트 |
|---|---|---|---|---|
| 목표 300점 | 8 | 16.317초 | 303 / 1 | 39건 |
| 제한시간 180초 | 9 | 180.005초 | 21 / 1 | 6건 |

양쪽에서 같은 방·승자·순위를 확인했다. 8번 경기에서는 두 클라이언트 모두 먹이 획득 30회, 처치 2회, 부활 1회를 관측했다. 같은 먹이를 중복 획득한 횟수는 0회였고 첫 부활까지 5.012초가 걸렸다. 9번 경기에서는 양쪽 모두 3.006초 카운트다운 뒤 경기가 시작됐고, 두 플레이어의 이동과 실시간 위치 갱신을 확인했다.

- 점수 경기 양쪽의 화면과 결과를 보려면 [1위 경기 화면](Evidence/score/hunter-game.png), [2위 경기 화면](Evidence/score/scout-game.png), [1위 결과](Evidence/score/hunter-result.png), [2위 결과](Evidence/score/scout-result.png)를 확인한다.
- 시간제한 경기의 양쪽 결과는 [1위 결과](Evidence/time/timerA-result.png), [2위 결과](Evidence/time/timerB-result.png)에서 확인한다. [플레이 기록과 화면 전체](Evidence/time)
- MySQL의 각 참가자 순위·점수·처치·사망·먹이 수·최고 점수와 Redis의 경기별 점수를 두 클라이언트 결과와 대조했다. MongoDB의 시작·종료 및 참가자별 먹이·처치·사망도 확인했다. 두 경기 모두 각 클라이언트에서 저장된 전적을 다시 조회했다. [DB 대조 결과](Evidence/storage.json)
- 같은 서버 코드에 고정 입력을 넣어 카운트다운 중 이동 제한, 동시에 먹이를 먹을 때 한 번만 지급되는지, 같은 점수에서 통과하는지, 흡수 면적 기준 미만·정확히 기준·기준 초과 동작을 확인했다.

## 다시 실행하기

Windows에서 프로젝트 루트를 열고 다음 명령으로 실행 파일을 만든다. Windows 플레이 검증은 .NET SDK 8 이상, 로그인 재시도 검증은 Python 3을 사용한다.

```powershell
dotnet publish .\Server\BattleArenaServer.csproj -c Release -r win-x64 --self-contained true -o .\Release\Server
dotnet publish .\WindowsClient\FishArena.Client.csproj -c Release -r win-x64 --self-contained true -o .\Release\Client
python .\Verification\Check-LoginRecovery.py
```

경기 검증에는 실행 중인 MySQL·Redis·MongoDB가 필요하다. `Release/Server/dbsettings.sample.json`을 기준으로 같은 폴더의 `dbsettings.json`에 접속 정보를 설정한다. 한 터미널에서 `.\Release\Server\FishArena.Server.exe`를 실행하고, 다른 터미널에서 아래 명령을 순서대로 실행한다. 숫자 검사는 기본 `rules.json`의 3초 카운트다운, 300점 목표, 180초 제한시간을 기준으로 한다. 결과 디렉터리는 새 경로를 사용한다.

```powershell
$proof = Join-Path $env:TEMP ([guid]::NewGuid().ToString('N'))
.\Verification\Run-Playtest.ps1 -Scenario Score -OutputDirectory "$proof\score"
.\Verification\Run-Playtest.ps1 -Scenario Time -OutputDirectory "$proof\time"
dotnet run --project .\Verification\Checks\Checks.csproj -c Release -- .\Release\Server "$proof\score" "$proof\time"
```

이번 검증은 로그인 TCP 18776, 게임 TCP 18777, 이동 UDP 18778을 사용했다. 위 명령은 서버 기본 포트 7776·7777·7778을 사용한다. Unity 런타임·에디터 스크립트는 Unity 6000.3.25f1 참조 어셈블리로 컴파일을 확인했다. 두 경기와 로그인 창 검증에 사용한 실행본은 Windows Forms 클라이언트다.
