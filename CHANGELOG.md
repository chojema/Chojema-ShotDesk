# 변경 이력

[English](CHANGELOG.en.md)

## [0.1.0] - 2026-11-28

### 추가됨
- 시스템 트레이 상주, 선택형 플로팅 캡처 위젯(전체 화면 자동 숨김) 및 단일 인스턴스 파이프 제어 구현
- 스마트 창·UI 요소 자동 하이라이트 및 원클릭 캡처, `15×15` 실시간 픽셀 돋보기 구현
- Windows(GDI/DWM·비대칭 둥근 모서리 마스킹) 및 macOS(`screencapture`/CoreGraphics·그림자 옵션) 화면 캡처 백엔드 구현
- Windows 및 macOS 스크롤 캡처 및 자동 스티칭(`ImageStitcher`) 구현
- Windows(`Windows.Media.Ocr`) 및 macOS(`Vision`) OS 네이티브 OCR 텍스트 추출·복사 지원
- SkiaSharp 기반 이미지 편집기(주석 도구, 스포이드, 선 굵기, 선택 영역 투명 삭제·색상 채우기·스마트 채우기, 자동 트림, 카드 배경, 크기 조절, 자르기, 최근 캡처 히스토리 바, 픽셀 단위 실행 취소/다시 실행) 구현
- Windows(투명 PNG + DIB) 및 macOS(PNG) 클립보드 복사 지원
- Windows(`.ico`) 및 macOS(`.app` 번들 스크립트 및 아이콘셋) 패키징 구성
- 한국어/영어 UI, GUI 설정 창(폴더 찾아보기·단축키 편집 포함) 및 한·영 문서 지원
