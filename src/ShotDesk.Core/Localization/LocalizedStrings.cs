namespace ShotDesk.Core.Localization;

public sealed class LocalizedStrings
{
    public static LocalizedStrings Current { get; private set; } = new("ko");

    public static void SetLanguage(string languageCode)
    {
        Current = new LocalizedStrings(languageCode);
    }

    public bool IsKorean { get; }

    public LocalizedStrings(string languageCode)
    {
        IsKorean = !string.Equals(languageCode, "en", StringComparison.OrdinalIgnoreCase);
    }

    public string AppTitle => "Chojema ShotDesk";
    public string TrayCaptureRegion => IsKorean ? "영역 캡처" : "Capture Region";
    public string TrayCaptureFullScreen => IsKorean ? "전체 화면 캡처" : "Capture Full Screen";
    public string TrayCaptureActiveWindow => IsKorean ? "활성 창 캡처" : "Capture Active Window";
    public string TrayCaptureScrolling => IsKorean ? "스크롤 캡처" : "Scrolling Capture";
    public string TrayCaptureOcr => IsKorean ? "OCR 텍스트 캡처" : "Capture OCR Text";
    public string TrayCaptureDelay => IsKorean ? "캡처 지연" : "Capture Delay";
    public string DelayNone => IsKorean ? "없음 (0초)" : "None (0s)";
    public string DelaySeconds(int sec) => IsKorean ? $"{sec}초" : $"{sec}s";
    public string ConfirmSaveTitle => IsKorean ? "저장 확인" : "Unsaved Changes";
    public string ConfirmSaveMessage => IsKorean ? "저장하지 않은 변경 사항이 있습니다. 저장하시겠습니까?" : "You have unsaved changes. Save before continuing?";
    public string ConfirmSaveYes => IsKorean ? "저장" : "Save";
    public string ConfirmSaveNo => IsKorean ? "저장 안 함" : "Don't Save";
    public string TrayOpenEditor => IsKorean ? "편집기 열기" : "Open Editor";
    public string TrayOpenCaptureFolder => IsKorean ? "저장 폴더 열기" : "Open Capture Folder";
    public string TrayToggleWidget => IsKorean ? "플로팅 캡처 위젯 표시" : "Show Floating Capture Widget";
    public string TraySettings => IsKorean ? "설정" : "Settings";
    public string TrayAbout => IsKorean ? "정보" : "About";
    public string TrayExit => IsKorean ? "종료" : "Exit";

    public string SettingsTabGeneral => IsKorean ? "일반" : "General";
    public string SettingsTabCapture => IsKorean ? "캡처 · 위젯" : "Capture & Widget";
    public string SettingsTabHotkeys => IsKorean ? "단축키" : "Hotkeys";
    public string SettingsTabAbout => IsKorean ? "정보 · 업데이트" : "About & Updates";
    public string ActionCheckUpdate => IsKorean ? "업데이트 확인" : "Check for Updates";
    public string ActionInstallUpdate(string version) => IsKorean ? $"v{version} 업데이트" : $"Update to v{version}";
    public string UpdateIdle => IsKorean ? "새 버전이 있는지 확인할 수 있습니다." : "Check whether a new version is available.";
    public string UpdateChecking => IsKorean ? "업데이트를 확인하는 중..." : "Checking for updates...";
    public string UpdateLatest => IsKorean ? "최신 버전을 사용하고 있습니다." : "You are using the latest version.";
    public string UpdateAvailable(string version) => IsKorean ? $"새 버전 v{version}을 사용할 수 있습니다." : $"Version {version} is available.";
    public string UpdateNoPackage(string version) => IsKorean ? $"새 버전 v{version}이 있지만 이 시스템용 설치 파일이 아직 없습니다." : $"Version {version} is out, but there is no installer for this system yet.";
    public string UpdateCheckFailed => IsKorean ? "업데이트를 확인하지 못했습니다. 인터넷 연결을 확인한 뒤 다시 시도해 주세요." : "Could not check for updates. Check your internet connection and try again.";
    public string UpdateDownloading(int percent) => IsKorean ? $"설치 파일을 받는 중... {percent}%" : $"Downloading the installer... {percent}%";
    public string UpdateOpenedMac => IsKorean ? "설치 파일을 열었습니다. ShotDesk를 종료한 뒤 앱을 Applications 폴더로 끌어 놓고 다시 실행해 주세요." : "The installer is open. Quit ShotDesk, drag the app to the Applications folder, then open it again.";
    public string UpdateOpenedWindows => IsKorean ? "설치 창을 열었습니다. 편집 중인 이미지를 저장하고 편집기를 닫은 뒤 설치를 진행해 주세요." : "The installer is open. Save your work and close the editor before you install.";
    public string UpdateInstallFailed => IsKorean ? "설치 파일을 받거나 열지 못했습니다. 다시 시도하거나 GitHub에서 받아 주세요." : "Could not download or open the installer. Try again, or download it from GitHub.";

