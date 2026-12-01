#!/usr/bin/env bash
set -euo pipefail

RID="${1:-osx-arm64}"
CONFIG="Release"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "$SCRIPT_DIR/../.." && pwd)"
APP_PROJECT="$ROOT_DIR/src/ShotDesk.App/ShotDesk.App.csproj"
OUT_DIR="$ROOT_DIR/out/macos-$RID"
APP_BUNDLE="$OUT_DIR/Chojema ShotDesk.app"
ICONSET_DIR="$OUT_DIR/AppIcon.iconset"

dotnet publish "$APP_PROJECT" -c "$CONFIG" -r "$RID" --self-contained true -o "$OUT_DIR/publish"

rm -rf "$APP_BUNDLE" "$ICONSET_DIR"
mkdir -p "$APP_BUNDLE/Contents/MacOS" "$APP_BUNDLE/Contents/Resources" "$ICONSET_DIR"

cp -R "$OUT_DIR/publish/"* "$APP_BUNDLE/Contents/MacOS/"
cp "$SCRIPT_DIR/Info.plist" "$APP_BUNDLE/Contents/Info.plist"

cp "$ROOT_DIR/packaging/icons/icon_16x16.png" "$ICONSET_DIR/icon_16x16.png"
cp "$ROOT_DIR/packaging/icons/icon_32x32.png" "$ICONSET_DIR/icon_16x16@2x.png"
cp "$ROOT_DIR/packaging/icons/icon_32x32.png" "$ICONSET_DIR/icon_32x32.png"
cp "$ROOT_DIR/packaging/icons/icon_64x64.png" "$ICONSET_DIR/icon_32x32@2x.png"
cp "$ROOT_DIR/packaging/icons/icon_128x128.png" "$ICONSET_DIR/icon_128x128.png"
cp "$ROOT_DIR/packaging/icons/icon_256x256.png" "$ICONSET_DIR/icon_128x128@2x.png"
cp "$ROOT_DIR/packaging/icons/icon_256x256.png" "$ICONSET_DIR/icon_256x256.png"
cp "$ROOT_DIR/packaging/icons/icon_512x512.png" "$ICONSET_DIR/icon_256x256@2x.png"
cp "$ROOT_DIR/packaging/icons/icon_512x512.png" "$ICONSET_DIR/icon_512x512.png"
cp "$ROOT_DIR/packaging/icons/icon_1024x1024.png" "$ICONSET_DIR/icon_512x512@2x.png"

iconutil -c icns "$ICONSET_DIR" -o "$APP_BUNDLE/Contents/Resources/AppIcon.icns"
rm -rf "$ICONSET_DIR" "$OUT_DIR/publish"

chmod +x "$APP_BUNDLE/Contents/MacOS/ChojemaShotDesk"

SIGN_ID="${CODESIGN_IDENTITY:-}"
LOCAL_KC="$HOME/.config/shotdesk/codesign.keychain-db"
if [ -n "$SIGN_ID" ]; then
  codesign --force --deep --sign "$SIGN_ID" "$APP_BUNDLE"
elif [ -f "$LOCAL_KC" ]; then
  security unlock-keychain -p "shotdesk-local-signing-keychain" "$LOCAL_KC" >/dev/null 2>&1 || true
  codesign --force --deep --keychain "$LOCAL_KC" --sign "Chojema ShotDesk Local" "$APP_BUNDLE"
  SIGN_ID="Chojema ShotDesk Local"
else
  SIGN_ID="-"
  codesign --force --deep --sign "-" "$APP_BUNDLE"
fi
echo "Created: $APP_BUNDLE (signed with: $SIGN_ID)"
