@echo off
chcp 65001 >nul
set "BS=%~1"
if "%BS%"=="" set /p BS=Beat Saber 1.40.8 のフォルダのパスを入力してEnter: 
set "BS=%BS:"=%"
where dotnet >nul 2>nul || (echo .NET SDK 8 を入れてください: https://dotnet.microsoft.com/download & pause & exit /b 1)
dotnet build "%~dp0SSSpectator.csproj" -c Release "-p:BeatSaberDir=%BS%" -o "%~dp0out"
if errorlevel 1 (echo ビルドに失敗しました。上の表示をそのまま送ってください。 & pause & exit /b 1)
copy /y "%~dp0out\SSSpectator.dll" "%BS%\Plugins\" >nul
echo 完了しました。Plugins に SSSpectator.dll を入れました。
pause
