<p align="center">
  <img src="assets/icon.svg" alt="Chojema ShotDesk" width="112" />
</p>

# Chojema ShotDesk

[English](README.en.md)

**Chojema ShotDesk**는 Windows와 macOS를 지원하는 경량 상주형 화면 캡처 및 이미지 편집 애플리케이션입니다. 시스템 트레이(macOS 상단 메뉴바)에 낮은 메모리 점유율로 상주하면서 단축키 한 번으로 창·UI 요소·스크롤 영역·텍스트(OCR)를 캡처할 수 있으며, 통합 포함된 독자 이미지 편집기 **Chojema ShotDesk Editor**로 로컬 이미지나 클립보드 이미지도 바로 열어 편집·내보내기를 수행할 수 있습니다.

<p align="center">
  <img src="assets/editor-screenshot.png" alt="Chojema ShotDesk 편집기 화면" width="820" />
</p>

## 주요 기능

- **경량 메모리 상주**: 시스템 트레이에 상주하며, 편집기 창이 닫힐 때 이미지 버퍼·히스토리·렌더링 리소스를 즉시 해제해 유휴 메모리를 최소화합니다.
- **스마트 창·구성 요소 캡처**: 캡처 시작 시 커서 아래의 창과 내부 UI 구성 요소(리본·툴바·사이드바·워크시트·패널 등)를 자동 하이라이트해 클릭 한 번으로 캡처하거나 드래그해 자유 영역을 선택할 수 있습니다. 같은 위치에서 `Tab`/`Shift+Tab` 또는 마우스 휠로 세부 요소와 전체 창 계층을 순환 전환할 수 있습니다.
- **비파괴 마우스 커서 캡처**: 설정 또는 캡처 오버레이(`C` 단축키)에서 커서 포함 여부를 선택할 수 있으며, 캡처된 커서는 편집기에서 독립 레이어로 올라가 드래그 이동이나 커서만 삭제(`Delete`)할 수 있습니다.
- **정밀 픽셀 돋보기**: 영역 선택 시 `15×15` 픽셀 확대 돋보기와 좌표 `(X, Y)`, `#HEX` 색상값을 실시간으로 표시합니다.
- **스크롤 캡처 및 자동 스티칭**: 긴 문서나 웹 페이지의 스크롤 영역을 연속 캡처해 자동으로 이어 붙입니다.
- **OS 네이티브 OCR**: 별도 외부 엔진 설치 없이 Windows(`Windows.Media.Ocr`) 및 macOS(`Vision`) 기본 엔진으로 화면이나 편집 중인 이미지에서 텍스트를 추출합니다.
- **둥근 창 모서리 대응**: Windows 11의 둥근 모서리 및 상·하단 비대칭 모서리를 투명 알파로 마스킹하고, macOS 그림자 포함/제외 옵션을 지원합니다.
- **독자 실행형 이미지 편집기 (`Chojema ShotDesk Editor`)**:
  - 캡처 앱(`ChojemaShotDesk.exe`)과 함께 단일 패키지로 제공되며, 편집기(`ChojemaShotDeskEditor.exe`)만 단독 실행할 수 있습니다.
  - 파일 열기(`Ctrl+O`), 파일 드래그 앤 드롭, 클립보드 이미지 붙여넣기(`Ctrl+V`)를 지원합니다.
  - Windows 설치(`Setup.exe`) 시 탐색기 이미지 우클릭 컨텍스트 메뉴와 **연결 프로그램(Open with)** 목록에 자동 등록됩니다.
