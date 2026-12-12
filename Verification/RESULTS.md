# 물고기 게임 검증 결과

2026년 12월 12일, Windows에서 Release 서버와 클라이언트를 실행했습니다. MySQL·Redis·MongoDB는 로컬에서 구동했고, 두 경기에는 실제 Windows 클라이언트 두 개와 자동 입력을 사용했습니다.

## 로그인 재시도

로그인, 가입 후 자동 로그인, 게임 서버 입장 중에 연결이 끊기는 경우와 로그인 서버가 응답하지 않는 경우를 검사했습니다. 수정 전에는 재시도가 막혔고, 수정 후에는 네 경우 모두 같은 창에서 다시 로그인할 수 있었습니다. [수정 전 기록](Evidence/login-before.json) · [수정 후 기록](Evidence/login-after.json)

## 두 클라이언트 경기

| 종료 조건 | 경기 시간 | 최종 점수(1위 / 2위) |
|---|---:|---:|
| 목표 300점 도달 | 18.075초 | 303 / 1 |
| 3분 제한시간 종료 | 180.017초 | 11 / 1 |

양쪽 클라이언트에서 승자와 순위가 일치했고, 경기 종료 후 전적을 다시 조회했습니다. MySQL의 참가자 결과, Redis의 점수, MongoDB의 경기 이벤트를 경기 기록과 대조했습니다. [DB 대조 결과](Evidence/storage.json)

카운트다운 중 이동 제한, 먹이 중복 획득 방지, 같은 점수에서 통과하는 동작, 흡수 면적 기준을 확인했습니다. 방 정원 10명, 다음 방 생성, 닉네임 난입도 확인했습니다.

양쪽 클라이언트의 결과 화면을 저장했습니다. [점수 경기 1위](Evidence/score/hunter-result.png) · [점수 경기 2위](Evidence/score/scout-result.png) · [시간제한 경기 1위](Evidence/time/timerA-result.png) · [시간제한 경기 2위](Evidence/time/timerB-result.png)
