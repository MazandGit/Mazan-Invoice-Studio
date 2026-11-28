@echo off
setlocal
cd /d "%~dp0"
where msbuild >nul 2>nul
if errorlevel 1 (
  echo MSBuild not found. Install Visual Studio 2019 or Build Tools with .NET desktop build tools.
  exit /b 1
)
msbuild MazandashtInvoiceStudio.sln /t:Restore,Build /p:Configuration=Release /p:Platform="Any CPU" /m
if errorlevel 1 exit /b 1
echo Build completed. Check bin\Release for the executable and required dependencies.
endlocal
