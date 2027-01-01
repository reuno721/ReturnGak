# 복귀각 · ReturnGak

한국어 · [English](#english)

**AI 답변을 기다리다 다음 영상까지 눌러 버렸을 때, 돌아올 시간을 알려주는 Windows 트레이 앱입니다.**

코덱스와 안티그래비티가 답변을 마치면 1분을 기다립니다. 그사이에 해당 앱으로 돌아오면 조용히 넘어갑니다. 다른 일을 계속하고 있으면 화면 오른쪽 아래에 알림을 띄웁니다.

**[복귀각 v1.3.1 다운로드 · Windows ZIP](https://github.com/reuno721/ReturnGak/releases/download/v1.3.1/ReturnGak-v1.3.1-win.zip)** · [릴리스 및 SHA-256](https://github.com/reuno721/ReturnGak/releases/latest) · [사용법](#사용법) · [빌드](#빌드)

**[Download for Windows (ZIP)](https://github.com/reuno721/ReturnGak/releases/download/v1.3.1/ReturnGak-v1.3.1-win.zip)** · [Quick Start.txt](docs/Quick%20Start.txt)

<p>
  <img src="docs/images/Both.png" width="405" alt="코덱스와 안티그래비티를 함께 감지하는 복귀각 메인 창">
  <img src="docs/images/Notice-Five.png" width="354" alt="5분이 지난 뒤 화면에 나타나는 복귀 알림">
</p>

## 표시 언어

기본값은 **Windows 표시 언어**입니다. 실행 시 Windows 표시 언어가 한국어이면 한국어로, 그 외에는 영어로 시작합니다. 트레이 아이콘을 오른쪽 클릭한 뒤 **언어 / Language**에서 `Windows 표시 언어`, `한국어`, `English`를 선택할 수 있습니다. 변경 즉시 적용되며 대기 알림과 타이머가 유지됩니다.

## 사용법

1. ZIP 파일을 우클릭해 **모두 압축 풀기**를 선택하고 `복귀각.exe`를 실행하세요. .NET Framework 4.8이 필요합니다. 압축 파일에는 [처음 사용하기.txt](docs/처음%20사용하기.txt)와 영문 안내서도 들어 있습니다.
2. **코덱스**, **안티그래비티**, **둘 다** 중 하나를 선택하세요. **알림 미리보기**로 문구와 위치를 확인할 수 있습니다.
3. 창을 닫으면 트레이에 남습니다. 트레이 아이콘을 클릭하면 다시 열리고, 오른쪽 클릭하면 로그 보기와 종료 메뉴가 나옵니다.

매번 직접 실행하기 번거로우면 **Windows 로그인 시 트레이에서 시작**을 켜세요. 기존 `ReturnGak.exe`를 교체하거나 실행 파일을 옮겼다면 트레이에서 구버전을 종료하고 새 파일에서 이 설정을 껐다가 다시 켜 주세요.

| 모드 | 동작 |
| --- | --- |
| [코덱스](docs/images/Codex.png) | Codex PC 앱의 로컬 세션 기록에서 답변 완료를 감지합니다. |
| [안티그래비티](docs/images/Antigravity.png) | Antigravity의 Stop 훅으로 완료 신호를 받습니다. |
| [둘 다](docs/images/BothWaiting.png) | 앱별로 남은 시간과 건수를 표시합니다. 한쪽으로 돌아가거나 알림을 미뤄도 다른 쪽은 계속 기다립니다. |
| [기타 업무](docs/images/Timer.png) | AI 감지를 멈추고 5·10·15·30분 타이머를 사용합니다. [남은 시간](docs/images/Counting.png)이 끝나면 바로 알리고, 알림을 닫으면 직전 AI 모드로 돌아갑니다. |

## 알림은 언제 멈추나요?

- 답변이 끝난 뒤 [1분](docs/images/Notice-First.png), [3분](docs/images/Notice-Three.png), [5분](docs/images/Notice-Five.png), [10분](docs/images/Notice-Last.png)에 알립니다. 처음 세 번은 10초간 표시합니다. 마지막 알림은 복귀하거나 직접 닫을 때까지 유지됩니다.
- **해당 앱이 3초간 활성 창이면** 그 앱의 대기 알림을 모두 해제합니다. 다른 모니터에 창이 보이기만 하면 대기가 계속됩니다. 같은 앱의 다른 대화를 보고 있어도 복귀로 처리합니다.
- **네, 이제 일할게요 ㅜ**를 한 번 누르면 해당 앱을 앞으로 가져옵니다. 전환이 확인되면 표시된 알림은 즉시 해제됩니다. 알림의 ×를 누르면 해당 알림의 남은 예약을 취소합니다.
- **2분만 더요**를 누르면 자동 알림을 멈추고 2분 뒤 다시 알려줍니다. 각 알림을 최대 두 번 미룰 수 있습니다.
- **30분 쉬기**는 두 앱에 함께 적용됩니다. 대기 중인 알림을 비우고 쉬는 동안은 새 알림을 예약하지 않습니다.

## 어떤 데이터를 사용하나요?

복귀각은 별도의 회원 가입이나 API 키 없이 PC 안에서 작동합니다. 대화 본문을 별도로 저장하거나 전송하지 않습니다. 브라우저 탭, 영상 제목, 화면, 키 입력을 수집하지 않습니다.

| 항목 | 위치와 동작 |
| --- | --- |
| Codex | `%CODEX_HOME%\sessions` 또는 기본 경로 `%USERPROFILE%\.codex\sessions`에서 새 이벤트를 읽습니다. 기존 코덱스 설정과 자체 알림은 그대로 둡니다. |
| Antigravity | `%USERPROFILE%\.gemini\config\hooks.json`에 `returnbell-desktop`이라는 [Stop 훅](https://antigravity.google/docs/hooks/)을 등록합니다. 안티그래비티 감지를 끄거나 복귀각을 정상 종료하면 자체 항목을 제거합니다. |
| 설정 | `%LOCALAPPDATA%\ReturnBell\options.txt`에 표시 언어, 마지막 AI 모드와 타이머 시간을 저장합니다. |
| 로그 | `%LOCALAPPDATA%\ReturnBell\activity.log`에 현지 시각, 앱 이름, 감지·알림·해제 사유를 기록합니다. 대화·작업 ID와 창 제목은 기록하지 않습니다. 약 256 KiB마다 이전 파일 한 개만 남깁니다. |

트레이 아이콘을 오른쪽 클릭하고 **로그 보기**를 누르면 아래와 같은 기록을 볼 수 있습니다.

```text
18:32:15  [코덱스] 작업 완료 감지
18:32:16  [안티그래비티] 작업 완료 감지
18:32:47  [코덱스] 예약 해제 · 앱 복귀 감지 (활성 창 3초)
18:33:16  [안티그래비티] 1차 알림 (1분) 표시
```

## 알아둘 점

- 답변이 끝났는지를 감지합니다. 작업의 성공 여부나 특정 답변을 읽었는지는 판단할 수 없습니다.
- AI 앱의 이벤트 형식이나 훅 권한이 달라지면 감지가 제한될 수 있습니다. 전용 전체 화면이나 Windows의 창 전환 제한도 영향을 줄 수 있습니다.
- 프로그램을 제거할 때는 자동 시작을 끄고 트레이에서 **복귀각 종료**를 선택한 뒤 실행 파일을 삭제하세요. 설정과 로그까지 지우려면 `%LOCALAPPDATA%\ReturnBell` 폴더를 확인하세요.

## English

**[Download ReturnGak 1.3.1 for Windows (ZIP)](https://github.com/reuno721/ReturnGak/releases/download/v1.3.1/ReturnGak-v1.3.1-win.zip)** · [Quick start](docs/Quick%20Start.txt)

Extract the ZIP and run **복귀각.exe**. Requires Windows and .NET Framework 4.8. No installation is needed.

ReturnGak uses Korean if your Windows display language is Korean and English otherwise. Right-click the tray icon and choose **언어 / Language** to switch instantly or follow Windows again. Pending alerts and timers stay active.

<p>
  <img src="docs/images/EN-Both.png" width="405" alt="ReturnGak monitoring both Codex and Antigravity">
  <img src="docs/images/EN-Notice-First.png" width="354" alt="An Antigravity reminder with return and snooze buttons">
</p>

Select **Both** to monitor Codex and Antigravity independently. Alerts appear after 1, 3, 5 and 10 minutes. Clicking **OK, back to work** clears the displayed alert as soon as the app comes forward. Keeping either app active for three seconds clears its alerts across all chats. **Timer** pauses monitoring for a timed break.

Codex mode reads local session events. Antigravity mode adds a Stop hook to your user configuration and removes it when you disable that mode or quit normally. Settings and activity logs stay on your PC. See the [English guide](docs/Quick%20Start.txt) for file paths, updates and removal.

## 빌드

Windows에서 .NET SDK 9와 .NET Framework 4.8 Developer Pack을 설치한 뒤 프로젝트 루트에서 PowerShell로 실행합니다.

```powershell
.\build.ps1
```

테스트와 아이콘 생성을 거쳐 `dist\복귀각.exe`가 만들어집니다. 실행 중인 파일을 유지하려면 `.\build.ps1 -OutDir build\release`를 사용하세요. 빌드 후 `.\tools\Package.ps1`을 실행하면 EXE와 한국어·영어 안내서만 담은 ZIP을 같은 폴더에 만듭니다. 별도 출력 폴더에 빌드했다면 이 스크립트에도 같은 `-OutDir`을 지정하세요.

- `src/`에 감지, 알림 예약, 트레이 UI, 로그 코드가 있습니다.
- `tests/`에 자동 테스트와 개발용 신호 점검기가 있습니다.
- `tools/Icon.ps1`은 빌드할 때 아이콘을 생성합니다.
