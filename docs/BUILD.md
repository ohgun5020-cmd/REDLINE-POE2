# 빌드와 업데이트

일반 사용자는 [배포 파일](https://github.com/ohgun5020-cmd/REDLINE-POE2/releases/latest)만 받으면 됩니다. 이 문서는 개발용입니다.

## 브라우저 수첩

Node.js 24와 Python 3.12에서 저장소 최상위 폴더를 기준으로 실행합니다.

~~~sh
node tools/build.mjs
node tools/build.mjs --check
node --test tests/core.test.cjs
python -m pip install playwright==1.62.0
python -m playwright install chromium
python tests/browser.py
~~~

수정할 파일은 web 폴더에 있습니다. 생성한 REDLINE-PC.html도 함께 커밋합니다. 브라우저 검사는 로컬 HTML 내용을 오프라인 Chromium에서 엽니다. 시세표는 web/data.json에 있는 날짜 기준이며 수첩에서 불러온 화폐 JSON은 해당 창에만 적용됩니다.

## Windows x64

.NET SDK 버전은 [global.json](../global.json)에 고정했습니다. Windows에서는 맑은 고딕, Linux 교차 빌드에서는 Noto Sans CJK KR 등 한글을 지원하는 글꼴이 필요합니다. NuGet.org와 Hugging Face의 공개 파일에 접속할 수 있어야 합니다.

~~~sh
python -m pip install -r tools/requirements.txt
python tools/ocr_models.py
python tools/ocr_models.py --verify
python tools/package_windows.py
~~~

빌드 명령은 수첩 일치 여부와 JavaScript 테스트를 확인하고 모델을 검증한 후 의존성을 복원합니다. .NET 공통 테스트, 화면 그리기, OCR, 가짜 매물로 구성한 전체 조회 과정을 통과해야 ZIP을 생성합니다. dist 폴더에서 ZIP, HTML과 SHA256SUMS.txt를 찾을 수 있습니다.

윈도우에서만 실행하는 추가 검사입니다. 격리된 테스트 PC에서 압축본을 새 폴더에 풀어 두 번 실행합니다. 실제 게임은 종료해 두세요.

~~~powershell
$package = Get-ChildItem -Path dist -Filter "*-Windows-x64-*.zip" -File
dotnet run --project desktop/WinTest -c Release -- $package.FullName
~~~

공통 엔진을 따로 검사하려면 desktop 폴더에서 다음 명령을 실행합니다. regions는 합성 화면 254장을 처리합니다.

~~~sh
dotnet run --project Test -c Release -- unit render ocr pipe
dotnet run --project Test -c Release -- regions
~~~

기본 테스트는 거래소로 요청을 보내지 않습니다. 실제 조회가 필요한 경우 앱에서 조건별로 한 번만 조회해 보고 접근 제한이 뜨면 기다리세요. fixture와 bench는 외부 PoEPriceCheck 예시 이미지가 따로 필요한 선택 검사입니다. 원본 사용자 화면과 실매물 원문은 저장소에 포함하지 않습니다.

## macOS arm64

Apple Silicon Mac과 Xcode 명령줄 도구가 필요합니다. 두 앱은 macOS 14.2 이상을 대상으로 합니다. 앱이 실행 중이면 종료한 다음 저장소 최상위 폴더에서 실행합니다.

~~~sh
zsh macos/build.zsh
~~~

컴파일과 로컬 테스트 후 두 앱의 Info.plist와 임시 서명, arm64 실행 파일을 검사합니다. macos/price와 macos/guide 아래의 .cache 폴더가 빌드 작업 공간입니다. 설치된 앱을 바꾸지 않습니다. 결과는 dist에 ZIP과 체크섬으로 나옵니다. 개인용 임시 서명을 사용하므로 Apple 공증이 필요한 환경에서는 승인된 로컬 빌드나 수첩을 이용하세요.

## GitHub 배포

- main은 배포 기준, develop은 다음 버전 통합, feature/v1.2.0-qa-fixes는 이번 변경의 작업 브랜치입니다. 새 버전은 최신 develop에서 별도 작업 브랜치를 만듭니다.
- Windows 프로젝트와 앱 매니페스트, 화면과 사용법, 수첩 버전, 맥용 ZIP 이름, README 링크 및 CHANGELOG를 갱신합니다. SDK를 바꿀 때는 패키징 도구의 런타임 고지 파일 버전도 확인합니다.
- [빌드 워크플로](../.github/workflows/build.yml)는 push와 PR에서 웹·윈도우·맥을 검사합니다. Windows와 Mac 산출물은 21일 동안 GitHub Actions에 보관합니다.
- 검사를 통과한 커밋을 병합하고 해당 커밋에 버전 태그를 푸시합니다. 예를 들어 다음 버전은 v1.2.1 형식입니다. 배포 작업은 태그와 ZIP 이름이 맞고, 세 검사와 해시 대조가 모두 성공할 때만 GitHub Release를 생성합니다. 체크섬은 서명을 대체하지 않습니다.
- 문제가 생기면 현재 앱을 닫고 기존 폴더 또는 [이전 릴리스](https://github.com/ohgun5020-cmd/REDLINE-POE2/releases)의 별도 폴더로 돌아갑니다. 이미 배포한 태그를 덮어쓰지 않습니다.

## 파일 출처

Windows와 Mac 앱은 기존 REDLINE 개발 기록과 PoEPriceCheck의 MIT 소스를 바탕으로 재구성했습니다. 한국어·영어 거래 사전은 공개 거래 데이터로 다시 만들었습니다. Mac의 개인 설정과 원본 QA 압축본은 포함하지 않습니다. [외부 소프트웨어 및 데이터](../licenses/THIRD-PARTY.txt)와 [모델별 해시](../tools/ocr_models.py)를 참고하세요.
