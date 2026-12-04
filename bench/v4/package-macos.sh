#!/usr/bin/env bash
# Reproducible macOS packaging for the PhotinoX shell (Sts.Desktop): self-contained publish -> STS.app -> ad-hoc
# signature with hardened runtime -> zip + dmg. Notarization needs a Developer ID + Apple account (not available here):
# pass SIGN_ID="Developer ID Application: ..." and run the notarize step manually (see report).
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd); OUT=${OUT:-$ROOT/out/pkg}; RID=${RID:-osx-arm64}; SIGN_ID=${SIGN_ID:--}
VER=${VER:-0.4.0}; APP=$OUT/STS.app
rm -rf "$OUT"; mkdir -p "$OUT"
dotnet publish "$ROOT/src/Sts.Desktop" -c Release -r $RID --self-contained true -p:UseAppHost=true -p:DebugType=none -o "$OUT/publish" -nologo -v q
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$OUT/publish/." "$APP/Contents/MacOS/"
mv "$APP/Contents/MacOS/wwwroot" "$APP/Contents/Resources/wwwroot"     # resources out of the code directory (server finds them there)
find "$APP/Contents/MacOS" -mindepth 1 -type d | head -5
SRC=${ICON_PNG:-$ROOT/bench/v4/assets/icon-1024.png}; ISET=$OUT/STS.iconset; mkdir -p "$ISET"
for s in 16 32 128 256 512; do sips -z $s $s "$SRC" --out "$ISET/icon_${s}x${s}.png" >/dev/null; d=$((s*2)); sips -z $d $d "$SRC" --out "$ISET/icon_${s}x${s}@2x.png" >/dev/null; done
iconutil -c icns "$ISET" -o "$APP/Contents/Resources/STS.icns"
cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleName</key><string>STS</string>
  <key>CFBundleDisplayName</key><string>STS</string>
  <key>CFBundleIdentifier</key><string>dev.sts.desktop</string>
  <key>CFBundleExecutable</key><string>Sts.Desktop</string>
  <key>CFBundleIconFile</key><string>STS</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$VER</string>
  <key>CFBundleVersion</key><string>$VER</string>
  <key>LSMinimumSystemVersion</key><string>13.0</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>LSApplicationCategoryType</key><string>public.app-category.finance</string>
</dict></plist>
PLIST
cat > "$OUT/entitlements.plist" <<ENT
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>com.apple.security.cs.allow-jit</key><true/>
  <key>com.apple.security.cs.allow-unsigned-executable-memory</key><true/>
$( [ "$SIGN_ID" = "-" ] && echo '  <key>com.apple.security.cs.disable-library-validation</key><true/>' )
</dict></plist>
ENT
# (ad-hoc signatures carry no Team ID, so hardened-runtime library validation would refuse every dylib: the ad-hoc build
#  needs disable-library-validation; a Developer ID build must NOT set it — all files then share the team ID)
# every file under Contents/MacOS is a subcomponent of the bundle signature (managed .dll files too: their signature goes
# into extended attributes), so sign them all, Mach-O files with the hardened runtime + entitlements
find "$APP/Contents/MacOS" -type f ! -name Sts.Desktop | while read -r f; do     # main executable last (signing it signs the bundle)
  if file "$f" | grep -q "Mach-O"; then codesign --force --options runtime --timestamp=none --entitlements "$OUT/entitlements.plist" -s "$SIGN_ID" "$f"
  else codesign --force --timestamp=none -s "$SIGN_ID" "$f"; fi
done
codesign --force --options runtime --timestamp=none --entitlements "$OUT/entitlements.plist" -s "$SIGN_ID" "$APP"
echo "== verify"; codesign --verify --deep --strict --verbose=2 "$APP" 2>&1 | tail -2
codesign -d --verbose=2 "$APP" 2>&1 | grep -E "flags|Signature|Identifier" || true
echo "== gatekeeper"; spctl --assess --type execute --verbose=4 "$APP" 2>&1 || echo "(rejected: ad-hoc signature, not notarized — expected)"
( cd "$OUT" && ditto -c -k --sequesterRsrc --keepParent STS.app STS-$VER-$RID.zip )
hdiutil create -quiet -volname STS -srcfolder "$APP" -ov -format UDZO "$OUT/STS-$VER-$RID.dmg"
du -sh "$APP" "$OUT"/*.zip "$OUT"/*.dmg