- **강력한 이미지 편집 및 효과**:
  - 주석 도구: 화살표, 사각형, 원형, 선, 자유선, 형광펜, 모자이크(블러), 단계 번호 배지, 텍스트, **UI 커서·마우스 동작 도형 10종**(선택·손가락·이동·입력·십자·클릭 강조·왼쪽 싱글/더블클릭·오른쪽 클릭·휠 스크롤), 스포이드, 선 굵기(S/M/L)
  - 영역 편집: 사각형 선택 및 **마술봉(유사색 일괄 선택, 허용 오차·인접 옵션)** 후 투명 삭제(`Delete`), 색상 채우기, 스마트 채우기(주변 경계 보간·확산)
  - 크기·자르기: **8방향 핸들 인터랙티브 자르기**(바깥 마스크·삼분할선·`Enter`/`Esc`), 9방향 기준점 지정 `정밀 자르기`, 비율 유지 `크기 조절`, 외곽 여백 `자동 트림`
  - 저장 보호: 첫 저장(`Ctrl/Cmd+S`) 시 기본 저장 폴더가 우선 지정된 저장 대화상자를 열고 이후에는 같은 파일에 바로 저장합니다. 위치나 이름을 바꾸려면 `다른 이름으로 저장`을 사용하며, 문서 전환·종료 시 미저장 편집을 확인합니다.
  - 테두리·효과: 원클릭 `카드 배경`(그라데이션 패딩·둥근 모서리·그림자), 외곽 `테두리`(두께·색상 지정), 전체 또는 상·하·좌·우 변 선택 `찢김 효과`, 가로/세로 `중간 잘라내기`(직선·곡선·종이 찢김 이음매 선택)
  - 캔버스 보기: `Ctrl(macOS는 Cmd) + 마우스 휠` 확대·축소, `Ctrl+0` / `Ctrl++` / `Ctrl+-` 단축키, 하단 상태 바 `원본 100%`·`창 맞춤` 보기, `이동` 도구(`Space + 드래그`·`가운데 버튼 드래그`) 캔버스 패닝
  - 최근 캡처 히스토리 바 및 픽셀 단위 실행 취소/다시 실행(`Ctrl+Z` / `Ctrl+Y`)
- **선택형 플로팅 위젯 (Windows)**: 트레이 메뉴에서 플로팅 캡처 위젯을 켜고 끌 수 있으며, 가로형·세로형·정사각형 모양 선택, 캡처 지연(없음/3초/5초/10초) 드롭다운, 전체 화면 앱 실행 시 자동 숨김을 지원합니다.
- **다국어 및 GUI 설정**: 한국어와 영어를 지원하며, 시스템 로그인 시 자동 시작, 저장 폴더 찾아보기, 기본 포맷(PNG/JPEG/WebP), 단축키를 설정 창에서 바로 변경할 수 있습니다. `정보 · 업데이트`에서는 새 버전을 확인하고 설치 파일을 받아 열 수 있습니다.

## 기본 단축키

| 동작 | Windows | macOS |
|---|---|---|
| 영역 캡처 | `PrintScreen` | `Cmd + Shift + 4` |
| 전체 화면 캡처 | `Ctrl + PrintScreen` | `Cmd + Shift + 3` |
| 활성 창 캡처 | `Alt + PrintScreen` | `Cmd + Shift + 5` |
| OCR 텍스트 캡처 | `Ctrl + Shift + O` | `Cmd + Shift + O` |
| 편집기 확대·축소 | `Ctrl + 휠` / `Ctrl + +` / `Ctrl + -` / `Ctrl + 0` | `Cmd + 휠` / `Cmd + +` / `Cmd + -` / `Cmd + 0` |
| 편집기 열기·붙여넣기 | `Ctrl + O` / `Ctrl + V` | `Cmd + O` / `Cmd + V` |

## 요구 사항

- .NET 10 SDK 이상 (소스 빌드 시)
- Windows 10/11 (x64 / ARM64) 또는 macOS 13 이상 (Apple Silicon / Intel)

## 빌드 및 실행

### Windows

```powershell
dotnet restore ChojemaShotDesk.slnx
dotnet build ChojemaShotDesk.slnx -c Release
dotnet run --project src/ShotDesk.App/ShotDesk.App.csproj -c Release
# 독자 편집기만 단독 실행할 경우
dotnet run --project src/ShotDesk.Editor/ShotDesk.Editor.csproj -c Release
```

### macOS

macOS 환경에서 `.app` 번들을 생성하려면 아래 스크립트를 실행합니다.

```bash
chmod +x packaging/macos/build-macos-app.sh
./packaging/macos/build-macos-app.sh osx-arm64
```

Intel Mac의 경우 `osx-arm64` 대신 `osx-x64`를 지정합니다.

## 변경 이력

자세한 버전별 변경 사항은 [CHANGELOG.md](CHANGELOG.md) ([English](CHANGELOG.en.md))에서 확인할 수 있습니다.

## 라이선스

[MIT License](LICENSE) © Chojema
