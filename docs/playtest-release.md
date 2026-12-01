# Windows 플레이테스트 배포

친구에게 줄 파일은 `Builds/NaWaBa-Setup.exe` 하나입니다. 처음 실행하면 게임을 사용자 계정에 설치하고 실행합니다. 다음부터 시작 메뉴의 **NaWaBa Playtest**를 열면 최신 버전을 확인합니다.

## 첫 배포

1. Render에 변경된 `WebController/`를 재배포하고 환경 변수 `NAWABA_PLAYTEST_HOSTING=1`을 설정합니다. 이 설정은 서버에 접속할 수 있는 누구에게나 방 생성을 허용합니다. 같은 접속 주소에서는 동시에 두 방까지 열 수 있습니다. 기존 개발용 호스트 키는 서버 설정에 유지합니다.
2. Unity에서 **Player Settings → Version**을 설정합니다. **NaWaBa → 친구 배포용 Windows 패키지 만들기**를 열고 실제 Render 서버 주소를 `wss://서비스이름.onrender.com` 형식으로 입력합니다. Windows Build Support가 설치되어 있어야 합니다. 도구가 Windows 64비트 게임을 새 폴더에 빌드하고 공개 서버 주소와 함께 압축합니다.
3. 빌드가 끝나면 열린 폴더의 이름을 GitHub Release 태그로 사용합니다(예: `playtest-p11-v0.1.1`). `NaWaBa-Windows.zip`과 `release.txt`를 함께 첨부해 **Latest** 정식 릴리스로 게시합니다. 설치기의 기본 다운로드 위치는 `yoens/NaWaBa`의 GitHub Releases이며, 친구가 로그아웃 상태에서도 두 파일을 받을 수 있어야 합니다. 소스 저장소가 비공개라면 배포 파일 전용 공개 저장소를 만들고 `Playtest/Launcher.cs`의 `Feed`를 그 저장소로 바꾼 뒤 설치기를 다시 만듭니다.
4. 저장소에서 `Playtest\BuildLauncher.cmd`를 실행하면 `Builds\NaWaBa-Setup.exe`가 생성됩니다. 친구에게 이 파일을 전달합니다. 친구가 **방 만들기**로 방을 열면 게임 참가자는 6자리 코드로, 웹 참가자는 초대 링크로 들어갑니다.

## 업데이트

게임을 수정하면 Unity 버전을 올리는 대신 **Player Settings → Version**의 게임 버전을 올리고 위 2~3단계를 반복합니다. 매번 새 태그를 사용합니다. 통신 프로토콜을 바꿀 때는 서버, 웹 페이지, Unity의 프로토콜 번호를 함께 변경하고 Render 재배포와 새 릴리스 게시를 같은 배포 일정에 진행합니다. 기존 실행 중인 게임은 종료한 뒤 시작 메뉴에서 다시 엽니다.

설치기는 버전별 ZIP 전체를 내려받아 SHA-256을 확인하고 새 폴더에 압축을 푼 뒤 실행 버전을 바꿉니다. 업데이트 확인이나 다운로드가 실패하면 이전에 설치한 버전을 실행할 수 있습니다. 멀티플레이에는 서버와 호환되는 버전이 필요합니다.

게임 파일과 이전 버전은 `%LOCALAPPDATA%\NaWaBa\Playtest`에 있습니다. 제거할 때는 게임과 설치기를 닫고 이 폴더와 시작 메뉴의 **NaWaBa Playtest** 항목을 삭제합니다.