    public string WidgetFull => IsKorean ? "전체" : "Full";
    public string WidgetWindow => IsKorean ? "창" : "Window";
    public string WidgetEditor => IsKorean ? "편집" : "Editor";
    public string WidgetHideToTray => IsKorean ? "트레이로 숨기기" : "Hide to Tray";
    public string WidgetShapeLabel => IsKorean ? "위젯 모양" : "Widget Shape";
    public string WidgetShapeHorizontal => IsKorean ? "가로형" : "Horizontal";
    public string WidgetShapeVertical => IsKorean ? "세로형" : "Vertical";
    public string WidgetShapeSquare => IsKorean ? "정사각형" : "Square";

    public string EditorTitle => IsKorean ? "Chojema ShotDesk 편집기" : "Chojema ShotDesk Editor";
    public string ToolSelect => IsKorean ? "선택" : "Select";
    public string ToolMagicWand => IsKorean ? "마술봉 (유사색 선택)" : "Magic Wand";
    public string ToolPan => IsKorean ? "이동" : "Pan";
    public string ToolRectangle => IsKorean ? "사각형" : "Rectangle";
    public string ToolEllipse => IsKorean ? "원형" : "Ellipse";
    public string ToolArrow => IsKorean ? "화살표" : "Arrow";
    public string ToolLine => IsKorean ? "선" : "Line";
    public string ToolFreehand => IsKorean ? "자유선" : "Pen";
    public string ToolText => IsKorean ? "텍스트" : "Text";
    public string ToolHighlight => IsKorean ? "형광펜" : "Highlight";
    public string ToolBlur => IsKorean ? "모자이크" : "Blur";
    public string ToolStep => IsKorean ? "단계 번호" : "Step";
    public string ToolCursorStamp => IsKorean ? "UI 커서 도형 삽입" : "Insert UI Cursor";
    public string CursorPointer => IsKorean ? "선택 커서" : "Select Pointer";
    public string CursorHand => IsKorean ? "클릭 손가락 커서" : "Hand Click";
    public string CursorMove => IsKorean ? "이동 커서" : "Move Cursor";
    public string CursorIBeam => IsKorean ? "입력 커서" : "Text Input (I-Beam)";
    public string CursorCrosshair => IsKorean ? "십자 커서" : "Crosshair";
    public string CursorClickRing => IsKorean ? "클릭 강조 커서" : "Click Highlight";
    public string CursorLeftClick => IsKorean ? "마우스 왼쪽 클릭 (싱글)" : "Left Click (Single)";
    public string CursorDoubleClick => IsKorean ? "마우스 왼쪽 더블클릭 (×2)" : "Left Double-Click (×2)";
    public string CursorRightClick => IsKorean ? "마우스 오른쪽 클릭" : "Right Click";
    public string CursorWheelScroll => IsKorean ? "마우스 휠 스크롤" : "Mouse Wheel Scroll";
    public string ToolCrop => IsKorean ? "자르기" : "Crop";
    public string ToolEyedropper => IsKorean ? "스포이드" : "Eyedropper";

