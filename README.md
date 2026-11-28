<p align="center">
  <img src="assets/icon.svg" alt="Chojema ShotDesk" width="112" />
</p>

# Chojema ShotDesk

[English](README.en.md)

**Chojema ShotDesk**는 Windows와 macOS를 지원하는 경량 상주형 화면 캡처 및 이미지 편집 애플리케이션입니다. 시스템 트레이(macOS 상단 메뉴바)에 낮은 메모리 점유율로 상주하면서 단축키 한 번으로 창·UI 요소·스크롤 영역·텍스트(OCR)를 캡처하고, 즉시 주석·편집·내보내기를 수행할 수 있습니다.

## 주요 기능

- **경량 메모리 상주**: 시스템 트레이에 상주하며, 편집기 창이 닫힐 때 이미지 버퍼·히스토리·렌더링 리소스를 즉시 해제해 유휴 메모리를 최소화합니다.
- **스마트 창·UI 요소 캡처**: 캡처 시작 시 커서 아래의 창 및 UI 요소(버튼, 패널 등)를 자동 하이라이트해 클릭 한 번으로 캡처하거나 드래그해 자유 영역을 선택할 수 있습니다.
- **정밀 픽셀 돋보기**: 영역 선택 시 `15×15` 픽셀 확대 돋보기와 좌표 `(X, Y)`, `#HEX` 색상값을 실시간으로 표시합니다.
- **스크롤 캡처 및 자동 스티칭**: 긴 문서나 웹 페이지의 스크롤 영역을 연속 캡처해 자동으로 이어 붙입니다.
- **OS 네이티브 OCR**: 별도 외부 엔진 설치 없이 Windows(`Windows.Media.Ocr`) 및 macOS(`Vision`) 기본 엔진으로 화면이나 편집 중인 이미지에서 텍스트를 추출합니다.
- **둥근 창 모서리 대응**: Windows 11의 둥근 모서리 및 상·하단 비대칭 모서리를 투명 알파로 마스킹하고, macOS 그림자 포함/제외 옵션을 지원합니다.
- **강력한 이미지 편집기**:
  - 주석 도구: 화살표, 사각형, 원형, 선, 자유선, 형광펜, 모자이크(블러), 단계 번호 배지, 텍스트, 스포이드, 선 굵기(S/M/L)
  - 영역 편집: 선택 마퀴 후 투명 삭제(`Delete`), 색상 채우기, 스마트 채우기(주변 경계 보간·확산)
  - 보정·스타일: 외곽 여백 `자동 트림`, 원클릭 `카드 배경`(그라데이션 패딩·둥근 모서리·그림자), 비율 유지 `크기 조절`, 수동 자르기
  - 최근 캡처 히스토리 바 및 픽셀 단위 실행 취소/다시 실행(`Ctrl+Z` / `Ctrl+Y`)
- **선택형 플로팅 위젯 (Windows)**: 기본 트레이 상주 외에 필요 시 트레이 메뉴에서 플로팅 캡처 위젯을 켜고 끌 수 있으며, 전체 화면 앱 실행 시 자동으로 숨겨집니다.
- **다국어 및 GUI 설정**: 한국어와 영어를 지원하며, 저장 폴더 찾아보기·기본 포맷(PNG/JPEG/WebP)·단축키를 설정 창에서 바로 변경할 수 있습니다.

## 기본 단축키

| 동작 | Windows | macOS |
|---|---|---|
| 영역 캡처 | `PrintScreen` | `Cmd + Shift + 4` |
| 전체 화면 캡처 | `Ctrl + PrintScreen` | `Cmd + Shift + 3` |
| 활성 창 캡처 | `Alt + PrintScreen` | `Cmd + Shift + 5` |
| OCR 텍스트 캡처 | `Ctrl + Shift + O` | `Cmd + Shift + O` |

## 요구 사항

- .NET 10 SDK 이상 (소스 빌드 시)
- Windows 10/11 (x64 / ARM64) 또는 macOS 13 이상 (Apple Silicon / Intel)

## 빌드 및 실행

### Windows

```powershell
dotnet restore
dotnet build -c Release
dotnet run --project src/ShotDesk.App/ShotDesk.App.csproj -c Release
```

### macOS

macOS 환경에서 `.app` 번들을 생성하려면 아래 스크립트를 실행합니다.

```bash
chmod +x packaging/macos/build-macos-app.sh
./packaging/macos/build-macos-app.sh osx-arm64
```

Intel Mac의 경우 `osx-arm64` 대신 `osx-x64`를 지정합니다.

## 라이선스

[MIT License](LICENSE) © Chojema
