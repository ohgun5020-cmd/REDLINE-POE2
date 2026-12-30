# REDLINE POE2

패스 오브 엑자일 2 한국어 시세 비교 도구와 캠페인 길잡이입니다. 게임에서 아이템을 확인할 때는 단축키를 쓰고, 프로그램을 설치하기 어려운 PC에서는 브라우저 수첩을 열어 보세요.

**[최신 버전 받기](https://github.com/ohgun5020-cmd/REDLINE-POE2/releases/latest)** · [업데이트 내역](CHANGELOG.md) · [검증 결과](docs/QA.md) · [빌드 방법](docs/BUILD.md)

| 사용 환경 | 다운로드 | 시작 방법 |
| --- | --- | --- |
| Windows 10·11 x64, PC방 | [Windows 포터블 ZIP](https://github.com/ohgun5020-cmd/REDLINE-POE2/releases/download/v1.2.0/REDLINE-POE2-1.0-Windows-x64-v1.2.0.zip) | 새 폴더에 모두 풀고 REDLINE.exe 실행 |
| Apple Silicon Mac, macOS 14.2 이상 | [맥용 앱 2개](https://github.com/ohgun5020-cmd/REDLINE-POE2/releases/download/v1.2.0/REDLINE-POE2-macOS-arm64-v1.2.0.zip) | GeForce NOW용 시세 앱과 길잡이 중 필요한 앱 실행 |
| Windows·Mac 공통 | [브라우저 수첩 한 파일](https://github.com/ohgun5020-cmd/REDLINE-POE2/releases/download/v1.2.0/REDLINE-PC.html) | 저장한 HTML을 Chrome이나 Edge에서 열기 |

공유할 때는 [릴리스 링크](https://github.com/ohgun5020-cmd/REDLINE-POE2/releases/latest)를 보내세요. GitHub의 녹색 Code 버튼은 개발용 소스를 내려받습니다. 이전 버전은 그대로 두고 새 버전은 다른 폴더에 푸세요.

## 처음 1분

1. **Windows**에서 카카오 POE 2를 전체 창 모드로 실행하세요. 게임을 앞에 두고 아이템에 마우스를 올린 뒤 **Ctrl + D**를 누릅니다. 글자를 읽지 못하면 게임에서 **Ctrl + C**로 설명을 복사한 뒤 **Ctrl + Shift + D**를 누르세요. [윈도우 사용법](desktop/windows/QuickStart.txt)
2. **Mac**에서 PoEPriceCheck KR을 실행하면 메뉴 막대에 ‘시세’가 나타납니다. GeForce NOW 게임에서 **Control + D**를 누르세요. POE2 길잡이는 별도 앱입니다. 화면 인식을 쓰려면 macOS에서 해당 앱의 화면 기록 권한이 필요합니다. [시세 사용법](macos/price/KR-사용법.txt) · [길잡이 사용법](macos/guide/사용%20안내.txt)
3. **브라우저 수첩**에서는 아이템을 붙여넣거나 ‘3홈 전쟁광 활’을 입력하세요. 카카오 거래소 링크에서 본 가격을 한 줄에 하나씩 적으면 거래 방식별로 비교합니다. 퀘스트 250단계와 저장된 참고가는 인터넷 없이 볼 수 있습니다. 수첩은 게임 화면을 읽거나 매물을 자동으로 수집하지 않습니다.

두 앱 모두 **Tab**으로 길잡이를 엽니다. Windows에서 **Ctrl + Shift + ← / →**는 같은 지역의 이전·다음 단계로 이동합니다. Mac에서 이 조합은 이전·다음 지역으로 이동하고, **Control + Shift + ↑**로 현재 지역의 다른 퀘스트를 봅니다.

## 최저가 읽기

![전쟁광 활 시세를 표시하는 Windows 앱](docs/images/instant.png)

처음에는 **즉시 구매만** 확인합니다. 직접 거래 포함으로 바꾸면 같은 조건에서 이전 조회가 유효한 동안 두 가격을 나란히 볼 수 있습니다. 검색 결과 중 최대 10건을 받아 조건이 맞는 가격을 정렬합니다. 표시되는 값은 등록가이고, 중앙값은 비교용입니다. 위 화면은 2026년 12월 30일 조회 예시입니다.

![수동 입력 사례에서 1엑잘을 표시하면서 판매 등급을 보류한 화면](docs/images/manual.png)

- 2위가 최저가의 3배 이상이면 실제 최저가를 보여 주면서 **시세 확인 필요**로 표시합니다. 유효 표본이 1~2개이거나 환율이 확인되지 않아도 자동 판단을 보류합니다.
- ★ 그레이트는 10엑잘 이상, ◆ 굿은 1엑잘 이상 10엑잘 미만, ○ 노멀은 1엑잘 미만입니다. 화폐는 화폐거래용입니다. 저렴한 고유 장비도 판매 전에 옵션을 확인하세요.
- 흰템의 SSS 등급은 제작·보관 기준입니다. 빈 홈이나 레벨이 보이지 않는 장비는 실제 조건을 확인한 후 비교하세요. 슬리버텅은 맹신자 활과 룬벼림 맹신자 활을 따로 선택합니다.

## 캠페인 길잡이

![발굴터 공략과 이전·다음 단계](docs/images/guide.png)

지역명이나 퀘스트 이름으로 찾을 수 있습니다. 화면 인식이 맞지 않으면 현재 단계를 직접 선택해 고정하거나, 지도에서 **Ctrl + Shift + ↓**로 다시 읽어 보세요. [수첩 화면](docs/images/notebook.png)

## 배포와 개인정보

- Windows는 .NET을 포함합니다. 화면 인식에는 Microsoft Visual C++ v14 x64 런타임과 한글 글꼴이 필요할 수 있습니다. PC방에서는 이용 규칙을 먼저 확인하세요.
- Windows 배포본은 미서명이고 Mac 앱은 임시 서명입니다. Apple의 개발자 인증과 공증은 포함되지 않습니다. 운영체제가 실행을 제한하면 보안 설정을 유지하고 브라우저 수첩을 이용하세요. [파일별 SHA-256](https://github.com/ohgun5020-cmd/REDLINE-POE2/releases/download/v1.2.0/SHA256SUMS.txt)
- 계정 정보와 로그인 쿠키를 받지 않습니다. 화면과 복사한 설명은 기기에서 처리합니다. 조회 시 거래소에 검색 조건을, poe.ninja에 리그와 분류를 보냅니다. Mac 앱은 설정과 공개 시세 캐시를 기기에 남깁니다.
- 거래소 검색은 공식 개발자 API의 지원 범위 밖에 있습니다. 접근 제한 시 자동으로 우회하지 않습니다. 게임 메모리 읽기, 자동 구매, 귓속말 전송, 게임 입력 자동화 기능이 없습니다. [라이선스와 데이터 출처](licenses/THIRD-PARTY.txt)

This product isn't affiliated with or endorsed by Grinding Gear Games in any way.
