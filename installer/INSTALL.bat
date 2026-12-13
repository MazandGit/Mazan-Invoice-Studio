@echo off
setlocal
cd /d "%~dp0"

set "SETUP="
set "MULTIPLE=0"
for %%F in ("%~dp0MazanInvoiceStudio-Setup-x64-*.exe") do (
    if exist "%%~fF" (
        if defined SETUP set "MULTIPLE=1"
        set "SETUP=%%~fF"
    )
)

echo.
echo  MAZAN INVOICE STUDIO - INSTALLER
echo  --------------------------------
echo.

if "%MULTIPLE%"=="1" (
    echo ERROR: More than one versioned setup was found. Keep exactly one setup EXE in this package.
    pause
    exit /b 3
)

if not defined SETUP (
    echo ERROR: Setup file was not found.
    echo Expected one file matching:
    echo "%~dp0MazanInvoiceStudio-Setup-x64-*.exe"
    echo.
    echo Extract the complete ZIP package before running INSTALL.bat.
    echo Do not run this launcher from inside the ZIP preview.
    echo.
    pause
    exit /b 2
)

echo Starting the Windows installer...
echo If Windows requests permission, review the publisher prompt and choose Yes only if you trust this package.
echo.

start "" /wait "%SETUP%"
set "RESULT=%ERRORLEVEL%"

echo.
if "%RESULT%"=="0" (
    echo The installer process finished with exit code 0.
    echo If you cancelled the wizard, the application may not have been installed.
    echo Check the Start Menu for "Mazan Invoice Studio".
) else (
    echo The installer returned exit code %RESULT%.
    echo Installation was not confirmed. Keep this window open and share this message for troubleshooting.
)
echo.
pause
exit /b %RESULT%
