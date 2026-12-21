@echo off
setlocal
cd /d "%~dp0"

echo Publishing AntigravityPatch (single self-contained exe)...
dotnet publish "AntigravityPatch.csproj" -c Release -o "dist"
if errorlevel 1 (
    echo.
    echo Build failed.
    exit /b 1
)

echo.
echo Done: dist\AntigravityPatch.exe
endlocal
