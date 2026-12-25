@echo off
setlocal EnableExtensions DisableDelayedExpansion
cd /d "%~dp0" || exit /b 1
set "client=src\Transport.Client.Godot"
set "editor=%GODOT4_MONO%"
if not defined editor if exist "%APPDATA%\PineCrossing\editor.txt" set /p "editor="<"%APPDATA%\PineCrossing\editor.txt"
if not defined editor for %%G in (godot.exe) do set "editor=%%~$PATH:G"
setlocal EnableDelayedExpansion
if defined editor if exist "!editor!" goto build
if /i "%~1"=="--smoke" exit /b 2
echo Select Godot 4.8 .NET. Drag the Godot .exe into this window or paste its full path.
set "editor="
set /p "editor=Godot executable: "
set "editor=!editor:"=!"
if not exist "!editor!" goto failed
if /i not "!editor:~-4!"==".exe" goto failed

:build
dotnet build "%client%" --disable-build-servers -m:1
if errorlevel 1 goto failed
if /i "%~1"=="--smoke" (
    "!editor!" --headless --path "%client%" --quit-after 10 -- --smoke
    exit /b !errorlevel!
)
if not exist "%APPDATA%\PineCrossing" mkdir "%APPDATA%\PineCrossing"
>"%APPDATA%\PineCrossing\editor.txt" echo(!editor!
if /i "%~1"=="--loop" (
    "!editor!" --path "%client%" -- --loop-demo
) else if /i "%~1"=="--trains" (
    "!editor!" --path "%client%" -- --train-demo
) else if /i "%~1"=="--crowd" (
    "!editor!" --path "%client%" -- --crowd
) else if /i "%~1"=="--mountains" (
    if "%~2"=="" ("!editor!" --path "%client%" -- --mountains medium) else "!editor!" --path "%client%" -- --mountains "%~2"
) else (
    "!editor!" --path "%client%"
)
if not errorlevel 1 exit /b 0

:failed
echo Could not launch Pine Crossing. Check the build output and Godot .NET path.
if /i not "%~1"=="--smoke" pause
exit /b 1