    public string ActionUndo => IsKorean ? "실행 취소" : "Undo";
    public string ActionRedo => IsKorean ? "다시 실행" : "Redo";
    public string ActionCopy => IsKorean ? "클립보드 복사" : "Copy";
    public string ActionCopyFileName => IsKorean ? "파일 이름 복사" : "Copy File Name";
    public string ActionCopyFilePath => IsKorean ? "경로 복사" : "Copy Path";
    public string HintSaveToCopyFile => IsKorean ? "이미지를 저장하면 사용할 수 있습니다." : "Save the image to use this command.";
    public string ActionSave => IsKorean ? "저장" : "Save";
    public string ActionSaveAs => IsKorean ? "다른 이름으로 저장" : "Save As";
    public string ActionOpenFile => IsKorean ? "열기" : "Open";
    public string ActionPaste => IsKorean ? "붙여넣기" : "Paste";
    public string ActionNewCapture => IsKorean ? "새 캡처" : "New Capture";
    public string ActionEraseTransparent => IsKorean ? "투명 삭제" : "Erase Transparent";
    public string ActionFillColor => IsKorean ? "색상 채우기" : "Fill Color";
    public string ActionSmartFill => IsKorean ? "스마트 채우기" : "Smart Fill";
    public string ActionApplyCrop => IsKorean ? "자르기 적용" : "Apply Crop";
    public string ActionCancelCrop => IsKorean ? "취소" : "Cancel";
    public string ActionDeleteCursor => IsKorean ? "커서 삭제" : "Delete Cursor";
    public string OverlayIncludeCursor => IsKorean ? "커서 포함" : "Include Cursor";
    public string SettingIncludeCursor => IsKorean ? "영역 캡처에 마우스 커서 포함 (편집기에서 이동·삭제 가능)" : "Include mouse cursor in region capture (movable & removable)";
    public string StatusCursorDeleted => IsKorean ? "커서를 삭제했습니다." : "Cursor removed.";
    public string ActionAutoTrim => IsKorean ? "자동 트림" : "Auto Trim";
    public string ActionBeautify => IsKorean ? "카드 배경" : "Beautify";
    public string ActionResize => IsKorean ? "크기 조절" : "Resize";
    public string ActionExactCrop => IsKorean ? "정밀 자르기" : "Exact Crop";
    public string ActionBorder => IsKorean ? "테두리" : "Border";
    public string ActionTornEdge => IsKorean ? "찢김 효과" : "Torn Edge";
    public string ActionCutout => IsKorean ? "중간 잘라내기" : "Cutout";
    public string ActionOcr => IsKorean ? "OCR 추출" : "OCR Text";
    public string ActionBrowse => IsKorean ? "찾아보기..." : "Browse...";
    public string ActionZoomFit => IsKorean ? "창 맞춤" : "Fit";
    public string ActionZoomActual => IsKorean ? "원본 100%" : "100%";
    public string MenuImage => IsKorean ? "이미지 효과" : "Image";
    public string MenuMore => IsKorean ? "더 보기" : "More";
    public string EmptyTitle => IsKorean ? "편집할 이미지가 없습니다" : "No image to edit";
    public string EmptyHint(string mod) => IsKorean
        ? $"새 캡처를 하거나, {mod}+O로 열거나, {mod}+V로 붙여넣거나, 파일을 여기에 끌어 놓으세요."
        : $"Take a new capture, open a file with {mod}+O, paste with {mod}+V, or drop a file here.";
    public string ActionZoomIn => IsKorean ? "확대" : "Zoom In";
    public string ActionZoomOut => IsKorean ? "축소" : "Zoom Out";
    public string TipSelect => IsKorean ? "선택 (Esc: 선택 해제, Delete: 투명 삭제)" : "Select (Esc: clear, Delete: erase to transparent)";
    public string TipMagicWand => IsKorean ? "마술봉 (클릭한 색상과 같거나 유사한 영역 선택, Delete: 투명 삭제, Esc: 해제)" : "Magic Wand (select matching/similar colors, Delete: erase, Esc: clear)";
    public string TipPan => IsKorean ? "이동 (Space+드래그 또는 가운데 버튼 드래그)" : "Pan (Space+drag or middle-button drag)";
    public string MagicWandToleranceLabel => IsKorean ? "허용 오차" : "Tolerance";
    public string MagicWandContiguousLabel => IsKorean ? "인접 영역만" : "Contiguous";
    public string StatusMagicWandSelected(int pixels) => IsKorean
        ? $"{pixels:N0} px 선택됨 (Delete: 투명 삭제, Esc: 선택 해제)"
        : $"{pixels:N0} px selected (Delete: erase, Esc: clear)";
    public string TipCrop => IsKorean ? "자르기 (핸들 드래그 후 Enter 적용, Esc 취소)" : "Crop (drag handles, Enter to apply, Esc to cancel)";
    public string TipStrokeThin => IsKorean ? "선 굵기: 가늘게" : "Stroke: thin";
    public string TipStrokeMedium => IsKorean ? "선 굵기: 보통" : "Stroke: medium";
    public string TipStrokeThick => IsKorean ? "선 굵기: 굵게" : "Stroke: thick";
    public string ColorName(string hex) => hex.ToUpperInvariant() switch
    {
        "#EF4444" => IsKorean ? "빨강" : "Red",
        "#38BDF8" => IsKorean ? "하늘색" : "Sky blue",
        "#F59E0B" => IsKorean ? "주황" : "Amber",
        "#10B981" => IsKorean ? "초록" : "Green",
        "#F8FAFC" => IsKorean ? "흰색" : "White",
        "#0F172A" => IsKorean ? "검정" : "Black",
        "#64748B" => IsKorean ? "회색" : "Gray",
        _ => hex,
    };
    public string OcrTitle => IsKorean ? "OCR 텍스트 추출 결과" : "OCR Extracted Text";
    public string OcrEmpty => IsKorean ? "인식된 텍스트가 없습니다." : "No text recognized.";
    public string HistoryLabel => IsKorean ? "최근 캡처" : "Recent";
    public string StatusTrimmed => IsKorean ? "외곽 여백을 자동으로 잘라냈습니다." : "Trimmed outer margins.";
    public string StatusNoTrim => IsKorean ? "잘라낼 외곽 여백이 없습니다." : "No outer margin to trim.";
    public string StatusCropped => IsKorean ? "이미지를 잘라냈습니다." : "Cropped image.";
    public string StatusCropHint => IsKorean ? "핸들을 끌어 영역을 조절한 뒤 자르기 적용(Enter) 또는 취소(Esc)를 누르세요." : "Drag handles to adjust crop, then press Enter to apply or Esc to cancel.";
    public string StatusInvalidCropSize => IsKorean ? "가로와 세로는 4 이상의 숫자를 입력하세요." : "Enter width and height of at least 4 px.";
    public string StatusBeautified => IsKorean ? "카드 배경과 그림자 효과를 적용했습니다." : "Applied card background & shadow.";
    public string StatusColorPicked => IsKorean ? "색상을 추출했습니다:" : "Picked color:";
    public string StatusCopied => IsKorean ? "클립보드에 복사되었습니다." : "Copied to clipboard.";
    public string StatusCopyFailed => IsKorean ? "클립보드에 복사하지 못했습니다." : "Could not copy to the clipboard.";
    public string StatusImageFileMissing => IsKorean ? "이미지 파일을 찾을 수 없습니다." : "The image file could not be found.";
    public string StatusSaved => IsKorean ? "저장되었습니다:" : "Saved:";
    public string StatusSaveFailed => IsKorean ? "저장하지 못했습니다." : "Could not save the image.";
    public string StatusPartialScrollCapture => IsKorean ? "스크롤 캡처가 일부만 완료되었습니다. 확인 후 복사하거나 저장하세요." : "Partial scrolling capture. Review it before copying or saving.";
    public string OverlayHint => IsKorean
        ? "창·구성 요소를 클릭해 캡처하거나 드래그하세요 (Tab/휠: 영역 전환, ESC: 취소)"
        : "Click a highlighted window/part or drag to select (Tab/Wheel: cycle region, ESC: Cancel)";
    public string TextPromptTitle => IsKorean ? "텍스트 입력" : "Enter Text";
    public string TextPromptOk => IsKorean ? "확인" : "OK";
    public string TextPromptCancel => IsKorean ? "취소" : "Cancel";
}
