from pathlib import Path

DOCS = Path(__file__).resolve().parent
EXPECTED = [
    "README.md",
    "CONFIGURATION.md",
    "NOTIFICATIONS.md",
    "WINDOWS-SERVICE.md",
    "REMOTE-ACCESS.md",
    "ARCHITECTURE.md",
    "API.md",
    "MONITORING.md",
    "SECURITY.md",
    "TROUBLESHOOTING.md",
    "DEVELOPMENT.md",
]

missing = [name for name in EXPECTED if not (DOCS / name).exists()]
if missing:
    raise SystemExit("Missing documentation files: " + ", ".join(missing))

print("Documentation tree is complete.")
for name in EXPECTED:
    print(f"{name}: {(DOCS / name).stat().st_size} bytes")
