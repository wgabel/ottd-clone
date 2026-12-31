@echo off
setlocal EnableExtensions DisableDelayedExpansion
cd /d "%~dp0" || exit /b 1
set "start="
set "height=%~2"
if not defined height set "height=medium"
if "%~1"=="" goto known
if /i "%~1"=="--pine" set "start=-- --pine"
if /i "%~1"=="--seed" for /f "delims=0123456789" %%S in ("%~2x") do if "%%S"=="x" if not "%~2"=="" set "start=-- --seed %~2"
if /i "%~1"=="--mountains" for %%H in (flat low medium tall) do if /i "%height%"=="%%H" set "start=-- --mountains %%H"
if /i "%~1"=="--hills" for %%L in (none few medium many) do if /i "%~2"=="%%L" set "start=-- --hills %%L"
if /i "%~1"=="--lakes" for %%L in (none few medium many) do if /i "%~2"=="%%L" set "start=-- --lakes %%L"
if /i "%~1"=="--craters" for %%C in (none few medium many) do if /i "%~2"=="%%C" set "start=-- --craters %%C"
if /i "%~1"=="--land-height" for /f "delims=0123456789" %%S in ("%~2x") do if "%%S"=="x" if not "%~2"=="" set "start=-- --land-height %~2"
if /i "%~1"=="--slope-weight" for /f "delims=0123456789" %%S in ("%~2x") do if "%%S"=="x" if not "%~2"=="" set "start=-- --slope-weight %~2"
if /i "%~1"=="--mountain-workshop" for %%H in (low medium tall) do if /i "%height%"=="%%H" set "start=-- --mountain-workshop %%H"
if /i "%~1"=="--crater-workshop" set "start=-- --crater-workshop"
if /i "%~1"=="--models-concept-tool" set "start=res://ModelsConceptTool.tscn"
if /i "%~1"=="--detail-lab" set "start=res://DetailLab.tscn"
if /i "%~1"=="--cliffs" set "start=-- --cliffs limestone"
if /i "%~1"=="--tear-workshop" set "start=-- --tear-workshop"
if defined start goto known
echo Unknown option: %*
echo Use --seed, --land-height or --slope-weight with a number, --pine, --cliffs, --crater-workshop, --tear-workshop, --detail-lab, --models-concept-tool, --hills, --lakes or --craters with none, few, medium or many, --mountains with flat, low, medium or tall, or --mountain-workshop with low, medium or tall.
pause
exit /b 1

:known
set "client=src\Transport.Client.Godot"
set "editor=%GODOT4_MONO%"
if not defined editor if exist "%APPDATA%\PineCrossing\editor.txt" set /p "editor="<"%APPDATA%\PineCrossing\editor.txt"
if not defined editor for %%G in (godot.exe) do set "editor=%%~$PATH:G"
setlocal EnableDelayedExpansion
if defined editor if exist "!editor!" goto build
echo Select Godot 4.8 .NET. Drag the Godot .exe into this window or paste its full path.
set "editor="
set /p "editor=Godot executable: "
set "editor=!editor:"=!"
if not exist "!editor!" goto failed
if /i not "!editor:~-4!"==".exe" goto failed

:build
dotnet build "%client%" --disable-build-servers -m:1
if errorlevel 1 goto failed
if not exist "%APPDATA%\PineCrossing" mkdir "%APPDATA%\PineCrossing"
>"%APPDATA%\PineCrossing\editor.txt" echo(!editor!
"!editor!" --path "%client%" !start!
if not errorlevel 1 exit /b 0

:failed
echo Could not launch Pine Crossing. Check the build output and Godot .NET path.
pause
exit /b 1
