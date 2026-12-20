# AGENTS.md

Guidelines and local verification commands for contributors and coding agents working on **Auto LOD Generator** (`com.manaporkun.auto-lod-generator`).

## Package Structure

- `package.json`: Unity Package Manager (UPM) manifest targeting Unity `2021.3+`.
- `Editor/`: Editor runtime scripts (`Plugins.AutoLODGenerator.Editor.asmdef`, gated by `HAS_UNITY_MESH_SIMPLIFIER`).
- `Editor/Tests/`: NUnit EditMode tests (`Plugins.AutoLODGenerator.Editor.Tests.asmdef`, gated by `UNITY_INCLUDE_TESTS` and `HAS_UNITY_MESH_SIMPLIFIER`).
- `Internal/`: Startup dependency installer (`Plugins.AutoLODGenerator.Internal.asmdef`, `DependencyInstaller.cs`).
- `Samples~/`: Sample assets ignored by Unity during package import and excluded from `.meta` checks.

## Local Metadata Validation

Run these commands from the repository root before pushing. They mirror the `validate` job in `.github/workflows/ci.yml`.

### 1. Validate `package.json`

```bash
jq empty package.json
for field in name version displayName unity; do
  val=$(jq -r ".$field" package.json)
  if [ "$val" = "null" ] || [ -z "$val" ]; then
    echo "package.json missing required field: $field" >&2
    exit 1
  fi
done
```

### 2. Validate assembly definitions (`Editor/` and `Internal/`)

```bash
COUNT=0
while IFS= read -r -d '' asmdef; do
  COUNT=$((COUNT + 1))
  jq empty "$asmdef"
  name=$(jq -r '.name' "$asmdef")
  if [ "$name" = "null" ] || [ -z "$name" ]; then
    echo "$asmdef missing required field: name" >&2
    exit 1
  fi
done < <(find Editor Internal -type f -name "*.asmdef" -print0)
[ "$COUNT" -gt 0 ] || { echo "No .asmdef files found" >&2; exit 1; }
echo "All $COUNT assembly definition(s) are valid"
```

### 3. Check `package.json` version matches `CHANGELOG.md`

```bash
PKG_VERSION=$(jq -r '.version' package.json)
CHANGELOG_FIRST=""
while IFS= read -r line || [ -n "$line" ]; do
  if [[ "$line" =~ ^##[[:space:]]+\[([^]]+)\] ]]; then
    ver="${BASH_REMATCH[1]}"
    if [ "$ver" != "Unreleased" ]; then
      CHANGELOG_FIRST="$ver"
      break
    fi
  fi
done < CHANGELOG.md
if [ -z "$CHANGELOG_FIRST" ] || [ "$CHANGELOG_FIRST" != "$PKG_VERSION" ]; then
  echo "package.json ($PKG_VERSION) does not match CHANGELOG.md ($CHANGELOG_FIRST)" >&2
  exit 1
fi
```

### 4. Validate `.meta` files exist for all `.cs` and `.asmdef` files

Every `.cs` and `.asmdef` file under `Editor/` and `Internal/` must have a matching `.meta` file (`Samples~/` is excluded):

```bash
MISSING=0
while IFS= read -r -d '' file; do
  if [ ! -f "${file}.meta" ]; then
    echo "Missing .meta file for: $file" >&2
    MISSING=$((MISSING + 1))
  fi
done < <(find Editor Internal -type f \( -name "*.cs" -o -name "*.asmdef" \) -print0)
[ "$MISSING" -eq 0 ] || exit 1
echo "All source files have corresponding .meta files"
```

## Running Unity EditMode Tests Locally

The `editmode-tests` job in `.github/workflows/ci.yml` creates a temporary host Unity `2021.3` project that loads this repository as a local package alongside `com.whinarn.unitymeshsimplifier` (which defines `HAS_UNITY_MESH_SIMPLIFIER`) and `com.unity.test-framework`.

To run the same EditMode test suite locally with Unity `2021.3` installed (set `UNITY_BIN` to your Unity Editor executable):

```bash
REPO_ROOT="$(pwd)"
HOST_DIR="$(mktemp -d)"
RESULTS_XML="${HOST_DIR}/editmode-results.xml"

mkdir -p "${HOST_DIR}/Assets" "${HOST_DIR}/Packages" "${HOST_DIR}/ProjectSettings"

cat <<'EOF' > "${HOST_DIR}/ProjectSettings/ProjectVersion.txt"
m_EditorVersion: 2021.3.45f1
EOF

cat <<EOF > "${HOST_DIR}/Packages/manifest.json"
{
  "dependencies": {
    "com.manaporkun.auto-lod-generator": "file:${REPO_ROOT}",
    "com.whinarn.unitymeshsimplifier": "https://github.com/Whinarn/UnityMeshSimplifier.git",
    "com.unity.test-framework": "1.1.33"
  },
  "testables": [
    "com.manaporkun.auto-lod-generator"
  ]
}
EOF

"${UNITY_BIN}" \
  -batchmode \
  -nographics \
  -projectPath "${HOST_DIR}" \
  -runTests \
  -testPlatform EditMode \
  -testResults "${RESULTS_XML}" \
  -logFile -

python3 - "${RESULTS_XML}" <<'EOF'
import sys
import xml.etree.ElementTree as ET

root = ET.parse(sys.argv[1]).getroot()
total = int(root.attrib.get("total", "0"))
failed = int(root.attrib.get("failed", "0"))
print(f"EditMode tests: total={total}, failed={failed}")
if total <= 0 or failed > 0:
    sys.exit(1)
EOF
```

## CI Notes

- `.github/workflows/ci.yml` runs `validate` and `editmode-tests` on pull requests and pushes to `main`.
- Superseded pull request runs are canceled automatically; pushes to `main` run to completion.
- Running `editmode-tests` in GitHub Actions requires configuring either `UNITY_LICENSE` or `UNITY_EMAIL`, `UNITY_PASSWORD`, and `UNITY_SERIAL` in repository secrets.
- Do not modify `.github/workflows/release.yml` unless explicitly working on release automation; pushes to `main` automatically trigger a patch release.
